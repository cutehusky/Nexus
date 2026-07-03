using System.Threading.Tasks;

namespace Nexus.Core.Agent.Context;

public interface IStateStorage
{
    Task<IStateSnapshot> GetOrCreateSnapshotAsync(string threadId);
    Task<IStateSnapshot?> GetSnapshotAsync(string threadId);
    Task SaveSnapshotAsync(IStateSnapshot snapshot);
}

public interface IStateSnapshot
{
    string ThreadId { get; }
    void Set<T>(string threadId, string key, T value);
    T? Get<T>(string threadId, string key);
    bool Exists(string threadId, string key);
    bool Delete(string threadId, string key);
}