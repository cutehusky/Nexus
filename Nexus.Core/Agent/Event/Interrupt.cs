using System.Collections.Generic;

namespace Nexus.Core.Agent.Event;

/// <summary>
/// Represents the outcome of an agent run.
/// Used in <see cref="RunFinished{T}"/> to indicate how the run terminated.
/// </summary>
public class RunOutcome
{
    /// <summary>
    /// The type of outcome: "success" or "interrupt"
    /// </summary>
    public string Type { get; init; } = "success";

    /// <summary>
    /// When Type is "interrupt", contains the interrupts that need to be resolved.
    /// Must be non-empty for interrupt outcomes.
    /// </summary>
    public IReadOnlyList<Agent.Interrupt>? Interrupts { get; init; }
}
