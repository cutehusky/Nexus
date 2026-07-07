namespace Nexus.Core.Agent.Messages
{
    /// <summary>
    /// A message containing the text result of a tool execution performed by a sub-agent.
    /// Linked to its originating <see cref="AssistantMessage"/> via <see cref="ToolMessage.ToolCallId"/>.
    /// Used when a tool is executed within a sub-agent context (e.g., external tool delegation).
    /// </summary>
    public class SubAgentTextMessage : SubAgentMessage, ITextMessage
    {
        /// <summary>
        /// The text content of the tool execution result.
        /// Populated when <see cref="IsSuccess"/> is true.
        /// </summary>
        public string Content { get; init; } = string.Empty;

    }
}