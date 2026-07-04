using System.Text.Json;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Context;

namespace DemoConsoleApp;

/// <summary>
/// File-based implementation of <see cref="IStateStorage"/>.
/// Stores agent state snapshots per thread as JSON files in a configurable directory.
/// Each thread gets its own file: <c>{dataDir}/{threadId}.json</c>.
/// State survives process restarts — useful for resuming interrupted runs across sessions.
/// </summary>
public sealed class FileStateStorage : IStateStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _dataDir;
    private readonly object _lock = new();

    /// <summary>
    /// Initializes a new instance of <see cref="FileStateStorage"/>.
    /// </summary>
    /// <param name="dataDir">Directory where state files are stored. Created if it doesn't exist.</param>
    public FileStateStorage(string dataDir = "data/states")
    {
        _dataDir = dataDir;
        Directory.CreateDirectory(_dataDir);
    }

    private string GetFilePath(string threadId) =>
        Path.Combine(_dataDir, $"{SanitizeThreadId(threadId)}.json");

    private static string SanitizeThreadId(string threadId)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Concat(threadId.Select(ch => invalid.Contains(ch) ? '_' : ch));
    }

    /// <inheritdoc />
    public Task<AgentRunSnapshot> GetOrCreateSnapshotAsync(string threadId)
    {
        lock (_lock)
        {
            var path = GetFilePath(threadId);
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var snapshot = JsonSerializer.Deserialize<AgentRunSnapshot>(json, JsonOptions);
                if (snapshot != null)
                    return Task.FromResult(snapshot);
            }

            var newSnapshot = new AgentRunSnapshot { ThreadId = threadId };
            return Task.FromResult(newSnapshot);
        }
    }

    /// <inheritdoc />
    public Task<AgentRunSnapshot?> GetSnapshotAsync(string threadId)
    {
        lock (_lock)
        {
            var path = GetFilePath(threadId);
            if (!File.Exists(path))
                return Task.FromResult<AgentRunSnapshot?>(null);

            var json = File.ReadAllText(path);
            var snapshot = JsonSerializer.Deserialize<AgentRunSnapshot>(json, JsonOptions);
            return Task.FromResult(snapshot);
        }
    }

    /// <inheritdoc />
    public Task SaveSnapshotAsync(string threadId, AgentRunSnapshot snapshot)
    {
        lock (_lock)
        {
            var path = GetFilePath(threadId);
            var dir = Path.GetDirectoryName(path);
            if (dir != null) Directory.CreateDirectory(dir);

            var json = JsonSerializer.Serialize(snapshot, JsonOptions);
            File.WriteAllText(path, json);
            return Task.CompletedTask;
        }
    }
}
