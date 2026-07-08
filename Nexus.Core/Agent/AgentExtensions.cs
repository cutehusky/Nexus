using System.Collections.Generic;
using System.Threading;
using Nexus.Core.Agent.Event;

namespace Nexus.Core.Agent;

/// <summary>
/// Extension methods for <see cref="IAgent{T}"/> providing optional overloads.
/// </summary>
public static class AgentExtensions
{
    /// <summary>
    /// Streams agent execution events without capturing the final result task.
    /// Convenience overload for callers that only need to observe events
    /// and do not require the <see cref="AgentRunResult{T}"/> from the <c>out</c> parameter.
    /// </summary>
    public static IAsyncEnumerable<IEvent> StreamAsync<T>(
        this IAgent<T> agent,
        string threadId,
        AgentRunInput input,
        CancellationToken cancellationToken = default)
    {
        return agent.StreamAsync(threadId, input, out _, cancellationToken);
    }
}
