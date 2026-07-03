using System.Collections.Generic;

namespace Nexus.Core.Agent.Event;

/// <summary>
/// Represents an interruption that pauses an agent run for human input.
/// When a run encounters an interrupt, it emits RunFinished with an outcome
/// of type "interrupt", containing a non-empty array of Interrupt items.
/// The client resumes by starting a new run whose RunAgentInput includes
/// a resume array addressing every open interrupt.
/// </summary>
public class Interrupt
{
    /// <summary>
    /// Unique identifier for this interrupt.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// The reason for the interrupt, describing what input is needed.
    /// </summary>
    public string Reason { get; init; } = string.Empty;

    /// <summary>
    /// The type of interrupt (e.g., "user_input", "confirmation", "tool_approval").
    /// </summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>
    /// Optional structured data associated with the interrupt,
    /// providing context for the human to respond.
    /// </summary>
    public IReadOnlyDictionary<string, object>? Data { get; init; }
}

/// <summary>
/// Represents the outcome of an agent run.
/// Used in <see cref="RunFinished"/> to indicate how the run terminated.
/// </summary>
public class RunOutcome
{
    /// <summary>
    /// The type of outcome: "success" or "interrupt" or "maxIterations"
    /// </summary>
    public string Type { get; init; } = "success";

    /// <summary>
    /// When Type is "interrupt", contains the interrupts that need to be resolved.
    /// Must be non-empty for interrupt outcomes.
    /// </summary>
    public IReadOnlyList<Interrupt>? Interrupts { get; init; }
}
