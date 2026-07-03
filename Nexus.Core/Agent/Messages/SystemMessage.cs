namespace Nexus.Core.Agent.Messages
{
    /// <summary>
    /// A message representing system-level instructions for the AI.
    /// Typically injected at the start of a conversation to define the AI's persona, constraints, and behavior.
    /// </summary>
    public class SystemMessage : MessageBase, ITextMessage
    {
        public override MessageRole Role => MessageRole.System;

        /// <summary>
        /// The system prompt content.
        /// </summary>
        public string Content { get; init; } = string.Empty;
    }
}