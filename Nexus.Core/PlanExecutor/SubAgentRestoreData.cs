using System.Collections.Generic;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Context;

namespace Nexus.Core.PlanExecutor;

/// <summary>
/// Carries the sub-agent's captured state across a PlanExecutor checkpoint restore.
/// When a sub-agent is interrupted, the PlanExecutor captures its runtime data
/// (checkpoint, pending interrupts, pending tool calls) into the
/// <see cref="PlanExecutorAgentRuntimeData"/>. On restore, this data is passed
/// back to <see cref="IAgentRegistry.ExecuteStepAsync"/> so the sub-agent can
/// be reconstructed.
///
/// <para>The sub-agent's messages are NOT stored here — they remain in the
/// shared <see cref="IRunStore"/> under <see cref="PreviousRunId"/>.
/// On restore, the registry sets <c>ParentRunId = PreviousRunId</c>, causing
/// <see cref="AgentBase{T}.BuildContextAsync"/> to load aggregated messages
/// from the parent run chain automatically.</para>
/// </summary>
public class SubAgentRestoreData
{
    /// <summary>
    /// The original RunId used by the sub-agent before the interrupt.
    /// Used as the <c>ParentRunId</c> for the new sub-agent run so that
    /// the aggregated messages from the previous run are loaded.
    /// </summary>
    public string PreviousRunId { get; init; } = string.Empty;

    /// <summary>
    /// The sub-agent's checkpoint data (iteration, usage, pending tool calls).
    /// </summary>
    public AgentCheckpoint? Checkpoint { get; init; }

    /// <summary>
    /// The sub-agent's pending interrupts that caused the pause.
    /// </summary>
    public IReadOnlyList<Interrupt>? PendingInterrupts { get; init; }

    /// <summary>
    /// The sub-agent's pending tool calls not yet executed at interrupt time.
    /// </summary>
    public IReadOnlyList<PendingToolCall>? PendingToolCalls { get; init; }
}
