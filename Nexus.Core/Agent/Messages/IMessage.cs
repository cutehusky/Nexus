using System;
using System.Collections.Generic;

namespace Nexus.Core.Agent.Messages;

/// <summary>
/// Abstract base class for all message types in a conversation.
/// </summary>
public interface IMessage
{
    /// <summary>
    /// Unique identifier for the message.
    /// </summary>
    string Id { get; }
        
    /// <summary>
    /// The role of the message sender.
    /// </summary>
    MessageRole Role { get; }
        
    /// <summary>
    /// Timestamp when the message was created.
    /// </summary>
    DateTime Timestamp { get; }
        
    /// <summary>
    /// Optional metadata key-value store for extensible message data.
    /// </summary>
    IReadOnlyDictionary<string, object>? Metadata { get; }
}