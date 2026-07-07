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
    /// Gets a sub-agent capable of executing the given step type.
    /// The agent's messages and state are ephemeral — they live only for the duration
    /// of the step execution and are discarded afterward.
    /// </summary>
    /// <param name="stepType">
    /// The type/category of step to execute (e.g., "search", "code", "read", "write").
    /// If null or unrecognized, the default agent is returned.
    /// </param>
    /// <returns>An agent that can execute this step type.</returns>
    IAgent<string> GetAgentForStep(string? stepType);

    /// <summary>
    /// Executes a sub-agent for the given step and returns its streaming events.
    /// Creates a fresh run input with the step description, runs the sub-agent,
    /// and yields all events.
    /// </summary>
    /// <param name="step">The plan step to execute.</param>
    /// <param name="threadId">The parent thread ID (for correlation).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    IAsyncEnumerable<IEvent> ExecuteStepAsync(
        PlanStepState step,
        string threadId,
        CancellationToken cancellationToken);
}
