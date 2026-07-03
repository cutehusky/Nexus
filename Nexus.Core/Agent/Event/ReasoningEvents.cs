namespace Nexus.Core.Agent.Event;

/// <summary>
/// Marks the start of reasoning.
/// The ReasoningStart event signals that the agent is beginning a reasoning process.
/// It establishes a reasoning context identified by a unique messageId.
/// </summary>
public class ReasoningStart : EventBase
{
    public override string Type => "reasoning_start";

    /// <summary>
    /// Unique identifier of this reasoning.
    /// </summary>
    public string MessageId { get; init; } = string.Empty;
}

/// <summary>
/// Signals the start of a reasoning message.
/// The ReasoningMessageStart event begins a streaming reasoning message.
/// This message will contain the visible portion of the agent's reasoning
/// that should be displayed to users (e.g., a summary or partial chain-of-thought).
/// </summary>
public class ReasoningMessageStart : EventBase
{
    public override string Type => "reasoning_message_start";

    /// <summary>
    /// Unique identifier of the message.
    /// </summary>
    public string MessageId { get; init; } = string.Empty;

    /// <summary>
    /// Role of the reasoning message. Typically "reasoning".
    /// </summary>
    public string Role { get; init; } = "reasoning";
}

/// <summary>
/// Signals the end of a reasoning message.
/// The ReasoningMessageEnd event indicates that all content for the specified
/// reasoning message has been sent. Clients should finalize any UI representing
/// this reasoning message.
/// </summary>
public class ReasoningMessageEnd : EventBase
{
    public override string Type => "reasoning_message_end";

    /// <summary>
    /// Matches ID from ReasoningMessageStart.
    /// </summary>
    public string MessageId { get; init; } = string.Empty;
}

/// <summary>
/// A convenience event to auto start/close reasoning messages.
/// The ReasoningMessageChunk event simplifies implementation by automatically
/// managing message lifecycle. The first chunk with a messageId implicitly
/// starts the message. An empty delta or the next non-reasoning event
/// implicitly closes the message.
/// </summary>
public class ReasoningMessageChunk : EventBase
{
    public override string Type => "reasoning_message_chunk";

    /// <summary>
    /// Message ID (first event must be non-empty).
    /// </summary>
    public string? MessageId { get; init; }

    /// <summary>
    /// Reasoning content chunk (empty string closes the message).
    /// </summary>
    public string? Delta { get; init; }
}

/// <summary>
/// Marks the end of reasoning.
/// The ReasoningEnd event signals that the agent has completed its reasoning
/// process for the given context. No further reasoning events with the same
/// messageId should be expected after this event.
/// </summary>
public class ReasoningEnd : EventBase
{
    public override string Type => "reasoning_end";

    /// <summary>
    /// Unique identifier of this reasoning.
    /// </summary>
    public string MessageId { get; init; } = string.Empty;
}

/// <summary>
/// Attaches encrypted chain-of-thought reasoning to a message or tool call.
/// The ReasoningEncryptedValue event carries encrypted reasoning content that
/// represents the LLM's internal chain-of-thought related to a specific entity.
/// This allows the agent to preserve reasoning state across conversation turns
/// without exposing the raw content to the client.
/// The client stores and forwards these encrypted values opaquely — only the
/// agent (or authorized backend) can decrypt them.
/// </summary>
public class ReasoningEncryptedValue : EventBase
{
    public override string Type => "reasoning_encrypted_value";

    /// <summary>
    /// Entity type: "message" or "tool-call".
    /// </summary>
    public string Subtype { get; init; } = string.Empty;

    /// <summary>
    /// ID of the message or tool call this reasoning belongs to.
    /// </summary>
    public string EntityId { get; init; } = string.Empty;

    /// <summary>
    /// Encrypted chain-of-thought content blob.
    /// </summary>
    public string EncryptedValue { get; init; } = string.Empty;
}
