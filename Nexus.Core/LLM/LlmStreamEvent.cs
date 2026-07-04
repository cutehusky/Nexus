namespace Nexus.Core.LLM;

/// <summary>
/// Base record for all streaming events from an LLM provider.
/// Used in <see cref="ILlmProvider.StreamAsync"/> to provide granular streaming data
/// with distinct event types that eliminate null checks in consumers.
/// </summary>
public abstract record LlmStreamEvent
{
    /// <summary>
    /// The index of this event within the stream, useful for ordering.
    /// </summary>
    public int Index { get; init; }

    /// <summary>
    /// A unique trace identifier for correlating all log entries
    /// associated with the parent request across the system.
    /// Copied from the originating <see cref="LlmRequest.TraceId"/>.
    /// </summary>
    public string? TraceId { get; init; }
}

/// <summary>
/// A delta of text content generated since the last event.
/// </summary>
/// <param name="ContentDelta">The text content chunk.</param>
/// <param name="Index">The index of this event within the stream.</param>
public sealed record TextDeltaEvent : LlmStreamEvent
{
    /// <summary>
    /// The text content chunk.
    /// </summary>
    public string ContentDelta { get; init; } = string.Empty;
}

/// <summary>
/// A delta of reasoning/thinking content generated since the last event.
/// Used by reasoning models (DeepSeek-R1, Qwen-2.5-Max, etc.) that emit a
/// "reasoning_content" field in the delta before the final answer content.
/// </summary>
public sealed record ReasoningDeltaEvent : LlmStreamEvent
{
    /// <summary>
    /// The reasoning/thinking content chunk.
    /// </summary>
    public string ReasoningDelta { get; init; } = string.Empty;
}

/// <summary>
/// Signals that the LLM has started emitting a tool call.
/// Each tool call begins with this event, followed by zero or more
/// <see cref="ToolCallArgumentsEvent"/>, and ends with a <see cref="ToolCallFinishedEvent"/>.
/// </summary>
public sealed record ToolCallStartedEvent : LlmStreamEvent
{
    /// <summary>
    /// Unique identifier for this tool call, used to correlate with subsequent events.
    /// </summary>
    public string ToolCallId { get; init; } = string.Empty;

    /// <summary>
    /// The name of the tool being called.
    /// </summary>
    public string FunctionName { get; init; } = string.Empty;
}

/// <summary>
/// An incremental delta of the tool's JSON arguments.
/// Multiple <see cref="ToolCallArgumentsEvent"/> events for the same
/// <see cref="ToolCallId"/> should be concatenated to form the complete arguments.
/// </summary>
public sealed record ToolCallArgumentsEvent : LlmStreamEvent
{
    /// <summary>
    /// Matches the <see cref="ToolCallId"/> from the corresponding <see cref="ToolCallStartedEvent"/>.
    /// </summary>
    public string ToolCallId { get; init; } = string.Empty;

    /// <summary>
    /// A partial chunk of the tool's JSON arguments.
    /// </summary>
    public string ArgumentsDelta { get; init; } = string.Empty;
}

/// <summary>
/// Signals that a tool call has been fully received.
/// Contains the complete tool call information including the full arguments.
/// </summary>
public sealed record ToolCallFinishedEvent : LlmStreamEvent
{
    /// <summary>
    /// Matches the <see cref="ToolCallId"/> from the corresponding <see cref="ToolCallStartedEvent"/>.
    /// </summary>
    public string ToolCallId { get; init; } = string.Empty;

    /// <summary>
    /// The name of the tool being called.
    /// </summary>
    public string FunctionName { get; init; } = string.Empty;

    /// <summary>
    /// The complete JSON-serialized arguments for the tool invocation.
    /// </summary>
    public string Arguments { get; init; } = "{}";
}

/// <summary>
/// Signals the end of the stream. Always the last event in a stream sequence.
/// Contains the finish reason, optional token usage, and system fingerprint.
/// </summary>
public sealed record StreamCompletedEvent : LlmStreamEvent
{
    /// <summary>
    /// The reason the generation finished (e.g., "stop", "length", "tool_calls", "content_filter").
    /// </summary>
    public string? FinishReason { get; init; }

    /// <summary>
    /// Token usage statistics for the request/response, if available.
    /// </summary>
    public LlmUsage? Usage { get; init; }

    /// <summary>
    /// The system fingerprint that identifies the backend configuration
    /// used to generate the response (useful for tracking changes over time).
    /// </summary>
    public string? SystemFingerprint { get; init; }
}
