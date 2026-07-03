using System.Collections.Generic;

namespace Nexus.Core.Agent.Event;

/// <summary>
/// Activity Events expose structured, in-progress activity updates that occur
/// between chat messages. They follow the same snapshot/delta pattern as the
/// state system so that UIs can render a complete activity view immediately
/// and then incrementally update it as new information arrives.
/// </summary>

/// <summary>
/// Delivers a complete snapshot of an activity message.
/// Frontends should either create a new ActivityMessage or replace the existing
/// one with the payload supplied by the snapshot.
/// </summary>
public class ActivitySnapshot : EventBase
{
    public override string Type => "activity_snapshot";

    /// <summary>
    /// Identifier for the ActivityMessage this event updates.
    /// </summary>
    public string MessageId { get; init; } = string.Empty;

    /// <summary>
    /// Activity discriminator (e.g., "PLAN", "SEARCH").
    /// </summary>
    public string ActivityType { get; init; } = string.Empty;

    /// <summary>
    /// Structured JSON payload representing the full activity state.
    /// </summary>
    public IReadOnlyDictionary<string, object> Content { get; init; } = new Dictionary<string, object>();

    /// <summary>
    /// Optional. Defaults to true. When false, ignore the snapshot
    /// if the message already exists.
    /// </summary>
    public bool Replace { get; init; } = true;
}

/// <summary>
/// Applies incremental updates to an existing activity using JSON Patch operations.
/// Activity deltas should be applied in order to the previously synchronized
/// activity content. If an application detects divergence, it can request or emit
/// a fresh ActivitySnapshot to resynchronize.
/// </summary>
public class ActivityDelta : EventBase
{
    public override string Type => "activity_delta";

    /// <summary>
    /// Identifier for the target activity message.
    /// </summary>
    public string MessageId { get; init; } = string.Empty;

    /// <summary>
    /// Activity discriminator (mirrors the value from the most recent snapshot).
    /// </summary>
    public string ActivityType { get; init; } = string.Empty;

    /// <summary>
    /// Array of RFC 6902 JSON Patch operations to apply to the activity data.
    /// Each operation is represented as a dictionary with keys:
    /// "op" (string), "path" (string), "value" (optional), "from" (optional for move/copy).
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<string, object>> Patch { get; init; } = new List<IReadOnlyDictionary<string, object>>();
}
