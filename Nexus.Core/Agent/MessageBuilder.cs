using System;
using System.Text;

namespace Nexus.Core.Agent;

/// <summary>
/// Encapsulates a <see cref="StringBuilder"/> and an associated message ID
/// for tracking a single streaming message segment (text or reasoning).
/// This is the building block used by <see cref="AgentRuntimeData"/> to manage
/// the two concurrent stream segments (text and reasoning).
/// </summary>
public class MessageBuilder
{
    private readonly StringBuilder _builder = new();

    /// <summary>
    /// The message ID assigned to the currently streaming message, if any.
    /// Set when <see cref="StartNew"/> is called.
    /// </summary>
    public string? MessageId { get; private set; }

    /// <summary>
    /// Whether this builder has accumulated content.
    /// </summary>
    public bool HasContent => _builder.Length > 0;

    /// <summary>
    /// The accumulated content string.
    /// </summary>
    public string Content => _builder.ToString();

    /// <summary>
    /// Assigns a new unique message ID and marks the start of a new message segment.
    /// Returns the generated ID.
    /// </summary>
    public string StartNew()
    {
        MessageId = Guid.NewGuid().ToString("N");
        _builder.Clear();
        return MessageId;
    }

    /// <summary>
    /// Appends a content delta to the buffer.
    /// </summary>
    public void Append(string delta)
    {
        if (MessageId == null)
        {
            throw new InvalidOperationException("Cannot append content before starting a new message. Call StartNew() first.");
        }
        _builder.Append(delta);
    }

    public bool Ready => MessageId != null;

    /// <summary>
    /// Fully resets the builder — clears both the content buffer and the message ID.
    /// </summary>
    public void Reset()
    {
        _builder.Clear();
        MessageId = null;
    }
}
