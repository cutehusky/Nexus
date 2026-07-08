using System.Collections.Generic;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.LLM;

namespace Nexus.Core.ReAct;
public partial class ReActAgent<T>
{
    /// <summary>
    /// Dispatches an <see cref="LlmStreamEvent"/> to the appropriate handler based on its type.
    /// Delegates to the shared <see cref="LlmEventDispatcher"/> so that
    /// <see cref="PlanExecutor.PlanExecutorAgent{T}"/> can reuse the same logic.
    /// </summary>
    private static IEnumerable<IEvent> HandleLlmStreamEvent(LlmStreamEvent streamEvent, AgentRuntimeData runtime)
    {
        return LlmEventDispatcher.Dispatch(streamEvent, (ReActAgentRuntimeData)runtime);
    }
}
