using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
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
    /// Executes a sub-agent for the given step and returns its streaming events.
    /// Creates a fresh run input using the pattern:
    /// <list type="bullet">
    ///   <item><description><b>System Message</b> — structured global plan state
    ///   (all steps with statuses and results) via <paramref name="planExecutorAgentState"/>.</description></item>
    ///   <item><description><b>User Message</b> — the single step description
    ///   from <paramref name="step"/>.</description></item>
    /// </list>
    /// This follows the principle: <b>global in System, local in User</b>.
    /// </summary>
    /// <param name="step">The plan step to execute.</param>
    /// <param name="planExecutorAgentState">The global plan state to inject as system context.</param>
    /// <param name="threadId">The parent thread ID (for correlation).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    IAsyncEnumerable<IEvent> ExecuteStepAsync(
        PlanStepState step,
        PlanExecutorAgentRuntimeData planExecutorAgentState,
        string threadId,
        CancellationToken cancellationToken);
}
