using System;
using System.Collections.Generic;
using System.Linq;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools;

/// <summary>
/// Represents the result of a tool execution.
/// Carries success/failure status, resulting content, optional error details,
/// and an optional <see cref="Interrupt"/> when the tool requires human input
/// before it can proceed.
/// </summary>
public record ToolResult
{
    /// <summary>
    /// Whether the tool execution completed successfully.
    /// </summary>
    public bool Success { get; private init; } = true;

    /// <summary>
    /// The text content resulting from the tool execution.
    /// Null if the tool produced no textual output.
    /// </summary>
    public string? Content { get; private init; }

    /// <summary>
    /// Error message if execution failed.
    /// Only populated when <see cref="Success"/> is false.
    /// </summary>
    public string? ErrorMessage { get; private init; }

    /// <summary>
    /// When non-null, the tool is signalling that human input is required before
    /// execution can proceed. The agent run should pause with outcome type "interrupt"
    /// and the contained <see cref="Interrupt"/> details.
    /// When this is set, <see cref="Success"/> and <see cref="ErrorMessage"/>
    /// are considered part of the interrupt context.
    /// </summary>
    public ToolInterrupt? Interrupt { get; private init; }

    /// <summary>
    /// Whether this result signals an interrupt requiring human input.
    /// </summary>
    public bool IsInterrupted => Interrupt is not null;

    /// <summary>
    /// When non-null, this result was produced by a sub-agent execution.
    /// The agent loop should create a <see cref="Messages.SubAgentTextMessage"/>
    /// instead of a regular <see cref="Messages.ToolTextMessage"/> for this result.
    /// </summary>
    public string? SubAgentId { get; private init; }

    /// <summary>
    /// When non-null (<see cref="SubAgentId"/> must also be set), identifies
    /// the sub-agent's thread that produced this result.
    /// </summary>
    public string? SubThreadId { get; private init; }

    /// <summary>
    /// Creates a successful <see cref="ToolResult"/> with the given content.
    /// </summary>
    public static ToolResult FromSuccess(string content) =>
        new() { Success = true, Content = content };

    /// <summary>
    /// Creates a successful <see cref="ToolResult"/> that originated from a sub-agent execution.
    /// The agent loop will create a <see cref="Messages.SubAgentTextMessage"/> instead of
    /// a regular <see cref="Messages.ToolTextMessage"/> for this result.
    /// </summary>
    /// <param name="content">The text content of the result.</param>
    /// <param name="subAgentId">The sub-agent identifier that produced this result.</param>
    /// <param name="subThreadId">The sub-agent's thread identifier.</param>
    public static ToolResult FromSubAgentSuccess(string content, string subAgentId, string subThreadId) =>
        new()
        {
            Success = true,
            Content = content,
            SubAgentId = subAgentId,
            SubThreadId = subThreadId
        };

    /// <summary>
    /// Creates a failed <see cref="ToolResult"/> with the given error message.
    /// </summary>
    public static ToolResult FromError(string errorMessage) =>
        new() { Success = false, ErrorMessage = errorMessage };

    /// <summary>
    /// Creates a failed <see cref="ToolResult"/> that originated from a sub-agent execution.
    /// The agent loop will create a <see cref="Messages.SubAgentTextMessage"/> instead of
    /// a regular <see cref="Messages.ToolTextMessage"/> for this result.
    /// </summary>
    /// <param name="errorMessage">The error message describing what went wrong.</param>
    /// <param name="subAgentId">The sub-agent identifier that produced this result.</param>
    /// <param name="subThreadId">The sub-agent's thread identifier.</param>
    public static ToolResult FromSubAgentError(string errorMessage, string subAgentId, string subThreadId) =>
        new()
        {
            Success = false,
            ErrorMessage = errorMessage,
            SubAgentId = subAgentId,
            SubThreadId = subThreadId
        };

