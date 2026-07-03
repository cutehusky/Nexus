namespace Nexus.Core.Agent.Messages
{
    /// <summary>
    /// A message representing the result of a tool execution.
    /// Linked to its originating <see cref="AssistantMessage"/> via <see cref="ToolCallId"/>.
    /// Serves as the base class for tool-result messages with various content types.
    /// </summary>
    public class ToolMessage : MessageBase
    {
        /// <summary>
        /// The unique identifier linking this result to its originating <see cref="AssistantMessage"/>.
        /// </summary>
        public string ToolCallId { get; init; } = string.Empty;

        public override MessageRole Role => MessageRole.Tool;
    }
}