namespace Nexus.Client.CliComponent.Models;

/// <summary>
/// Represents a saved conversation session (thread) from the FileRunStore.
/// Mirror of <c>Agent.UI.Models.SessionInfo</c> from the Unity AgentDemo.
/// </summary>
public class SessionInfo
{
    /// <summary>Unique thread identifier (folder name in the run store).</summary>
    public string ThreadId { get; init; } = string.Empty;

    /// <summary>Display-friendly name (derived from first user message or threadId).</summary>
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>Timestamp of the last activity.</summary>
    public DateTime LastActivity { get; init; } = DateTime.MinValue;

    /// <summary>Number of messages in this session.</summary>
    public int MessageCount { get; init; }

    /// <summary>The latest run ID for resuming.</summary>
    public string? LatestRunId { get; init; }
}
