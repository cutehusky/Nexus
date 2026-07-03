using System;
using System.Collections.Generic;
using Nexus.Core.LLM;

namespace Nexus.Core.Agent.Event;

/// <summary>
/// Provides a complete snapshot of an agent's state.
/// The StateSnapshot event delivers a comprehensive representation of the agent's
/// current state. This event is typically sent at the beginning of an interaction
/// or when synchronization is needed. It contains all state variables relevant to
/// the frontend, allowing it to completely rebuild its internal representation.
/// Frontends should replace their existing state model with the contents of this
/// snapshot rather than trying to merge it with previous state.
/// </summary>
public class StateSnapshot : EventBase
{
    public override string Type => "state_snapshot";

    /// <summary>
    /// Complete state snapshot data.
    /// </summary>
    public StateSnapshotPayload? Snapshot { get; init; }
}

public sealed class StateSnapshotPayload
{
    public string ThreadId { get; init; } = null!;

    public string? ActiveRunId { get; init; }

    public int Iteration { get; init; }

    public LlmUsage? TotalUsage { get; init; }

    public IReadOnlyList<Interrupt> PendingInterrupts { get; init; }
        = Array.Empty<Interrupt>();

    public IReadOnlyDictionary<string, object> Variables { get; init; }
        = new Dictionary<string, object>();

    public IReadOnlyDictionary<string, object> Metadata { get; init; }
        = new Dictionary<string, object>();
}

/// <summary>
/// Provides a partial update to an agent's state using JSON Patch.
/// The StateDelta event contains incremental updates to the agent's state
/// in the form of JSON Patch operations (as defined in RFC 6902).
/// Each delta represents specific changes to apply to the current state model.
/// This approach is bandwidth-efficient, sending only what has changed
/// rather than the entire state.
/// </summary>
public class StateDelta : EventBase
{
    public override string Type => "state_delta";

    /// <summary>
    /// Array of JSON Patch operations (RFC 6902).
    /// Each operation is represented as a dictionary with keys:
    /// "op" (string), "path" (string), "value" (optional), "from" (optional for move/copy).
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<string, object>> Delta { get; init; } = new List<IReadOnlyDictionary<string, object>>();
}

/// <summary>
/// Provides a snapshot of all messages in a conversation.
/// The MessagesSnapshot event delivers a complete history of messages in the
/// current conversation. Unlike the general state snapshot, this focuses
/// specifically on the conversation transcript. This event is useful for
/// initializing the chat history, synchronizing after connection interruptions,
/// or providing a comprehensive view when a user joins an ongoing conversation.
/// </summary>
public class MessagesSnapshot : EventBase
{
    public override string Type => "messages_snapshot";

    /// <summary>
    /// Array of message objects representing the full conversation history.
    /// </summary>
    public IReadOnlyList<object> Messages { get; init; } = new List<object>();
}
