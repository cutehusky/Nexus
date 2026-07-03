namespace Nexus.Core.Agent.Messages
{
    /// <summary>
    /// Defines a contract for messages that contain textual content.
    /// Implemented by text-based message types across all roles (user, assistant, tool, system).
    /// </summary>
    public interface ITextMessage
    {
        /// <summary>
        /// Gets the text content of the message.
        /// </summary>
        string Content { get; }
    }
}
