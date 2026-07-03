using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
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
/// Messages and state are persisted after each assistant response and each tool result,
/// ensuring conversation history and interrupt state survive crashes.
///
/// <para><b>Interrupt Support:</b></para>
/// <para>
/// When a tool returns a <see cref="ToolResult"/> with <see cref="ToolResult.Interrupt"/> set,
/// the agent pauses execution by emitting <see cref="RunFinished{T}"/> with outcome type "interrupt".
/// The client should resolve the interrupt and start a new run via
/// <see cref="AgentRunInput.ResolvedInterrupts"/> to resume the agent loop.
/// </para>
/// </summary>
/// <typeparam name="T">The structured JSON output type for the agent's final result.
/// When <c>T</c> is <see cref="string"/>, the LLM's final text answer is used directly.
/// For other types, the final answer is expected to be JSON and is deserialized into <c>T</c>.</typeparam>
public partial class ReActAgent<T> : AgentBase<T>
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
            config.StateStorage,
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
        await LoadContextAsync(threadId, input, runtime, cancellationToken);
        
        // Emit RunStarted at the beginning
        Logger.LogAgentEvent("ReActAgent", "RunStarted", $"threadId={threadId}, runId={input.RunId}");
        yield return CreateRunStarted(threadId, input);
        
        // ── Resume from interrupt ──
        // If there are pending interrupts from a previous run, the client MUST provide
        // resolved interrupts to resume. A new run without resume data or with invalid
        // resume data is an error.
        var hasResumeError = false;
        foreach (var e in HandleResumeInterrupts(input, runtime))
        {
            if (e is RunError)
                hasResumeError = true;
            yield return e;
            if (hasResumeError)
                yield break;
        }
        if (hasResumeError)
            yield break;
        runtime.AddNewMessages(input.InputMessages);
        
        // Persist after loading context and applying resolved interrupts, before the first LLM call
        await PersistContextAsync(threadId, runtime, cancellationToken);

        runtime.MaxIterations = _config.MaxIterations;
        while (runtime.TryAdvanceIteration())
        {
            cancellationToken.ThrowIfCancellationRequested();

            Logger.LogAgentEvent("ReActAgent", "StepStarted", $"iteration={runtime.Iteration}");
            yield return CreateStepStarted(runtime.Iteration);

            var llmRequest = BuildLlmRequest(runtime.Messages, runtime.Iteration == 0 && input.ResolvedInterrupts is not { Count: > 0 });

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
            await PersistContextAsync(threadId, runtime, cancellationToken);

            if (!hasToolCalls)
            {
                Logger.LogAgentEvent("ReActAgent", "StepFinished", $"iteration={runtime.Iteration}, finalText=true");
                yield return CreateStepFinished(runtime.Iteration, runtime.TotalUsage);

                // Find the last AssistantTextMessage and convert its content to T
                if (TryGetFinalResult(runtime.Messages, out var result))
                {
                    Logger.LogAgentEvent("ReActAgent", "RunFinished", $"final result parsed successfully, type={typeof(T).Name}");
                    yield return CreateRunFinished("success", result, runtime.TotalUsage);
                }
                else
                {
                    Logger.LogAgentEvent("ReActAgent", "RunError", "parse_error — cannot parse final result");
                    yield return CreateRunError("Cannot parse final result from assistant messages.", code: "parse_error", usage: runtime.TotalUsage);
                }
                yield break;
            }

            await foreach (var e in ExecuteToolCallsAsync(threadId, runtime, cancellationToken))
                yield return e;

            // ── Check for interrupt after tool execution ──
            if (runtime.StateSnapshot.PendingInterrupts is { Count: > 0 })
            {
                Logger.LogAgentEvent("ReActAgent", "StepFinished", $"iteration={runtime.Iteration}, interrupted=true");
                yield return CreateStepFinished(runtime.Iteration, runtime.TotalUsage);

                // Emit state and messages snapshots before RunFinished so that
                // clients can rebuild their UI state without querying storage.
                yield return new StateSnapshot
                {
                    Snapshot = new Dictionary<string, object>
                    {
                        ["iteration"] = runtime.Iteration,
                        ["pendingInterrupts"] = runtime.StateSnapshot.PendingInterrupts,
                        ["runId"] = runtime.RunId ?? "",
                        ["threadId"] = runtime.ThreadId ?? ""
                    }
                };
                
                yield return new MessagesSnapshot
                {
                    Messages = runtime.Messages
                };

                Logger.LogAgentEvent("ReActAgent", "RunFinished",  $"iteration={runtime.Iteration}, interrupted=true, pendingInterrupts={runtime.StateSnapshot.PendingInterrupts.Count}");

                yield return CreateRunFinished(
                    "interrupt",
                    default,
                    runtime.TotalUsage,
                    runtime.StateSnapshot.PendingInterrupts);
                yield break;
            }

            Logger.LogAgentEvent("ReActAgent", "StepFinished", $"iteration={runtime.Iteration}, toolCalls={runtime.ToolCallsInThisIteration.Count}");
            yield return CreateStepFinished(runtime.Iteration, runtime.TotalUsage);
        }

        // Fallback: max iterations reached without a final answer
        Logger.LogAgentEvent("ReActAgent", "RunError", "maxIterations — no final answer");
        yield return CreateRunError("Maximum iterations reached without producing a final answer.", code: "max_iterations", usage: runtime.TotalUsage);
    }
}
