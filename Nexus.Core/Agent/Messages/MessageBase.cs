using System;
using System.Collections.Generic;

namespace Nexus.Core.Agent.Messages;

/// <summary>
/// Abstract base class for all message types in a conversation.
/// </summary>
public abstract class MessageBase: IMessage
{
    /// <summary>
    /// Unique identifier for the message.
    /// </summary>
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
        
    /// <summary>
    /// The role of the message sender.
    /// </summary>
    public abstract MessageRole Role { get; }
        
    /// <summary>
    /// Timestamp when the message was created.
    /// </summary>
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
        
    /// <summary>
    /// Optional metadata key-value store for extensible message data.
    /// </summary>
    public IReadOnlyDictionary<string, object>? Metadata { get; init; }
}