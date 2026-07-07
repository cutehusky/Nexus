using System.Collections.Concurrent;
using System.Threading.Tasks;

namespace Nexus.Core.Agent.Context;

/// <summary>
/// In-memory implementation of <see cref="IStateStorage"/>.
/// Stores agent state snapshots in a concurrent dictionary keyed by thread ID.
/// Suitable for development, testing, and single-instance applications
/// where state persistence across process restarts is not required.
/// </summary>
public sealed class InMemoryStateStorage : IStateStorage
{
    private readonly ConcurrentDictionary<string, AgentRunSnapshot> _snapshots = new();

    /// <inheritdoc />
    public Task<AgentRunSnapshot> GetOrCreateSnapshotAsync(string threadId)
    {
        var snapshot = _snapshots.GetOrAdd(threadId, id => new AgentRunSnapshot { ThreadId = id });
        return Task.FromResult(snapshot);
    }

    /// <inheritdoc />
    public Task<AgentRunSnapshot?> GetSnapshotAsync(string threadId)
    {
        _snapshots.TryGetValue(threadId, out var snapshot);
        return Task.FromResult<AgentRunSnapshot?>(snapshot);
    }

    /// <inheritdoc />
    public Task SaveSnapshotAsync(string threadId, AgentRunSnapshot snapshot)
    {
        _snapshots[threadId] = snapshot;
        return Task.CompletedTask;
    }
}
