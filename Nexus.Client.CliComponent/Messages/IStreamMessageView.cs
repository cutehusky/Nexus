namespace Nexus.Client.CliComponent.Messages;

/// <summary>
/// Interface for message views that support streaming content.
/// Mirror of <c>Agent.UI.Messages.IStreamMessageView</c> from the Unity AgentDemo.
/// </summary>
public interface IStreamMessageView
{
    /// <summary>Whether this message is still receiving streaming content.</summary>
    bool IsStreaming { get; }

    /// <summary>Marks the message as complete (no more streaming content).</summary>
    void FinishStreaming();
}
