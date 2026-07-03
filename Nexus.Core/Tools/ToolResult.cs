namespace Nexus.Core.Tools;

/// <summary>
/// Represents the result of a tool execution.
/// Carries success/failure status, resulting content, and optional error details.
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
    /// Creates a successful <see cref="ToolResult"/> with the given content.
    /// </summary>
    public static ToolResult FromSuccess(string content) =>
        new() { Success = true, Content = content };

    /// <summary>
    /// Creates a failed <see cref="ToolResult"/> with the given error message.
    /// </summary>
    public static ToolResult FromError(string errorMessage) =>
        new() { Success = false, ErrorMessage = errorMessage };
}
