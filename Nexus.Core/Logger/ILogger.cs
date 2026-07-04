using System;

namespace Nexus.Core.Logger;

/// <summary>
/// A lightweight diagnostic logger for LLM provider and agent operations.
/// Implementations receive structured log entries for streaming events,
/// reasoning content, tool calls, and agent lifecycle.
/// </summary>
public interface ILogger
{
    void LogInfo(string category, string message, string? traceId = null);
    void LogDebug(string category, string message, string? traceId = null);
    void LogTrace(string category, string message, string? traceId = null);
    
    void LogWarning(string category, string message, string? traceId = null);
    
    void LogError(string category, string message, Exception? exception = null, string? traceId = null);
    
    void LogCritical(string category, string message, Exception? exception = null, string? traceId = null);
    
    void LogEvent(string category, string eventType, string details, string? traceId = null);
}
