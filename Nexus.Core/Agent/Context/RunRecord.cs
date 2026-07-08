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
    public int? Iteration { get; init; }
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
    /// State snapshot at the end of this run.
    /// Contains key-value state data and pending interrupt info.
    /// </summary>
    public AgentRunSnapshot StateSnapshot { get; set; } = new();

    /// <summary>
    /// Optional checkpoint for crash recovery.
    /// Stores the iteration count and token usage at the time of the last persist
    /// so that a failed run can be retried from the correct position.
    /// Set automatically by <see cref="AgentBase{T}.PersistContextAsync"/>.
    /// </summary>
    public AgentCheckpoint? Checkpoint { get; set; }

    /// <summary>
    /// Whether this run has completed successfully.
    /// When false (and a run exists), the run may have a checkpoint for error recovery.
    /// </summary>
    public bool IsFinished { get; set; }
}
