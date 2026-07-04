using System;

namespace Nexus.Core.Logger;

/// <summary>
/// A no-op implementation of <see cref="ILogger"/> that discards all log entries.
/// Used as the default logger when no logger is provided.
/// </summary>
public sealed class NullLogger : ILogger
{
    /// <summary>
    /// The singleton instance of <see cref="NullLogger"/>.
    /// </summary>
    public static readonly NullLogger Instance = new();

    private NullLogger() { }

    /// <inheritdoc />
    public void LogInfo(string category, string message, string? traceId = null) { }

    /// <inheritdoc />
    public void LogDebug(string category, string message, string? traceId = null) { }

    /// <inheritdoc />
    public void LogTrace(string category, string message, string? traceId = null) { }

    /// <inheritdoc />
    public void LogWarning(string category, string message, string? traceId = null) { }

    /// <inheritdoc />
    public void LogError(string category, string message, Exception? exception = null, string? traceId = null) { }

    /// <inheritdoc />
    public void LogCritical(string category, string message, Exception? exception = null, string? traceId = null) { }

    /// <inheritdoc />
    public void LogEvent(string category, string eventType, string details, string? traceId = null) { }
}
