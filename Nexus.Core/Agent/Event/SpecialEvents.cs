namespace Nexus.Core.Agent.Event;

/// <summary>
/// Used to pass through events from external systems.
/// The Raw event acts as a container for events originating from external systems
/// or sources that don't natively follow the Nexus Agent Event Protocol.
/// This event type enables interoperability with other event-based systems by
/// wrapping their events in a standardized format.
/// </summary>
public class Raw : EventBase
{
    public override string Type => "raw";

    /// <summary>
    /// Original event data preserved in its original form.
    /// </summary>
    public object Event { get; init; } = null!;

    /// <summary>
    /// Optional source identifier indicating which external system the event came from.
    /// </summary>
    public string? Source { get; init; }
}

/// <summary>
/// Used for application-specific custom events.
/// The Custom event provides an extension mechanism for implementing features
/// not covered by the standard event types. Unlike Raw events which act as
/// passthrough containers, Custom events are explicitly part of the protocol
/// but with application-defined semantics.
/// </summary>
public class Custom : EventBase
{
    public override string Type => "custom";

    /// <summary>
    /// Name of the custom event type (application-defined).
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Value associated with the event (application-defined).
    /// </summary>
    public object? Value { get; init; }
}

/// <summary>
/// A side-band annotation event that can occur anywhere in the stream.
/// Meta events provide annotations and signals independent of agent runs,
/// such as user feedback or external system events.
/// Note: This is currently a DRAFT event and may change before finalization.
/// </summary>
public class MetaEvent : EventBase
{
    public override string Type => "meta_event";

    /// <summary>
    /// Application-defined type (e.g., "thumbs_up", "tag").
    /// </summary>
    public string MetaType { get; init; } = string.Empty;

    /// <summary>
    /// Application-defined payload.
    /// </summary>
    public object? Payload { get; init; }
}
