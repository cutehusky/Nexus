using System;
using System.Collections.Generic;
using Nexus.Core.Agent.Context;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;

namespace Nexus.Core.Agent;

/// <summary>
/// Holds mutable runtime state for a single agent execution.
/// This class is a pure data store — it only stores data and provides
/// data manipulation operations. It does NOT create or expose event objects.
/// Event creation is the responsibility of <see cref="AgentBase{T}"/>.
///
/// <para>Message layering:</para>
/// <list type="bullet">
///   <item><see cref="_messages"/> — cached full conversation (parent chain + current run messages).
///   Used to build LLM requests. Set via <see cref="SetMessages"/> at load time.</item>
///   <item><see cref="CurrentRun"/>.<see cref="RunRecord.Messages"/> — messages generated
///   ONLY in this run. Persisted via <see cref="IRunStore"/>.</item>
/// </list>
/// </summary>
public class AgentRuntimeData
{
    // ── Private fields ──

    /// <summary>
    /// Cached full conversation: parent chain messages + current run messages.
    /// Set by <see cref="SetMessages"/> and appended to by <see cref="AddNewMessages"/> / <see cref="AddNewMessage"/>.
    /// Used to build LLM requests — this is NOT persisted directly.
    /// </summary>
    private readonly List<IMessage> _messages = [];

    // ── Read-only data access ──

    /// <summary>
    /// The working message list built from conversation history + new input + assistant/tool responses.
    /// This is the cached full conversation including parent chain messages.
    /// </summary>
    public IReadOnlyList<IMessage> Messages => _messages;

    /// <summary>
    /// Setter is protected to allow derived classes (e.g., <see cref="ReAct.ReActAgentRuntimeData"/>)
    /// to reset iteration-scoped usage during their own <see cref="ResetIterationState"/> override.
    /// </summary>
    public LlmUsage? IterationUsage { get; private set; }
    
    /// <summary>
    /// Accumulated token usage across all LLM calls in this run.
    /// </summary>
    public LlmUsage? TotalUsage { get; private set; }

    /// <summary>
    /// The current iteration index in the agent loop.
    /// </summary>
    public int Iteration { get; private set; }

    /// <summary>
    /// Maximum number of iterations allowed. Set before the loop begins.
    /// </summary>
    public int MaxIterations { get; set; }

    /// <summary>
    /// The conversation thread ID for this execution.
    /// </summary>
    public string ThreadId { get; init; } = null!;

    /// <summary>
    /// The run ID for this execution.
    /// </summary>
    public string RunId { get; init; } = null!;

    /// <summary>
    /// A unique trace identifier for correlating all log entries
    /// associated with this agent run across the system.
    /// </summary>
    public string? TraceId { get; init; }

    private RunRecord? _currentRun;
    public void SetCurrentRun(RunRecord runRecord)
    {
        _currentRun = runRecord ?? throw new ArgumentNullException(nameof(runRecord));
    }

    /// <summary>
    /// The current run record loaded from <see cref="IRunStore"/>.
    /// Its <see cref="RunRecord.Messages"/> list contains ONLY messages
    /// generated in this run (not parent chain messages).
    /// </summary>
    public RunRecord CurrentRun => _currentRun ?? throw new InvalidOperationException(
        "CurrentRun is not loaded. Call LoadRunAsync() before accessing CurrentRun.");

    // ── Message operations ──

    /// <summary>
    /// Sets the cached message list (typically from parent-chain aggregation).
    /// These messages are NOT added to <see cref="CurrentRun"/> — they are the
    /// existing conversation history from parent runs.
    /// The new-message tracking is cleared since these are "known" history.
    /// </summary>
    public void SetMessages(IEnumerable<IMessage> messages)
    {
        _messages.Clear();
        _messages.AddRange(messages);
    }
    
    /// <summary>
    /// Adds messages to both the working cache AND the current run record.
    /// These are tracked as "new" for persistence.
    /// </summary>
    public void AddNewMessages(IEnumerable<IMessage> messages)
    {
        foreach (var msg in messages)
        {
            _messages.Add(msg);
            CurrentRun?.Messages.Add(msg);
        }
    }

    /// <summary>
    /// Adds a single message to both the working cache AND the current run record.
    /// This is the primary method for adding assistant responses, tool results, etc.
    /// </summary>
    public void AddNewMessage(IMessage message)
    {
        _messages.Add(message);
        CurrentRun?.Messages.Add(message);
    }

    // ── Iteration management ──

    /// <summary>
    /// Attempts to begin a new iteration.
    /// The first call always succeeds (Iteration = 0).
    /// Subsequent calls increment the counter and reset per-iteration state.
    /// Returns false when <see cref="Iteration"/> reaches <see cref="MaxIterations"/>.
    /// </summary>
    public bool TryAdvanceIteration()
    {
        if (Iteration >= MaxIterations)
            return false;

        if (Iteration > 0)
            ResetIterationState();
        
        Iteration++;
        return true;
    }
    
    /// <summary>
    /// Resets per-iteration state: clears builders, tool call lists, and message IDs.
    /// </summary>
    protected virtual void ResetIterationState()
    {
        IterationUsage = null;
    }

    // ── Usage tracking ──

    /// <summary>
    /// Adds usage from a completed stream to the running total.
    /// </summary>
    public void TrackUsage(LlmUsage? usage)
    {
        if (usage == null) return;
        IterationUsage = IterationUsage == null
            ? usage
            : IterationUsage + usage;
        TotalUsage = TotalUsage == null
            ? usage
            : TotalUsage + usage;
    }

    public void SetRunFinishedWithError(string errorMessage)
    {
        CurrentRun.Result = null;
        CurrentRun.ErrorMessage = errorMessage;
        CurrentRun.Success = false;
        CurrentRun.IsFinished = true;
    }
    
    public virtual void SetRunFinishedWithInterrupt(
       IReadOnlyList<Interrupt> pendingInterrupts
    )
    {
        CurrentRun.Result = null;
        CurrentRun.PendingInterrupts = pendingInterrupts;
        CurrentRun.Success = true;
        CurrentRun.IsFinished = true;
    }
    
    public void SetRunFinishedSuccessfully<T>(
        T result
    ) {
        CurrentRun.Result = result;
        CurrentRun.ErrorMessage = null;
        CurrentRun.Success = true;
        CurrentRun.IsFinished = true;
    }

    public virtual void Restore(AgentCheckpoint checkpoint)
    {
        Iteration = checkpoint.Iteration;
        TotalUsage = checkpoint.TotalUsage;
    }

    /// <summary>
    /// Builds a checkpoint from the current runtime data.
    /// Override in derived classes to include additional state in the checkpoint.
    /// </summary>
    public virtual AgentCheckpoint BuildCheckpoint()
    {
        return new AgentCheckpoint
        {
            Iteration = Iteration,
            TotalUsage = TotalUsage,
        };
    }
}
