using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Nexus.Core.Agent.Messages;

namespace Nexus.Core.Agent.Context;

/// <summary>
/// Thread-safe in-memory implementation of <see cref="IConversation"/>.
/// Stores conversation messages in a dictionary keyed by thread ID.
/// Suitable for development, testing, and single-instance applications.
/// </summary>
public sealed class InMemoryConversation : IConversation
{
    private readonly Dictionary<string, List<IMessage>> _threadMessages = new();
    private readonly object _lock = new();

    /// <inheritdoc />
    public Task<IEnumerable<IMessage>> GetMessagesAsync(string threadId)
    {
        lock (_lock)
        {
            return Task.FromResult(
                _threadMessages.GetValueOrDefault(threadId, [])
                    .AsEnumerable());
        }
    }

    /// <inheritdoc />
    public Task AddMessagesAsync(string threadId, IEnumerable<IMessage> messages)
    {
        lock (_lock)
        {
            if (!_threadMessages.TryGetValue(threadId, out var list))
            {
                list = new List<IMessage>();
                _threadMessages[threadId] = list;
            }
            list.AddRange(messages);
            return Task.CompletedTask;
        }
    }
}
