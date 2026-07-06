using System.Collections.Generic;

namespace Nexus.Core.Agent;

/// <summary>
/// Core reason taxonomy values for interrupts, as defined by the AG-UI spec.
/// </summary>
public static class InterruptReasons
{
    /// <summary>Interrupt bound to a specific tool call awaiting decision.</summary>
    public const string ToolCall = "tool_call";

    /// <summary>Agent needs structured input to continue.</summary>
    public const string InputRequired = "input_required";

    /// <summary>Free-standing yes/no decision not bound to a tool.</summary>
    public const string Confirmation = "confirmation";
    
    /// <summary>
    /// Interrupt requesting the user to select from a set of options.
    /// </summary>
    public const string Selection = "selection";
    
    /// <summary>
    /// Interrupt requesting client to call a local tool.
    /// </summary>
    public const string LocalToolCall = "local_tool_call";
}

/// <summary>
/// Represents an interruption that pauses an agent run for human input.
/// When a run encounters an interrupt, it emits <see cref="Event.RunFinished{T}"/>
/// with outcome type "interrupt", containing a non-empty array of Interrupt items.
/// The client resumes by starting a new run whose <see cref="AgentRunInput"/>
/// includes a <see cref="AgentRunInput.ResolvedInterrupts"/> array addressing
/// every open interrupt.
/// </summary>
public class Interrupt
{
    /// <summary>
    /// Unique identifier for this interrupt.
    /// Used by the client to correlate resolved interrupts on resume.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Categorical routing hint for the interrupt.
    /// Use one of the core taxonomy values from <see cref="InterruptReasons"/>
    /// (<c>tool_call</c>, <c>input_required</c>, <c>confirmation</c>) or a
    /// namespaced custom reason (e.g., <c>langgraph:database_modification</c>).
    /// The human-readable prompt should be placed in <see cref="Message"/>.
    /// </summary>
    public string Reason { get; init; } = string.Empty;

    /// <summary>
    /// Optional additional message or prompt to display to the user,
    /// providing richer context than the <see cref="Reason"/> alone.
    /// </summary>
    public string? Message { get; init; }

    /// <summary>
    /// When set, identifies the tool call that triggered this interrupt.
    /// Used on resume to correlate the resolved interrupt with the
    /// originating tool call in the conversation history.
    /// </summary>
    public string? ToolCallId { get; init; }

    /// <summary>
    /// Identifies the <c>AssistantMessage</c> that contained the tool call
    /// which triggered this interrupt. Always set when the interrupt is
    /// created via <see cref="AgentRuntimeData.RegisterToolCall"/>.
    /// Used on resume to deterministically locate the correct assistant
    /// turn without searching backwards through the conversation history.
    /// Non-nullable; <see cref="string.Empty"/> indicates a corrupted state.
    /// </summary>
    public string AssistantMessageId { get; init; } = string.Empty;

    /// <summary>
    /// Optional JSON Schema describing the expected structure of the
    /// user's response. When set, the client can use this to validate
    /// or render a form for the user's input.
    /// </summary>
    public IReadOnlyDictionary<string, object>? ResponseSchema { get; init; }

    /// <summary>
    /// Optional ISO 8601 timestamp indicating when this interrupt expires.
    /// After this time, the interrupt is no longer valid and the agent
    /// may handle it differently (e.g., by cancelling the associated tool call).
    /// </summary>
    public string? ExpiresAt { get; init; }

    /// <summary>
    /// Optional key-value metadata providing additional context for the
    /// interrupt. Can carry application-specific data such as the current
    /// iteration, tool arguments preview, or UI hints.
    /// </summary>
    public IReadOnlyDictionary<string, object>? Metadata { get; init; }
}
