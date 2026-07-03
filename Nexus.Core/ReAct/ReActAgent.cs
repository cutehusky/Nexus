using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
using Nexus.Core.Tools;

namespace Nexus.Core.ReAct;

/// <summary>
/// Implements the ReAct (Reasoning + Acting) loop, the core execution engine for Nexus agents.
/// 
/// The ReAct loop iterates between:
/// 1. <b>Thought</b>: Sends conversation history + tool schemas to the LLM, which responds with
///    either a final text answer or one or more tool calls.
/// 2. <b>Action</b>: Executes the requested tool(s) with the provided arguments.
/// 3. <b>Observation</b>: Appends tool results back to the conversation as new messages.
/// 4. <b>Repeat</b>: Continues the loop until a final answer is produced or the maximum
///    number of iterations is reached.
///
/// Messages are persisted after each assistant response and each tool result,
/// ensuring conversation history survives crashes.
/// </summary>
/// <typeparam name="T">The structured JSON output type for the agent's final result.
/// When <c>T</c> is <see cref="string"/>, the LLM's final text answer is used directly.
/// For other types, the final answer is expected to be JSON and is deserialized into <c>T</c>.</typeparam>
public class ReActAgent<T> : AgentBase<T>
{
    private readonly ReActConfig _config;

    /// <inheritdoc />
    public override AgentConfig Config => _config;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReActAgent{T}"/>.
    /// </summary>
    /// <param name="id">Unique identifier for this agent instance.</param>
    /// <param name="name">Human-readable name for this agent.</param>
    /// <param name="config">Configuration governing the agent's execution behavior.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="config"/> is null.</exception>
    public ReActAgent(string id, string name, ReActConfig config)
        : base(
            id,
            name,
            config.Logger,
            config.ConversationStore ?? throw new ArgumentNullException(nameof(config)),
            config.Tools,
            config.ModelConfig,
            config.IncludeSystemPromptEachRequest)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
    }

    /// <inheritdoc />
    protected override async IAsyncEnumerable<IEvent> StreamAsyncCore(
        string threadId,
        AgentRunInput input,
        AgentRuntimeData runtime,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Logger.LogInfo("ReActAgent", $"StreamAsync starting — threadId={threadId}, runId={input.RunId}");
        runtime.AddMessages(await BuildMessageListAsync(threadId, input, cancellationToken));
        runtime.MaxIterations = _config.MaxIterations;

        // Emit RunStarted at the beginning
        Logger.LogAgentEvent("ReActAgent", "RunStarted", $"threadId={threadId}, runId={input.RunId}");
        yield return CreateRunStarted(threadId, input);

        while (runtime.TryAdvanceIteration())
        {
            cancellationToken.ThrowIfCancellationRequested();

            Logger.LogAgentEvent("ReActAgent", "StepStarted", $"iteration={runtime.Iteration}");
            yield return CreateStepStarted(runtime.Iteration);

            var llmRequest = BuildLlmRequest(runtime.Messages, runtime.Iteration == 0);

            await foreach (var streamEvent in _config.LlmProvider.StreamAsync(llmRequest, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                switch (streamEvent)
                {
                    case ReasoningDeltaEvent reasoningEvent:
                        // If there's pending text content, flush it first (reasoning starts a new segment)
                        foreach (var evt in FlushTextContent(runtime))
                        {
                            yield return evt;
                        }

                        var reasoningStart = BeginReasoningMessage(runtime);
                        if (reasoningStart != null) yield return reasoningStart;

                        Logger.LogReasoningDelta("ReActAgent", reasoningEvent.ReasoningDelta, reasoningEvent.ReasoningDelta.Length);
                        yield return AppendReasoningDelta(runtime, reasoningEvent.ReasoningDelta);
                        break;

                    case TextDeltaEvent textEvent:
                        // If there's pending reasoning content, flush it first (text starts a new segment)
                        foreach (var evt in FlushReasoningContent(runtime))
                        {
                            yield return evt;
                        }

                        var textStart = BeginTextMessage(runtime);
                        if (textStart != null) yield return textStart;
                        Logger.LogTextDelta("ReActAgent", textEvent.ContentDelta, textEvent.ContentDelta.Length);
                        yield return AppendTextDelta(runtime, textEvent.ContentDelta);
                        break;

                    case ToolCallStartedEvent tcStarted:
                        Logger.LogToolCallStarted("ReActAgent", tcStarted.ToolCallId, tcStarted.FunctionName);
                        yield return new ToolCallStart
                        {
                            ToolCallId = tcStarted.ToolCallId,
                            ToolCallName = tcStarted.FunctionName
                        };
                        break;

                    case ToolCallArgumentsEvent tcArgs:
                        Logger.LogToolCallArguments("ReActAgent", tcArgs.ToolCallId, tcArgs.ArgumentsDelta);
                        yield return new ToolCallArgs
                        {
                            ToolCallId = tcArgs.ToolCallId,
                            Delta = tcArgs.ArgumentsDelta
                        };
                        break;

                    case ToolCallFinishedEvent tcFinished:
                        Logger.LogToolCallFinished("ReActAgent", tcFinished.ToolCallId, tcFinished.FunctionName, tcFinished.Arguments);
                        yield return AddToolCall(
                            runtime,
                            tcFinished.ToolCallId,
                            tcFinished.FunctionName,
                            tcFinished.Arguments);
                        break;

                    case StreamCompletedEvent completed:
                        Logger.LogStreamCompleted("ReActAgent", completed.FinishReason, completed.Usage);
                        runtime.TrackUsage(completed.Usage);

                        // Flush any remaining text content
                        foreach (var evt in FlushTextContent(runtime))
                        {
                            yield return evt;
                        }

                        // Flush any remaining reasoning content
                        foreach (var evt in FlushReasoningContent(runtime))
                        {
                            yield return evt;
                        }
                        break;
                }
            }

            // Move any remaining tool calls that arrived without accompanying text content
            runtime.FinalizePendingToolCalls();

            var hasToolCalls = runtime.ToolCallsInThisIteration.Count > 0;
            // Persist after assistant message
            await PersistMessagesAsync(threadId, runtime, cancellationToken);

            if (!hasToolCalls)
            {
                Logger.LogAgentEvent("ReActAgent", "StepFinished", $"iteration={runtime.Iteration}, finalText=true");
                yield return CreateStepFinished(runtime.Iteration);

                Logger.LogAgentEvent("ReActAgent", "RunFinished", "success — final answer produced");

                // Find the last AssistantTextMessage and convert its content to T
                if (TryGetFinalResult(runtime.Messages, out var result))
                {
                    yield return CreateRunFinished("success", result);
                }
                else
                {
                    yield return CreateRunFinished("success");
                }
                yield break;
            }

            foreach (var (toolCallId, funcName, funcArgs) in runtime.ToolCallsInThisIteration)
            {
                var tool = Tools.Get(funcName);
                ToolResult result;

                if (tool != null)
                {
                    try
                    {
                        Logger.LogAgentEvent("ReActAgent", "ToolExecution", $"tool={funcName}, toolCallId={toolCallId}");
                        result = await tool.ExecuteAsync(funcArgs, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        Logger.LogInfo("ReActAgent", $"Tool execution error for '{funcName}': {ex.Message}");
                        result = ToolResult.FromError($"Tool execution error: {ex.Message}");
                    }
                }
                else
                {
                    Logger.LogInfo("ReActAgent", $"Unknown tool: '{funcName}'");
                    result = ToolResult.FromError($"Unknown tool: '{funcName}'");
                }

                runtime.AddMessage(new ToolTextMessage
                {
                    ToolCallId = toolCallId,
                    Content = result.Content ?? result.ErrorMessage ?? ""
                });

                // Persist after each tool result
                await PersistMessagesAsync(threadId, runtime, cancellationToken);

                Logger.LogAgentEvent("ReActAgent", "ToolCallResult", $"toolCallId={toolCallId}, resultLength={(result.Content ?? result.ErrorMessage ?? "").Length}");
                yield return new ToolCallResult
                {
                    MessageId = Guid.NewGuid().ToString("N"),
                    ToolCallId = toolCallId,
                    Content = result.Content ?? result.ErrorMessage ?? "",
                    Role = "tool"
                };
            }

            Logger.LogAgentEvent("ReActAgent", "StepFinished", $"iteration={runtime.Iteration}, toolCalls={runtime.ToolCallsInThisIteration.Count}");
            yield return CreateStepFinished(runtime.Iteration);
            runtime.EndIteration();
        }

        // Fallback: max iterations reached without a final answer
        Logger.LogAgentEvent("ReActAgent", "RunFinished", "maxIterations — no final answer");
        yield return CreateRunFinished("success");

        await PersistMessagesAsync(threadId, runtime, cancellationToken);
    }
}
