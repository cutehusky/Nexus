using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.Logger;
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
            config.ToolCollections,
            config.ModelConfig,
            config.IncludeSystemPromptEachRequest,
            config.RunStore)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        if (_config.LlmProvider == null)
            throw new ArgumentNullException(nameof(config), $"{nameof(ReActConfig)}.{nameof(ReActConfig.LlmProvider)} is required.");
    }

    /// <inheritdoc />
    protected override AgentRuntimeData CreateRuntimeData(string threadId, string runId, string traceId)
    {
        return new ReActAgentRuntimeData
        {
            ThreadId = threadId,
            RunId = runId,
            TraceId = traceId,
        };
    }

    /// <inheritdoc />
    protected override async IAsyncEnumerable<IEvent> StreamAsyncCore(
        string threadId,
        AgentRunInput input,
        AgentRuntimeData runtime,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var reactRuntime = (ReActAgentRuntimeData)runtime;
        
        Logger.LogAgentInfo("ReActAgent", "StreamAsync starting", runtime);
        var isNewRun = await BuildContextAsync(threadId, input, runtime, cancellationToken);

        // Emit RunStarted at the beginning
        yield return CreateRunStarted(threadId, input);
        
        if (isNewRun)
        {
            // ── Resume from interrupt ──
            // If there are pending interrupts from a previous run, the client MUST provide
            // resolved interrupts to resume. A new run without resume data or with invalid
            // resume data is an error.
            // For InterruptReasons.ToolCall interrupts, the tool is actually executed
            // with the (potentially user-edited) arguments from the resolved payload.
            var hasResumeError = false;
            await foreach (var e in HandleResumeInterrupts(input, runtime, cancellationToken))
            {
                if (e is RunError)
                    hasResumeError = true;
                yield return e;
                if (hasResumeError)
                    yield break;
            }
            if (hasResumeError)
                yield break;
            
            // ── Resume pending tool calls from interrupted run ──
            // If the previous run was interrupted during tool execution, there may be
            // remaining tool calls saved in CurrentRun.PendingToolCalls.
            // Append them to any tool calls already registered by HandleResumeInterrupts
            // so they all get executed before the next LLM call.
            if (runtime.CurrentRun.PendingToolCalls is { Count: > 0 })
            {
                Logger.LogAgentInfo("ReActAgent",
                    $"Appending {runtime.CurrentRun.PendingToolCalls.Count} pending tool call(s) " +
                    $"from interrupted run for execution before next LLM call...", runtime);

                reactRuntime.AppendToolCalls(runtime.CurrentRun.PendingToolCalls);
                runtime.CurrentRun.PendingToolCalls = null;
            }
            
            // Add input messages for the new branch run after loading parent messages
            runtime.AddNewMessages(input.InputMessages);
            
            // Persist after loading context and applying resolved interrupts, before the first LLM call
            await PersistContextAsync(threadId, runtime, cancellationToken);
        }
        
        runtime.MaxIterations = _config.MaxIterations;
        while (runtime.TryAdvanceIteration())
        {
            cancellationToken.ThrowIfCancellationRequested();

            // ── Crash-recovery: recover checkpoint tool calls ──
            // ResetIterationState() (called inside TryAdvanceIteration when
            // Iteration > 0) clears _toolCallsInThisIteration. Restore() saved
            // a backup via _pendingToolCallBackup. Re-inject it here.
            if (reactRuntime.TryRecoverPendingToolCalls())
            {
                Logger.LogAgentInfo("ReActAgent",
                    $"Recovered pending tool call(s) from checkpoint backup " +
                    $"(iteration={runtime.Iteration})", runtime);
            }

            yield return CreateStepStarted(runtime.Iteration);

            // ── Resume detection ──
            // If tool calls exist after TryAdvanceIteration, they were:
            // 1. Registered by HandleResumeInterrupts (interrupt-resolved tools)
            // 2. Not finished in the previous run stored in CurrentRun.PendingToolCalls
            // 3. Recovered from _pendingToolCallBackup (crash recovery)
            // In any of these cases, we are resuming tool execution and should skip the LLM call.
            var isResumingToolExecution = reactRuntime.HasToolCallsInThisIteration;

            if (isResumingToolExecution)
            {
                Logger.LogAgentInfo("ReActAgent",
                    $"Resuming tool execution: {reactRuntime.ToolCallsInThisIteration.Count} tool(s) remaining to execute",
                    runtime);
            }
            else
            {
                var llmRequest = BuildLlmRequest(runtime.Messages,
                    runtime.Iteration == 0 && input.ResolvedInterrupts is not { Count: > 0 }, runtime.TraceId);

                var loggedStream = Logger.LogLlmStream("ReActAgent",
                    _config.LlmProvider.StreamAsync(llmRequest, cancellationToken), cancellationToken);
                await foreach (var streamEvent in loggedStream)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    foreach (var e in HandleLlmStreamEvent(streamEvent, runtime))
                        yield return e;
                }
                // Persist after stream completion (or after resume detection),
                // before tool execution, to ensure all messages are saved.
                await PersistContextAsync(threadId, runtime, cancellationToken);
            }

            var hasToolCalls = reactRuntime.HasToolCallsInThisIteration;
            if (!hasToolCalls) // finish run if no tool calls were generated
            {
                // Find the last AssistantTextMessage and convert its content to T
                if (TryGetFinalResult(runtime.Messages, out var result))
                {
                    runtime.SetRunFinishedSuccessfully(result);
                    await PersistContextAsync(threadId, runtime, cancellationToken);
                    
                    yield return CreateStepFinished(runtime.Iteration, runtime.IterationUsage);
                
                    Logger.LogAgentInfo("ReActAgent", $"Final result parsed successfully: {result}", runtime);
                    yield return CreateRunFinished("success", result, runtime.TotalUsage);
                }
                else
                {
                    const string errorMsg = "Cannot parse final result from assistant messages.";
                    runtime.SetRunFinishedWithError(errorMsg);
                    await PersistContextAsync(threadId, runtime, cancellationToken);
                    
                    yield return CreateStepFinished(runtime.Iteration, runtime.IterationUsage);
                    
                    Logger.LogAgentInfo("ReActAgent", errorMsg, runtime);
                    yield return CreateRunError(errorMsg, code: "parse_error", usage: runtime.TotalUsage);
                }
                
                yield break;
            }

            await foreach (var e in ExecuteToolCallsAsync(threadId, runtime, cancellationToken))
                yield return e;

            // ── Check for interrupt after tool execution ──
            if (runtime.CurrentRun.PendingInterrupts is { Count: > 0 })
            {
                yield return CreateStepFinished(runtime.Iteration, runtime.TotalUsage);
                
                Logger.LogAgentInfo("ReActAgent", "Run interrupted after tool execution", runtime);
                yield return CreateRunFinished(
                    "interrupt",
                    default,
                    runtime.TotalUsage,
                    runtime.CurrentRun.PendingInterrupts
                );
                yield break;
            }

            yield return CreateStepFinished(runtime.Iteration, runtime.TotalUsage);
        }

        // Fallback: max iterations reached without a final answer
        const string maxIterErrorMsg = "Maximum iterations reached without producing a final answer.";
        runtime.SetRunFinishedWithError(maxIterErrorMsg);
        await PersistContextAsync(threadId, runtime, cancellationToken);
        
        Logger.LogAgentInfo("ReActAgent", maxIterErrorMsg, runtime);
        yield return CreateRunError(maxIterErrorMsg, code: "max_iterations", usage: runtime.TotalUsage);
    }
}
