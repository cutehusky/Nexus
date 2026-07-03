namespace Nexus.Core.Agent.Messages
{
    /// <summary>
    /// A message containing the text result of a tool execution.
    /// Linked to its originating <see cref="AssistantMessage"/> via <see cref="ToolCallId"/>.
    /// </summary>
    public class ToolTextMessage : ToolMessage, ITextMessage
    {
        /// <summary>
        /// Whether the tool execution completed successfully.
        /// </summary>
        public bool IsSuccess { get; init; } = true;

        /// <summary>
        /// The text content of the tool execution result.
        /// Populated when <see cref="IsSuccess"/> is true.
        /// </summary>
        public string Content { get; init; } = string.Empty;

        /// <summary>
        /// Error message if the tool execution failed.
        /// Populated when <see cref="IsSuccess"/> is false.
        /// </summary>
        public string? Error { get; init; }
    }
}