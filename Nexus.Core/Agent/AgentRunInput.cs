using System.Collections.Generic;
using Nexus.Core.Agent.Messages;

namespace Nexus.Core.Agent;

public class AgentRunInput
{
    public string RunId { get; set; }
    public string ParentRunId { get; set; }
    public IReadOnlyList<UserMessage> InputMessages { get; set; }
}