namespace Nexus.Core.LLM;

/// <summary>
/// A lightweight diagnostic logger for LLM provider and agent operations.
/// Implementations receive structured log entries for streaming events,
/// reasoning content, tool calls, and agent lifecycle.
/// </summary>
public interface ILlmLogger
{
    /// <summary>Logs a generic informational message.</summary>
    void LogInfo(string category, string message);
    
    void LogWarning(string category, string message);

    /// <summary>Logs a reasoning/thinking content chunk from the LLM stream.</summary>
    void LogReasoningDelta(string category, string delta, int length);

    /// <summary>Logs a text content delta from the LLM stream.</summary>
    void LogTextDelta(string category, string delta, int length);

    /// <summary>Logs a tool call being started in the stream.</summary>
    void LogToolCallStarted(string category, string toolCallId, string functionName);

    /// <summary>Logs a tool call arguments delta.</summary>
    void LogToolCallArguments(string category, string toolCallId, string argumentsDelta);

    /// <summary>Logs a tool call being completed.</summary>
    void LogToolCallFinished(string category, string toolCallId, string functionName, string fullArguments);

    /// <summary>Logs the stream being completed.</summary>
    void LogStreamCompleted(string category, string? finishReason, LlmUsage? usage);

    /// <summary>Logs an agent-level event.</summary>
    void LogAgentEvent(string category, string eventType, string details);
}

/// <summary>
/// A no-op implementation of <see cref="ILlmLogger"/> that ignores all log calls.
/// Used as the default when no logger is configured.
/// </summary>
public sealed class NullLlmLogger : ILlmLogger
{
    /// <summary>Singleton instance.</summary>
    public static readonly NullLlmLogger Instance = new();

    private NullLlmLogger() { }

    /// <inheritdoc />
    public void LogInfo(string category, string message) { }

    public void LogWarning(string category, string message) { }

    /// <inheritdoc />
    public void LogReasoningDelta(string category, string delta, int length) { }

    /// <inheritdoc />
    public void LogTextDelta(string category, string delta, int length) { }

    /// <inheritdoc />
    public void LogToolCallStarted(string category, string toolCallId, string functionName) { }

    /// <inheritdoc />
    public void LogToolCallArguments(string category, string toolCallId, string argumentsDelta) { }

    /// <inheritdoc />
    public void LogToolCallFinished(string category, string toolCallId, string functionName, string fullArguments) { }

    /// <inheritdoc />
    public void LogStreamCompleted(string category, string? finishReason, LlmUsage? usage) { }

    /// <inheritdoc />
    public void LogAgentEvent(string category, string eventType, string details) { }
}