    /// <summary>
    /// Creates a <see cref="ToolResult"/> that signals an interrupt requiring human input.
    /// This is the generic factory — prefer the typed factory methods
    /// (<see cref="FromToolCallInterrupt"/>, <see cref="FromInputRequiredInterrupt"/>,
    /// <see cref="FromConfirmationInterrupt"/>, <see cref="FromSelectionInterrupt"/>)
    /// for well-known interrupt types.
    /// </summary>
    /// <param name="interrupt">The interrupt details describing what input is needed.</param>
    public static ToolResult FromInterrupt(ToolInterrupt interrupt) =>
        new()
        {
            Success = true,
            Interrupt = interrupt
        };

    // ════════════════════════════════════════════════════════════════
    // Typed interrupt factories
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// Creates an interrupt signalling that a tool requires user approval before execution.
    /// The UI should display the tool parameters for user review and approval.
    /// Corresponds to <see cref="InterruptReasons.ToolCall"/>.
    /// </summary>
    /// <param name="toolName">The name of the tool requesting approval.</param>
    /// <param name="toolArgs">The JSON-serialized tool arguments to display for review.</param>
    /// <param name="responseSchema">JSON Schema describing the expected parameter structure.</param>
    /// <returns>A <see cref="ToolResult"/> with a tool_call interrupt.</returns>
    public static ToolResult FromToolCallInterrupt(
        string toolName,
        string toolArgs,
        IReadOnlyDictionary<string, object>? responseSchema // here is tool args schema
    )
    {
        var metadata = new Dictionary<string, object>
        {
            ["toolName"] = toolName,
            ["toolArgs"] = toolArgs
        };

        var interrupt = new ToolInterrupt
        {
            Id = Guid.NewGuid().ToString("N"),
            Reason = InterruptReasons.ToolCall,
            Message = $"Tool '{toolName}' requires approval before execution.",
            ResponseSchema = responseSchema,
            Metadata = metadata
        };

        return FromInterrupt(interrupt);
    }
    
    
    /// <summary>
    /// Creates an interrupt signalling that a tool requires the user to execute it locally.
    /// The UI should display the tool parameters and instructions for local execution.
    /// Corresponds to <see cref="InterruptReasons.LocalToolCall"/>.
    /// </summary>
    public static ToolResult FromLocalToolCallInterrupt(
        string toolName,
        string toolArgs
    )
    {
        var metadata = new Dictionary<string, object>
        {
            ["toolName"] = toolName,
            ["toolArgs"] = toolArgs
        };

        // this tool execute locally, so we use a different interrupt reason to indicate that the user needs to execute it
        var interrupt = new ToolInterrupt
        {
            Id = Guid.NewGuid().ToString("N"),
            Reason = InterruptReasons.LocalToolCall,
            Message = $"Tool '{toolName}' requires execute",
            Metadata = metadata
        };

        return FromInterrupt(interrupt);
    }

    /// <summary>
    /// Creates an interrupt that asks the user for free-form text input.
    /// The UI should display a text input field for the user's response.
    /// Corresponds to <see cref="InterruptReasons.InputRequired"/>.
    /// </summary>
    /// <param name="question">The question to display to the user.</param>
    /// <param name="responseSchema">Optional JSON Schema describing the expected structure of the user's response.</param>
    /// <returns>A <see cref="ToolResult"/> with an input_required interrupt.</returns>
    public static ToolResult FromInputRequiredInterrupt(
        string question,
        IReadOnlyDictionary<string, object>? responseSchema = null
    )
    {
        var interrupt = new ToolInterrupt
        {
            Id = Guid.NewGuid().ToString("N"),
            Reason = InterruptReasons.InputRequired,
            Message = question,
            ResponseSchema = responseSchema
        };

        return FromInterrupt(interrupt);
    }

