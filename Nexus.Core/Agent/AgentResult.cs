using Nexus.Core.Agent.Context;
using Nexus.Core.Agent.Event;

namespace Nexus.Core.Agent
{
    /// <summary>
    /// Represents the result of an agent execution.
    /// When <see cref="Success"/> is false and <see cref="Outcome"/> has
    /// <c>Type == "interrupt"</c>, the run was paused for human input.
    /// The client should resolve the interrupts and start a new run via
    /// <see cref="AgentRunInput.ResolvedInterrupts"/>.
    /// </summary>
    public record AgentResult<T>
    {
        /// <summary>
        /// The structured output of the agent run.
        /// Only valid when <see cref="Success"/> is true, or when
        /// the outcome is an interrupt with partial progress data.
        /// </summary>
        public T? Result { get; init; }

        /// <summary>
        /// Optional snapshot of the agent's runtime state at the end of the run.
        /// </summary>
        public AgentRunSnapshot RunSnapshot { get; init; }

        /// <summary>
        /// Whether the execution completed successfully.
        /// When false and <see cref="Outcome"/> is "interrupt",
        /// the run was paused for human input (not a failure).
        /// </summary>
        public bool Success { get; init; } = true;

        /// <summary>
        /// Error message if execution failed.
        /// Populated when <see cref="Success"/> is false and
        /// there is no interrupt outcome.
        /// </summary>
        public string? ErrorMessage { get; init; }

        /// <summary>
        /// The outcome of the agent run.
        /// When <c>Type == "interrupt"</c>, contains the <see cref="Interrupt"/> items
        /// that need human resolution before the run can continue.
        /// </summary>
        public RunOutcome? Outcome { get; init; }
    }
}
