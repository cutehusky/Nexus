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
                        foreach (var e in HandleReasoningDeltaEvent(reasoningEvent, runtime))
                            yield return e;
                        break;

                    case TextDeltaEvent textEvent:
                        foreach (var e in HandleTextDeltaEvent(textEvent, runtime))
                            yield return e;
                        break;

                    case ToolCallStartedEvent tcStarted:
                        foreach (var e in HandleToolCallStartedEvent(tcStarted))
                            yield return e;
                        break;

                    case ToolCallArgumentsEvent tcArgs:
                        foreach (var e in HandleToolCallArgumentsEvent(tcArgs))
                            yield return e;
                        break;

                    case ToolCallFinishedEvent tcFinished:
                        foreach (var e in HandleToolCallFinishedEvent(tcFinished, runtime))
                            yield return e;
                        break;

                    case StreamCompletedEvent completed:
                        foreach (var e in HandleStreamCompletedEvent(completed, runtime))
                            yield return e;
                        break;
                }
            }

            var hasToolCalls = runtime.HasToolCallsInThisIteration;
            // Persist after stream completion, before tool execution, to ensure all messages are saved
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

            await foreach (var e in ExecuteToolCallsAsync(threadId, runtime, cancellationToken))
                yield return e;

            Logger.LogAgentEvent("ReActAgent", "StepFinished", $"iteration={runtime.Iteration}, toolCalls={runtime.ToolCallsInThisIteration.Count}");
            yield return CreateStepFinished(runtime.Iteration);
            runtime.EndIteration();
        }

        // Fallback: max iterations reached without a final answer
        Logger.LogAgentEvent("ReActAgent", "RunFinished", "maxIterations — no final answer");
        yield return CreateRunFinished("maxIterations");

        await PersistMessagesAsync(threadId, runtime, cancellationToken);
    }

    private async IAsyncEnumerable<IEvent> ExecuteToolCallsAsync(
        string threadId,
        AgentRuntimeData runtime,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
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
                IsSuccess = result.Success,
                Content = result.Content ?? "",
                Error = result.ErrorMessage
            });

            // Persist after each tool result
            await PersistMessagesAsync(threadId, runtime, cancellationToken);

            Logger.LogAgentEvent("ReActAgent", "ToolCallResult", $"toolCallId={toolCallId}, resultLength={(result.Content ?? result.ErrorMessage ?? "").Length}");
            yield return CreateToolCallResult(toolCallId, result.Content ?? result.ErrorMessage ?? "", "tool");
        }
    }

    private IEnumerable<IEvent> HandleReasoningDeltaEvent(ReasoningDeltaEvent reasoningEvent, AgentRuntimeData runtime)
    {
        // If there's pending text content, flush it first (reasoning starts a new segment)
        var oldContentMsgId = runtime.FlushContentMessage();
        if (oldContentMsgId != null)
        {
            yield return CreateTextMessageEnd(oldContentMsgId);
        }

        if (!runtime.ReasoningMessage.Ready)
        {
            var reasoningMsgId = runtime.ReasoningMessage.StartNew();
            yield return CreateReasoningMessageStart(reasoningMsgId);
        }

        Logger.LogReasoningDelta("ReActAgent", reasoningEvent.ReasoningDelta, reasoningEvent.ReasoningDelta.Length);
        runtime.ReasoningMessage.Append(reasoningEvent.ReasoningDelta);
        yield return CreateReasoningMessageChunk(
            runtime.ReasoningMessage.MessageId!,
            reasoningEvent.ReasoningDelta);
    }

    private IEnumerable<IEvent> HandleTextDeltaEvent(TextDeltaEvent textEvent, AgentRuntimeData runtime)
    {
        // If there's pending reasoning content, flush it first (text starts a new segment)
        var oldReasoningMsgId = runtime.FlushReasoningMessage();
        if (oldReasoningMsgId != null)
        {
            yield return CreateReasoningMessageEnd(oldReasoningMsgId);
        }

        if (!runtime.TextMessage.Ready)
        {
            var textMsgId = runtime.TextMessage.StartNew();
            yield return CreateTextMessageStart(textMsgId);
        }
        Logger.LogTextDelta("ReActAgent", textEvent.ContentDelta, textEvent.ContentDelta.Length);
        runtime.TextMessage.Append(textEvent.ContentDelta);
        yield return CreateTextMessageChunk(
            runtime.TextMessage.MessageId!,
            textEvent.ContentDelta);
    }

    private IEnumerable<IEvent> HandleToolCallStartedEvent(ToolCallStartedEvent tcStarted)
    {
        Logger.LogToolCallStarted("ReActAgent", tcStarted.ToolCallId, tcStarted.FunctionName);
        yield return CreateToolCallStart(tcStarted.ToolCallId, tcStarted.FunctionName);
    }

    private IEnumerable<IEvent> HandleToolCallArgumentsEvent(ToolCallArgumentsEvent tcArgs)
    {
        Logger.LogToolCallArguments("ReActAgent", tcArgs.ToolCallId, tcArgs.ArgumentsDelta);
        yield return CreateToolCallArgs(tcArgs.ToolCallId, tcArgs.ArgumentsDelta);
    }

    private IEnumerable<IEvent> HandleToolCallFinishedEvent(ToolCallFinishedEvent tcFinished, AgentRuntimeData runtime)
    {
        Logger.LogToolCallFinished("ReActAgent", tcFinished.ToolCallId, tcFinished.FunctionName, tcFinished.Arguments);
        runtime.RegisterToolCall(tcFinished.ToolCallId, tcFinished.FunctionName, tcFinished.Arguments);
        yield return CreateToolCallEnd(tcFinished.ToolCallId);
    }

    private IEnumerable<IEvent> HandleStreamCompletedEvent(StreamCompletedEvent completed, AgentRuntimeData runtime)
    {
        Logger.LogStreamCompleted("ReActAgent", completed.FinishReason, completed.Usage);
        runtime.TrackUsage(completed.Usage);

        // Flush any remaining text content
        var flushContentMessage = runtime.FlushContentMessage();
        if (flushContentMessage != null)
        {
            yield return CreateTextMessageEnd(flushContentMessage);
        }

        // Flush any remaining reasoning content
        var flushReasoningMessage = runtime.FlushReasoningMessage();
        if (flushReasoningMessage != null)
        {
            yield return CreateReasoningMessageEnd(flushReasoningMessage);
        }
    }
}