    /// <summary>
    /// Creates an interrupt that asks the user to approve or deny an action.
    /// The UI should display Approve/Deny buttons for the user's decision.
    /// Corresponds to <see cref="InterruptReasons.Confirmation"/>.
    /// </summary>
    /// <param name="prompt">The action or decision requiring confirmation.</param>
    /// <param name="details">Optional additional context or rationale.</param>
    /// <returns>A <see cref="ToolResult"/> with a confirmation interrupt.</returns>
    public static ToolResult FromConfirmationInterrupt(
        string prompt,
        string? details = null
    )
    {
        var message = prompt;
        if (!string.IsNullOrEmpty(details))
            message += $"\nDetails: {details}";

        var interrupt = new ToolInterrupt
        {
            Id = Guid.NewGuid().ToString("N"),
            Reason = InterruptReasons.Confirmation,
            Message = message,
        };

        return FromInterrupt(interrupt);
    }

    /// <summary>
    /// Creates an interrupt that asks the user to select from a list of predefined options.
    /// The UI should display the options as selectable items.
    /// Corresponds to <see cref="InterruptReasons.Selection"/>.
    /// </summary>
    /// <param name="prompt">The question or prompt for the selection.</param>
    /// <param name="options">The list of selectable options.</param>
    /// <param name="allowOther">Whether to allow the user to input a custom text value.</param>
    /// <returns>A <see cref="ToolResult"/> with a selection interrupt.</returns>
    public static ToolResult FromSelectionInterrupt(
        string prompt,
        IReadOnlyList<string> options,
        bool allowOther = false)
    {
        // Format the message with the prompt and available options
        var message = $"{prompt}\n\nOptions:\n" +
                      string.Join("\n", options.Select((o, i) => $"  {i + 1}. {o}"));

        var metadata = new Dictionary<string, object>
        {
            ["options"] = options,
            ["prompt"] = prompt,
            ["allowOther"] = allowOther
        };

        var interrupt = new ToolInterrupt
        {
            Id = Guid.NewGuid().ToString("N"),
            Reason = InterruptReasons.Selection,
            Message = message,
            Metadata = metadata
        };

        return FromInterrupt(interrupt);
    }

    /// <summary>
    /// Creates an interrupt that asks the user to select multiple options from a list.
    /// The UI should display the options as checkboxes for multi-selection.
    /// Corresponds to <see cref="InterruptReasons.Selection"/> with multi-select metadata.
    /// </summary>
    /// <param name="prompt">The question or prompt for the selection.</param>
    /// <param name="options">The list of selectable options.</param>
    /// <param name="allowOther">Whether to allow the user to input a custom text value.</param>
    /// <returns>A <see cref="ToolResult"/> with a selection interrupt configured for multi-select.</returns>
    public static ToolResult FromMultiSelectionInterrupt(
        string prompt,
        IReadOnlyList<string> options,
        bool allowOther = false)
    {
        var message = $"{prompt}\n\nOptions (select multiple):\n" +
                      string.Join("\n", options.Select((o, i) => $"  [ ] {o}"));

        var metadata = new Dictionary<string, object>
        {
            ["options"] = options,
            ["prompt"] = prompt,
            ["multiSelect"] = true,
            ["allowOther"] = allowOther
        };

        var interrupt = new ToolInterrupt
        {
            Id = Guid.NewGuid().ToString("N"),
            Reason = InterruptReasons.Selection,
            Message = message,
            Metadata = metadata
        };

        return FromInterrupt(interrupt);
    }
}

public class ToolInterrupt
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
    /// It must have following key-value pairs:
    /// - "functionName": Name of the tool name triggering the interrupt (string)
    /// - "funcArgs": JSON-serialized tool arguments triggering the interrupt (string)
    /// For type of tool call interrupt (Reason = "tool_call") or local tool call interrupt (Reason = "local_tool_call"), the metadata must also include:
    /// - "toolName": Name of the tool being called (string)
    /// - "toolArgs": JSON-serialized tool arguments (string)
    /// For type of selection interrupt (Reason = "select_option"), the metadata must also include:
    /// - "options": List of selectable options (array of strings)
    /// - "multiSelect": Whether multiple selections are allowed (boolean, optional, default false)
    /// - "allowOther": Whether to allow custom text input (boolean, optional, default false)
    /// </summary>
    public IReadOnlyDictionary<string, object>? Metadata { get; init; }
}