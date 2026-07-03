namespace Nexus.Core.Agent.Messages
{
    /// <summary>
    /// A message containing text content authored by a user.
    /// Represents a human's textual input in a conversation.
    /// </summary>
    public class UserTextMessage : UserMessage, ITextMessage
    {
        /// <summary>
        /// The text content of the user message.
        /// </summary>
        public string Content { get; init; } = string.Empty;
    }
}