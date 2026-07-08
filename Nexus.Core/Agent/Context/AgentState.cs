using System.Collections.Generic;

namespace Nexus.Core.Agent.Context;

/// <summary>
/// Represents a snapshot of an agent's runtime state at a given point.
/// Carries state data and a general-purpose key-value store.
/// </summary>
public class AgentState
{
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
    
    public AgentState Clone()
    {
        var clone = new AgentState();
        foreach (var kvp in _store)
        {
            clone._store[kvp.Key] = kvp.Value;
        }
        return clone;
    }
}
