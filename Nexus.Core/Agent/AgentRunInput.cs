using System.Collections.Generic;
using Nexus.Core.Agent.Messages;

namespace Nexus.Core.Agent;

/// <summary>
/// Input data for a single agent run.
/// When resuming an interrupted run, <see cref="ResolvedInterrupts"/> carries
/// the human responses that resolve the pending interrupts from the previous run.
/// </summary>
public class AgentRunInput
{
    /// <summary>
    /// Unique identifier for this run.
    /// </summary>
    public string RunId { get; set; } = string.Empty;

    /// <summary>
    /// Optional lineage pointer for branching/time travel.
    /// If present, refers to a prior run within the same thread,
    /// creating a git-like append-only log.
    /// </summary>
    public string? ParentRunId { get; set; }

    /// <summary>
    /// The new input messages (typically user messages) to process in this run.
    /// </summary>
    public IReadOnlyList<UserMessage> InputMessages { get; init; } = [];

    /// <summary>
    /// Optional system messages that carry the global context for this run.
    ///
    /// <para>In the Plan-Execute pattern, the global plan state (all steps,
    /// their statuses, and results) should be placed here, while the current
    /// single-step instruction goes into <see cref="InputMessages"/>.
    /// This follows the principle: <b>global in System, local in User</b>.</para>
    ///
    /// <para>These messages are prepended to the message list before the
    /// agent loop processes the run, establishing background context without
    /// competing for the LLM's immediate action attention.</para>
    /// </summary>
    public IReadOnlyList<SystemMessage>? SystemMessages { get; init; }

    /// <summary>
    /// When resuming an interrupted run, contains the resolved responses
    /// from the human for each pending interrupt. These are injected as
    /// tool results before the agent loop continues.
    /// </summary>
    public IReadOnlyList<ResolvedInterrupt>? ResolvedInterrupts { get; set; }
}
