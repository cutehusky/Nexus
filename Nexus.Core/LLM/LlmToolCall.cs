namespace Nexus.Core.LLM;

/// <summary>
/// Represents a tool/function call requested by the LLM in its response.
/// Each tool call has a unique identifier linking it to the subsequent tool result.
/// </summary>
public record LlmToolCall
{
    /// <summary>
    /// Unique identifier for this tool call, used to correlate with the tool result.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// The name of the tool/function to invoke.
    /// </summary>
    public string FunctionName { get; init; } = string.Empty;

    /// <summary>
    /// The JSON-serialized arguments for the tool invocation.
    /// </summary>
    public string FunctionArguments { get; init; } = "{}";
}
