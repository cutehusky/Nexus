namespace Nexus.Core.Agent.Event;

/// <summary>
/// Signals the start of a text message.
/// The TextMessageStart event initializes a new text message in the conversation.
/// It establishes a unique messageId that will be referenced by subsequent content
/// chunks and the end event. This event allows frontends to prepare the UI for an
/// incoming message, such as creating a new message bubble with a loading indicator.
/// </summary>
public class TextMessageStart : EventBase
{
    public override string Type => "text_message_start";

    /// <summary>
    /// Unique identifier for the message.
    /// </summary>
    public string MessageId { get; init; } = string.Empty;

    /// <summary>
    /// Role of the message sender ("developer", "system", "assistant", "user", "tool").
    /// </summary>
    public string Role { get; init; } = "assistant";
}

/// <summary>
/// Represents a chunk of content in a streaming text message.
/// The TextMessageContent event delivers incremental parts of the message text
/// as they become available. Each event contains a small chunk of text in the
/// delta property that should be appended to previously received chunks.
/// </summary>
public class TextMessageContent : EventBase
{
    public override string Type => "text_message_content";

    /// <summary>
    /// Matches the ID from TextMessageStart.
    /// </summary>
    public string MessageId { get; init; } = string.Empty;

    /// <summary>
    /// Text content chunk (non-empty).
    /// </summary>
    public string Delta { get; init; } = string.Empty;
}

/// <summary>
/// Signals the end of a text message.
/// The TextMessageEnd event marks the completion of a streaming text message.
/// After receiving this event, the frontend knows that the message is complete
/// and no further content will be added.
/// </summary>
public class TextMessageEnd : EventBase
{
    public override string Type => "text_message_end";

    /// <summary>
    /// Matches the ID from TextMessageStart.
    /// </summary>
    public string MessageId { get; init; } = string.Empty;
}

/// <summary>
/// Convenience event that expands to Start → Content → End automatically.
/// The TextMessageChunk event lets you omit explicit TextMessageStart and
/// TextMessageEnd events. The client stream transformer expands chunks into
/// the standard triad:
/// - First chunk for a message must include messageId and will emit
///   TextMessageStart (role defaults to "assistant" when not provided).
/// - Each chunk with a delta emits a TextMessageContent for the current messageId.
/// - TextMessageEnd is emitted automatically when the stream switches to a new
///   message ID or when the stream completes.
/// </summary>
public class TextMessageChunk : EventBase
{
    public override string Type => "text_message_chunk";

    /// <summary>
    /// Optional unique identifier for the message;
    /// required on the first chunk of a message.
    /// </summary>
    public string? MessageId { get; init; }

    /// <summary>
    /// Optional role of the sender ("developer", "system", "assistant", "user").
    /// Defaults to "assistant" when not provided on the first chunk.
    /// </summary>
    public string? Role { get; init; }

    /// <summary>
    /// Optional text content of the message chunk.
    /// </summary>
    public string? Delta { get; init; }
}
