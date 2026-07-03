using Nexus.Core.Agent.Context;
using Nexus.Core.Agent.Messages;

namespace DemoConsoleApp;

/// <summary>
/// In-memory conversation store for demo purposes.
/// </summary>
internal sealed class InMemoryConversation : IConversation
{
    private readonly Dictionary<string, List<IMessage>> _threadMessages = new();

    public Task<IEnumerable<IMessage>> GetMessagesAsync(string threadId)
        => Task.FromResult(_threadMessages.GetValueOrDefault(threadId, []).AsEnumerable());

    public Task AddMessagesAsync(string threadId, IEnumerable<IMessage> messages)
    {
        if (!_threadMessages.ContainsKey(threadId))
        {
            _threadMessages[threadId] = new List<IMessage>();
        }
        _threadMessages[threadId].AddRange(messages);
        return Task.CompletedTask;
    }
}
