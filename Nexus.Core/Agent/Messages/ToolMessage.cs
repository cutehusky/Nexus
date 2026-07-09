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
        /// Whether the tool execution completed successfully.
        /// </summary>
        public bool IsSuccess { get; init; } = true;

        /// <summary>
        /// Error message if the tool execution failed.
        /// Populated when <see cref="IsSuccess"/> is false.
        /// </summary>
        public string? Error { get; init; }
        
        /// <summary>
        /// The unique identifier linking this result to its originating <see cref="AssistantMessage"/>.
        /// </summary>
        public string ToolCallId { get; init; } = string.Empty;

        public override MessageRole Role => MessageRole.Tool;
    }
}