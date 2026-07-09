namespace Nexus.Core.Agent.Messages
{
    /// <summary>
    /// A message containing the text result of a tool execution.
    /// Linked to its originating <see cref="AssistantMessage"/> via <see cref="ToolMessage.ToolCallId"/>.
    /// </summary>
    public class ToolTextMessage : ToolMessage, ITextMessage
    {
        /// <summary>
        /// The text content of the tool execution result.
        /// Populated when <see cref="ToolMessage.IsSuccess"/> is true.
        /// </summary>
        public string Content { get; init; } = string.Empty;
    }
}