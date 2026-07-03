namespace Nexus.Core.Agent.Messages
{
    /// <summary>
    /// Defines the role of a message in a conversation.
    /// </summary>
    public enum MessageRole
    {
        /// <summary>
        /// System-level instructions for the AI.
        /// </summary>
        System,
        
        /// <summary>
        /// User input / human message.
        /// </summary>
        User,
        
        /// <summary>
        /// AI assistant response.
        /// </summary>
        Assistant,
        
        /// <summary>
        /// Tool execution result.
        /// </summary>
        Tool,
        
        /// <summary>
        /// Reasoning message.
        /// </summary>
        Reasoning,
    }
}