using System.Threading.Tasks;

namespace Nexus.Core.Agent.Context;

/// <summary>
/// Provides storage for agent state snapshots, including interrupt state.
/// Used to persist and retrieve agent runtime context across runs.
/// </summary>
public interface IStateStorage
{
    /// <summary>
    /// Gets an existing snapshot or creates a new one for the given thread.
    /// </summary>
    Task<AgentRunSnapshot> GetOrCreateSnapshotAsync(string threadId);

    /// <summary>
    /// Gets the snapshot for the given thread, or null if none exists.
    /// </summary>
    Task<AgentRunSnapshot?> GetSnapshotAsync(string threadId);

    /// <summary>
    /// Persists the snapshot for the given thread.
    /// </summary>
    Task SaveSnapshotAsync(string threadId, AgentRunSnapshot snapshot);
}
