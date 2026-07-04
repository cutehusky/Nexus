using System.Collections.Generic;
using Nexus.Core.Agent.Messages;

namespace Nexus.Core.Agent.Context;

/// <summary>
/// Represents a snapshot of an agent's runtime state at a given point.
/// Carries conversation messages, state data, pending interrupts,
/// and a general-purpose key-value store.
/// Used by <see cref="IStateStorage"/> to persist agent context across runs.
/// </summary>
public class AgentRunSnapshot
{
    /// <summary>
    /// The conversation thread this snapshot belongs to.
    /// </summary>
    public string ThreadId { get; set; } = string.Empty;

    /// <summary>
    /// The unique identifier for this run.
    /// </summary>
    public string RunId { get; set; } = string.Empty;

    /// <summary>
    /// Optional parent run ID for branching/time travel.
    /// </summary>
    public string? ParentRunId { get; set; }

    /// <summary>
    /// The new messages in the conversation at the time of this snapshot.
    /// </summary>
    public IEnumerable<IMessage>? Messages { get; set; }

    /// <summary>
    /// Contains the interrupts that caused the previous run to pause.
    /// Empty list means no pending interrupts.
    /// Used on resume to correlate resolved interrupts with
    /// the original interrupt requests.
    /// </summary>
    public IReadOnlyList<Interrupt> PendingInterrupts { get; set; } = System.Array.Empty<Interrupt>();

    // ── Key-value store ──

    private readonly Dictionary<string, object> _store = new();

    /// <summary>
    /// Stores a value in the snapshot by key.
    /// </summary>
    public void Set<T>(string key, T value)
    {
        _store[key] = value!;
    }

    /// <summary>
    /// Retrieves a value from the snapshot by key.
    /// Returns default if the key does not exist.
    /// </summary>
    public T? Get<T>(string key)
    {
        return _store.TryGetValue(key, out var value) && value is T typed ? typed : default;
    }

    /// <summary>
    /// Checks whether a key exists in the snapshot.
    /// </summary>
    public bool Exists(string key) => _store.ContainsKey(key);

    /// <summary>
    /// Deletes a key from the snapshot.
    /// </summary>
    public bool Delete(string key) => _store.Remove(key);
    
    public IReadOnlyDictionary<string, object> GetAll() => _store;
}
