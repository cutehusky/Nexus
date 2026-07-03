using System.Collections.Generic;
using System.Threading.Tasks;
using Nexus.Core.Agent.Messages;

namespace Nexus.Core.Agent.Context;

public interface IConversation
{
    Task<IEnumerable<IMessage>> GetMessagesAsync(string threadId);
    Task AddMessagesAsync(string threadId, IEnumerable<IMessage> messages);
}