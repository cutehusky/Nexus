namespace Nexus.Client.CliComponent.Messages;

/// <summary>
/// Abstract base class for all chat message views in the CLI component.
/// Each message view owns a content string that can be rendered via Spectre.Console.
/// Mirror of <c>Agent.UI.Messages.MessageViewBase</c> from the Unity AgentDemo.
/// </summary>
public abstract class MessageViewBase
{
    /// <summary>The rendered content string for this message.</summary>
    public string Content { get; protected set; } = string.Empty;

    /// <summary>The title / header label for this message (e.g., "Assistant", "You", "System").</summary>
    public string Title { get; protected set; } = string.Empty;

    /// <summary>Unique identifier for this message entry.</summary>
    public string Id { get; }

    protected MessageViewBase(string id)
    {
        Id = id;
    }

    /// <summary>
    /// Returns the Spectre.Console markup string for this message.
    /// Subclasses override to provide custom styling.
    /// </summary>
    public abstract string ToMarkup();
}
