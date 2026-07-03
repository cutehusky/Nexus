using System.Collections.Generic;
using Nexus.Core.LLM;

namespace Nexus.Core.Agent.Event;

/// <summary>
/// Signals the start of an agent run.
/// The RunStarted event is the first event emitted when an agent begins processing a request.
/// It establishes a new execution context identified by a unique runId.
/// This event serves as a marker for frontends to initialize UI elements such as
/// progress indicators or loading states.
/// </summary>
public class RunStarted : EventBase
{
    public override string Type => "run_started";

    /// <summary>
    /// ID of the conversation thread.
    /// </summary>
    public string ThreadId { get; init; } = string.Empty;

    /// <summary>
    /// ID of the agent run.
    /// </summary>
    public string RunId { get; init; } = string.Empty;

    /// <summary>
    /// Optional lineage pointer for branching/time travel.
    /// If present, refers to a prior run within the same thread,
    /// creating a git-like append-only log.
    /// </summary>
    public string? ParentRunId { get; init; }

    /// <summary>
    /// Optional exact agent input payload that was sent to the agent for this run.
    /// May omit messages already present in history; compactEvents() will normalize.
    /// </summary>
    public object? Input { get; init; }
}

/// <summary>
/// Signals the end of an agent run.
/// Every run terminates with either RunFinished or RunError.
/// RunFinished has an optional outcome discriminated union:
/// omitted — legacy producer that has not yet adopted the interrupt-aware lifecycle.
/// outcome: { type: "success" } — the run completed normally.
/// outcome: { type: "interrupt", interrupts: [...] } — the run paused for human input.
/// </summary>
/// <typeparam name="T">The structured output type of the agent run.</typeparam>
public class RunFinished<T> : EventBase
{
    public override string Type => "run_finished";

    /// <summary>
    /// Optional outcome discriminated union.
    /// Omitted on legacy producers that have not yet adopted the interrupt-aware lifecycle.
    /// "success" — the run completed normally.
    /// "interrupt" — the run paused for human input with a non-empty interrupts array.
    /// </summary>
    public RunOutcome? Outcome { get; init; }
    
    public T? Result { get; init; }
    
    /// <summary>
    /// Optional accumulated token usage across all LLM calls in this run.
    /// </summary>
    public LlmUsage? TotalUsage { get; init; }
}

/// <summary>
/// Signals an error during an agent run.
/// The RunError event indicates that the agent encountered an error it could not recover from,
/// causing the run to terminate prematurely.
/// After a RunError event, no further processing will occur in this run.
/// </summary>
public class RunError : EventBase
{
    public override string Type => "run_error";

    /// <summary>
    /// Error message describing what went wrong.
    /// </summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>
    /// Optional error code for programmatic handling.
    /// </summary>
    public string? Code { get; init; }

    /// <summary>
    /// Optional accumulated token usage across all LLM calls in this run.
    /// </summary>
    public LlmUsage? TotalUsage { get; init; }
}

/// <summary>
/// Signals the start of a step within an agent run.
/// The StepStarted event indicates that the agent is beginning a specific subtask
/// or phase of its processing. Steps provide granular visibility into the agent's progress,
/// enabling more precise tracking and feedback in the UI.
/// The stepName could be the name of a node or function that is currently executing.
/// </summary>
public class StepStarted : EventBase
{
    public override string Type => "step_started";

    /// <summary>
    /// Name of the step (e.g., "reasoning", "tool_execution", "analysis").
    /// </summary>
    public string StepName { get; init; } = string.Empty;
}

/// <summary>
/// Signals the completion of a step within an agent run.
/// The StepFinished event indicates that the agent has completed a specific subtask or phase.
/// When paired with a corresponding StepStarted event, it creates a bounded context
/// for a discrete unit of work.
/// The stepName must match the corresponding StepStarted event to properly pair
/// the beginning and end of the step.
/// </summary>
public class StepFinished : EventBase
{
    public override string Type => "step_finished";

    /// <summary>
    /// Name of the step that completed.
    /// Must match the stepName from the corresponding StepStarted event.
    /// </summary>
    public string StepName { get; init; } = string.Empty;

    /// <summary>
    /// Optional accumulated token usage at the point of step completion.
    /// </summary>
    public LlmUsage? Usage { get; init; }
}
