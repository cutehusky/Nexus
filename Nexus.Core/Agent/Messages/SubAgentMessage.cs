namespace Nexus.Core.Agent.Messages;

public class SubAgentMessage : ToolMessage
{
    public string SubAgentId { get; init; } = string.Empty;
    public string SubThreadId { get; init; } = string.Empty;
    
    /// <summary>
    /// Whether the tool execution completed successfully.
    /// </summary>
    public bool IsSuccess { get; init; } = true;


    /// <summary>
    /// Error message if the tool execution failed.
    /// Populated when <see cref="IsSuccess"/> is false.
    /// </summary>
    public string? Error { get; init; }
}