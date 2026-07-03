using System.Collections.Generic;
using Nexus.Core.Agent.Messages;

namespace Nexus.Core.Agent.Context;

public class AgentRunStepSnapshot
{
    public string RunId { get; set; }
    
    public IStateSnapshot StateSnapshot { get; set; }
    public IEnumerable<IMessage> Messages { get; set; }
}

public class AgentRunSnapshot
{
    public string RunId { get; set; }
    public string ParentRunId { get; set; }
    
    public IEnumerable<AgentRunStepSnapshot> Steps { get; set; }
}