using System;
using System.Collections.Generic;

namespace Nexus.Core.Agent.Event;

/// <summary>
/// Abstract base class for all events in the Nexus Agent Event Protocol.
/// Provides common properties and defaults for all event types.
/// </summary>
public abstract class EventBase : IEvent
{
    /// <summary>
    /// Unique identifier for this event instance.
    /// </summary>
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// The specific event type identifier (e.g., "run_started", "text_message_content").
    /// Subclasses must provide a concrete type string.
    /// </summary>
    public abstract string Type { get; }

    /// <summary>
    /// Optional timestamp indicating when the event was created.
    /// Defaults to the current UTC time.
    /// </summary>
    public DateTime? Timestamp { get; init; } = DateTime.UtcNow;

    /// <summary>
    /// Optional field containing the original event data if this event is a transformation
    /// of another event (e.g., from an external system).
    /// </summary>
    public object? RawEvent { get; init; }

    /// <summary>
    /// Optional metadata key-value store for extensible event data.
    /// </summary>
    public IReadOnlyDictionary<string, object>? Metadata { get; init; }
}
