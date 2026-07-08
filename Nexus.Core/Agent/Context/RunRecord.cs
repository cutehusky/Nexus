using System.Collections.Generic;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;

namespace Nexus.Core.Agent.Context;

/// <summary>
/// DTO for serializing agent run checkpoint data to/from JSON.
/// Stores the iteration count and token usage at the time of the checkpoint
/// so that a failed run can be retried from the correct position.
/// </summary>
public class AgentCheckpoint
{
    public int Iteration { get; init; }
    public LlmUsage? TotalUsage { get; init; }
}

/// <summary>
/// Represents a single run's persisted data in the agent context store.
///
/// <para>Each run has its own message list (only messages generated within
/// that run), a state snapshot, and an optional checkpoint for crash recovery.
/// Runs form a parent-child chain enabling branching within a thread.
/// To get the full conversation for a run, messages are aggregated
/// by walking up the <see cref="ParentRunId"/> chain.</para>
/// </summary>
public class RunRecord
{
    /// <summary>Unique identifier for this run.</summary>
    public string RunId { get; init; } = string.Empty;

    /// <summary>
    /// The parent run ID for branching.
    /// Null for root runs within a thread.
    /// </summary>
    public string? ParentRunId { get; init; }

    /// <summary>The conversation thread this run belongs to.</summary>
    public string ThreadId { get; init; } = string.Empty;

    /// <summary>
    /// Messages produced in this run only (not including parent messages).
    /// To get the full conversation, use <see cref="IRunStore.GetAggregatedMessagesAsync"/>.
    /// </summary>
    public List<IMessage> Messages { get; set; } = [];

    /// <summary>
    /// Contains the interrupts that caused the previous run to pause.
    /// Empty list means no pending interrupts.
    /// Used on resume to correlate resolved interrupts with
    /// the original interrupt requests.
    /// </summary>
    public IReadOnlyList<Interrupt> PendingInterrupts { get; set; } = [];

    /// <summary>
    /// Tool calls that were pending when an interrupt occurred during tool execution.
    /// On resume, these are executed before the next LLM call to avoid the LLM
    /// seeing incomplete tool results in the message history.
    ///
    /// <para>Each entry carries the tool call identity and optional <see cref="PendingToolCall.MessageId"/>
    /// referencing the <c>AssistantMessage</c> that originally contained it.
    /// <c>IsInterruptResolved</c> is inferred from <c>MessageId</c>: if <c>MessageId</c>
    /// is empty (<c>null</c> or <c>string.Empty</c>), the tool call was registered from
    /// an interrupt resolution; otherwise it was registered from the LLM stream.</para>
    ///
    /// <para>Cleared after execution on resume. Null when no pending tool calls exist.</para>
    /// </summary>
    public IReadOnlyList<PendingToolCall>? PendingToolCalls { get; set; }

    /// <summary>
    /// State snapshot at the end of this run.
    /// Contains key-value state data and the output result.
    /// </summary>
    public AgentState State { get; set; } = new();

    /// <summary>
    /// Optional checkpoint for crash recovery.
    /// Stores the iteration count and token usage at the time of the last persist
    /// so that a failed run can be retried from the correct position.
    /// Set automatically by <see cref="AgentBase{T}.PersistContextAsync"/>.
    /// </summary>
    public AgentCheckpoint? Checkpoint { get; set; }

    /// <summary>
    /// The final output result produced by the agent run.
    /// Populated when the run completes with a result (success or interrupt).
    /// Stored as <see cref="object"/>? to avoid making this generic;
    /// consumers can cast to the expected type.
    /// </summary>
    public object? Result { get; set; }

    /// <summary>
    /// Whether the run completed successfully.
    /// When <c>false</c> and <see cref="IsFinished"/> is <c>true</c>,
    /// indicates the run failed with an error (see <see cref="ErrorMessage"/>).
    /// When <c>true</c> and <see cref="PendingInterrupts"/> is non-empty,
    /// the run was paused for human input (not a failure).
    /// Default is <c>true</c>.
    /// </summary>
    public bool Success { get; set; } = true;

    /// <summary>
    /// Error message if the run failed.
    /// Populated when <see cref="Success"/> is <c>false</c> and
    /// the run completed with an error (not an interrupt).
    /// </summary>
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// Whether this run has completed successfully.
    /// When false (and a run exists), the run may have a checkpoint for error recovery.
    /// </summary>
    public bool IsFinished { get; set; }
}
