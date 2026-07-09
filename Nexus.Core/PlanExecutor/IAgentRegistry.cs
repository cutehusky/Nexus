using System.Collections.Generic;
using System.Threading;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;

namespace Nexus.Core.PlanExecutor;

/// <summary>
/// Routes plan steps to the appropriate specialized sub-agent for execution.
/// Each step has a <see cref="PlanStepState.StepType"/> tag (e.g., "search", "code", "read")
/// that the registry uses to select the correct agent.
///
/// Implementations return <see cref="IAgent{T}"/> instances that own their own
/// <see cref="AgentRuntimeData"/> (messages, state, tools). The outer planner loop
/// creates a fresh <see cref="AgentRunInput"/> for each step execution and forwards
/// the resulting events upstream.
/// </summary>
public interface IAgentRegistry
{
    /// <summary>
    /// Finds a registered agent by its unique ID.
    /// Returns null if no agent with the given ID is registered.
    /// </summary>
    IAgent<string>? FindAgentById(string id);

    /// <summary>
    /// Executes a sub-agent for the given step and returns its streaming events.
    /// Creates a fresh run input using the pattern:
    /// <list type="bullet">
    ///   <item><description><b>System Message</b> — structured global plan state
    ///   (all steps with statuses and results) via <paramref name="planExecutorAgentState"/>.</description></item>
    ///   <item><description><b>User Message</b> — the single step description
    ///   from <paramref name="step"/>.</description></item>
    /// </list>
    /// This follows the principle: <b>global in System, local in User</b>.
    ///
    /// <para>When <paramref name="restoreData"/> is provided (non-null), the registry
    /// creates the sub-agent with a <b>new</b> RunId and sets the restored data's
    /// <see cref="SubAgentRestoreData.PreviousRunId"/> as the <c>ParentRunId</c>.
    /// This causes the sub-agent to load the aggregated messages from the previous
    /// interrupted run, preserving conversation history across the restore.</para>
    /// </summary>
    /// <param name="step">The plan step to execute.</param>
    /// <param name="planExecutorAgentState">The global plan state to inject as system context.</param>
    /// <param name="threadId">The parent thread ID (for correlation).</param>
    /// <param name="restoreData">
    /// Optional restore data captured from a previous interrupted sub-agent run.
    /// When non-null, the sub-agent is created as a new branch from the previous run
    /// with the full conversation history preserved. The sub-agent's pending tool calls
    /// and state snapshot are also reconstructed from this data.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    IAsyncEnumerable<IEvent> ExecuteStepAsync(
        PlanStepState step,
        PlanExecutorAgentRuntimeData planExecutorAgentState,
        string threadId,
        SubAgentRestoreData? restoreData,
        CancellationToken cancellationToken);
}
