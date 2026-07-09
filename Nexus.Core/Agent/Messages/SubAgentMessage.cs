namespace Nexus.Core.Agent.Messages;

public class SubAgentMessage : ToolMessage
{
    public string SubAgentId { get; init; } = string.Empty;
    public string SubThreadId { get; init; } = string.Empty;
}