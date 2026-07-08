using System.Collections.Generic;
using System.Linq;

namespace Nexus.Core.Agent.Context;

/// <summary>
/// Represents a snapshot of an agent's runtime state at a given point.
/// Carries conversation messages, state data, pending interrupts,
/// and a general-purpose key-value store.
/// </summary>
public class AgentRunSnapshot
{
    /// <summary>
    /// Contains the interrupts that caused the previous run to pause.
    /// Empty list means no pending interrupts.
    /// Used on resume to correlate resolved interrupts with
    /// the original interrupt requests.
    /// </summary>
    public IReadOnlyList<Interrupt> PendingInterrupts { get; set; } = System.Array.Empty<Interrupt>();

    /// <summary>
    /// Tool calls that were pending when an interrupt occurred during tool execution.
    /// On resume, these are executed before the next LLM call to avoid the LLM
    /// seeing incomplete tool results in the message history.
    ///
    /// <para>Stored as a list of (Id, Name, Arguments, MessageId) tuples,
    /// matching the shape of <see cref="ReAct.ReActAgentRuntimeData.ToolCallsInThisIteration"/>.
    /// <c>IsInterruptResolved</c> is inferred from <c>MessageId</c>: if <c>MessageId</c>
    /// is empty (<c>null</c> or <c>string.Empty</c>), the tool call was registered from
    /// an interrupt resolution; otherwise it was registered from the LLM stream.</para>
    ///
    /// <para>Cleared after execution on resume. Null when no pending tool calls exist.</para>
    /// </summary>
    public IReadOnlyList<(string Id, string Name, string Arguments, string MessageId)>? PendingToolCalls { get; set; }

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

    /// <summary>
    /// The final output result produced by the agent run.
    /// Populated when the run completes with a result (success or interrupt).
    /// Stored as <see cref="object"/>? to avoid making the snapshot generic;
    /// consumers can cast to the expected type.
    /// </summary>
    public object? OutputResult { get; set; }
    
    public AgentRunSnapshot Clone()
    {
        var clone = new AgentRunSnapshot
        {
            PendingInterrupts = new List<Interrupt>(PendingInterrupts),
            PendingToolCalls = PendingToolCalls?.ToList(),
            OutputResult = OutputResult
        };
        foreach (var kvp in _store)
        {
            clone._store[kvp.Key] = kvp.Value;
        }
        return clone;
    }
}
