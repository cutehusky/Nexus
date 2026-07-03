namespace Nexus.Core.Agent.Messages
{
    /// <summary>
    /// A message representing a human user's input in a conversation.
    /// Serves as the base class for user-authored messages, including text and other content types.
    /// </summary>
    public abstract class UserMessage : MessageBase
    {
        public override MessageRole Role => MessageRole.User;
    }
}