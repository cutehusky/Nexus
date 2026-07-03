using System;
using System.Collections.Generic;

namespace Nexus.Core.Agent.Event;

/// <summary>
/// Defines the base contract for all events in the Nexus Agent Event Protocol.
/// Modeled after the AGUI (Agent User Interaction Protocol) event system.
/// Events are the fundamental units of communication between agents and frontends,
/// enabling real-time, structured interaction.
/// </summary>
public interface IEvent
{
    /// <summary>
    /// Unique identifier for this event instance.
    /// </summary>
    string Id { get; }

    /// <summary>
    /// The specific event type identifier (e.g., "run_started", "text_message_content").
    /// </summary>
    string Type { get; }

    /// <summary>
    /// Optional timestamp indicating when the event was created.
    /// </summary>
    DateTime? Timestamp { get; }

    /// <summary>
    /// Optional field containing the original event data if this event is a transformation
    /// of another event (e.g., from an external system).
    /// </summary>
    object? RawEvent { get; }

    /// <summary>
    /// Optional metadata key-value store for extensible event data.
    /// </summary>
    IReadOnlyDictionary<string, object>? Metadata { get; }
}
