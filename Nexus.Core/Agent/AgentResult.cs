using Nexus.Core.Agent.Context;

namespace Nexus.Core.Agent
{
    /// <summary>
    /// Represents the result of an agent execution.
    /// </summary>
    public record AgentResult<T>
    {
        public T? Output { get; init; }
        
        public AgentRunSnapshot RunSnapshot { get; init; }
        
        /// <summary>
        /// Whether the execution completed successfully.
        /// </summary>
        public bool Success { get; init; } = true;
        
        /// <summary>
        /// Error message if execution failed.
        /// </summary>
        public string? ErrorMessage { get; init; }
    }
}