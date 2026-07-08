using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Nexus.Core.Agent.Messages;

namespace Nexus.Core.Agent.Context;

/// <summary>
/// In-memory implementation of <see cref="IRunStore"/>.
///
/// Stores <see cref="RunRecord"/> instances in a concurrent dictionary keyed by run ID.
/// Suitable for development, testing, and single-instance applications.
///
/// <para>Supports run branching via <see cref="RunRecord.ParentRunId"/> and
/// message aggregation across the parent chain.</para>
/// </summary>
public sealed class InMemoryRunStore : IRunStore
{
    private readonly ConcurrentDictionary<string, RunRecord> _runs = new();

    /// <inheritdoc />
    public Task<RunRecord?> GetRunAsync(string threadId, string runId)
    {
        var key = $"{threadId}:{runId}";
        _runs.TryGetValue(key, out var run);
        return Task.FromResult<RunRecord?>(run);
    }

    /// <inheritdoc />
    public Task SaveRunAsync(RunRecord run)
    {
        var key = $"{run.ThreadId}:{run.RunId}";
        _runs[key] = run;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<IMessage>> GetAggregatedMessagesAsync(string threadId, string runId)
    {
        // Snapshot the parent chain atomically to ensure consistency
        // when concurrent writes are modifying runs.
        lock (_runs)
        {
            var messages = new List<IMessage>();
            var chain = new List<RunRecord>();

            // Walk up the parent chain to collect all runs in order
            string? currentId = runId;
            while (currentId != null)
            {
                var key = $"{threadId}:{currentId}";
                if (_runs.TryGetValue(key, out var run))
                {
                    chain.Add(run);
                    currentId = run.ParentRunId;
                }
                else
                {
                    break;
                }
            }

            // Reverse to get chronological order (parent first → child last)
            chain.Reverse();

            foreach (var run in chain)
            {
                messages.AddRange(run.Messages);
            }

            return Task.FromResult<IReadOnlyList<IMessage>>(messages.AsReadOnly());
        }
    }
}
