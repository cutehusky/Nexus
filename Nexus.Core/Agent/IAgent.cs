using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent.Event;

namespace Nexus.Core.Agent;

/// <summary>
/// Defines the base contract for all agent implementations.
/// </summary>
public interface IAgent<TOutput>
{
    /// <summary>
    /// Unique identifier for this agent instance.
    /// </summary>
    string Id { get; }
    
    /// <summary>
    /// Human-readable name for this agent.
    /// </summary>
    string Name { get; }
    
    /// <summary>
    /// Configuration governing this agent's execution behavior.
    /// </summary>
    AgentConfig Config { get; }

    /// <summary>
    /// Executes the agent against the given conversation and returns the result.
    /// </summary>
    /// <param name="threadId"></param>
    /// <param name="input"></param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>An <see cref="AgentRunResult{T}"/> containing the agent's response and execution details.</returns>
    Task<AgentRunResult<TOutput>> ExecuteAsync(
        string threadId,
        AgentRunInput input,
        CancellationToken cancellationToken = default
    );
    
    IAsyncEnumerable<IEvent> StreamAsync(
        string threadId,
        AgentRunInput input,
        out Task<AgentRunResult<TOutput>> resultTask,
        CancellationToken cancellationToken = default
    );
}