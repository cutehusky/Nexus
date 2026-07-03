namespace Nexus.Core.Agent.Messages;

public class SubAgentTextMessage : SubAgentMessage
{
    public string Content { get; init; } = string.Empty;
}