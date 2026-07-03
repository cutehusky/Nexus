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
    public bool Success { get; init; } = true;

    /// <summary>
    /// The text content resulting from the tool execution.
    /// Null if the tool produced no textual output.
    /// </summary>
    public string? Content { get; init; }

    /// <summary>
    /// Error message if execution failed.
    /// Only populated when <see cref="Success"/> is false.
    /// </summary>
    public string? ErrorMessage { get; init; }

    /// <summary>
    /// When non-null, the tool is signalling that human input is required before
    /// execution can proceed. The agent run should pause with outcome type "interrupt"
    /// and the contained <see cref="Interrupt"/> details.
    /// When this is set, <see cref="Success"/> and <see cref="ErrorMessage"/>
    /// are considered part of the interrupt context.
    /// </summary>
    public Interrupt? Interrupt { get; init; }

    /// <summary>
    /// Whether this result signals an interrupt requiring human input.
    /// </summary>
    public bool IsInterrupted => Interrupt is not null;

    /// <summary>
    /// Creates a successful <see cref="ToolResult"/> with the given content.
    /// </summary>
    public static ToolResult FromSuccess(string content) =>
        new() { Success = true, Content = content };

    /// <summary>
    /// Creates a failed <see cref="ToolResult"/> with the given error message.
    /// </summary>
    public static ToolResult FromError(string errorMessage) =>
        new() { Success = false, ErrorMessage = errorMessage };

    /// <summary>
    /// Creates a <see cref="ToolResult"/> that signals an interrupt requiring human input.
    /// </summary>
    /// <param name="interrupt">The interrupt details describing what input is needed.</param>
    /// <param name="content">Optional context content for the interrupt.</param>
    public static ToolResult FromInterrupt(Interrupt interrupt, string? content = null) =>
        new()
        {
            Success = false,
            Interrupt = interrupt,
            Content = content
        };
}
