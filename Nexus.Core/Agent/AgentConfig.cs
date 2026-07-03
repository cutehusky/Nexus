namespace Nexus.Core.Agent
{
    /// <summary>
    /// Configuration for an agent's execution behavior.
    /// </summary>
    public record AgentConfig
    {
        /// <summary>
        /// The system-level prompt that defines the agent's behavior and persona.
        /// </summary>
        public string SystemPrompt { get; init; } = string.Empty;
        
        /// <summary>
        /// Maximum number of ReAct loop iterations before forced termination.
        /// </summary>
        public int MaxIterations { get; init; } = 10;
        
        /// <summary>
        /// LLM temperature setting (0.0 = deterministic, 1.0 = creative).
        /// </summary>
        public double Temperature { get; init; } = 0.7;
        
        public bool EmitSnapshots { get; init; } = true;
    }
}