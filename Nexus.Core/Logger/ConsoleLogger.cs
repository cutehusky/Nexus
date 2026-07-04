using System;
using System.Collections.Generic;

namespace Nexus.Core.Logger;

/// <summary>
/// An <see cref="ILogger"/> implementation that writes formatted log output
/// directly to <see cref="Console"/> with level-based coloring.
/// Useful for console applications, demos, and debugging scenarios where
/// immediate visual feedback is needed without configuring the
/// <see cref="System.Diagnostics"/> tracing infrastructure.
/// </summary>
/// <remarks>
/// <para>
/// Output format: <c>[LEVEL] category: message</c>
/// </para>
/// <para>
/// Color scheme:
/// <list type="bullet">
///   <item><description>Trace / Debug → Gray</description></item>
///   <item><description>Info → Default (white)</description></item>
///   <item><description>Warning → Yellow</description></item>
///   <item><description>Error → Red</description></item>
///   <item><description>Critical → Red on black background</description></item>
/// </list>
/// </para>
/// <para>
/// This logger does not use <see cref="System.Diagnostics.TraceSource"/> —
/// it writes directly to <see cref="Console.Out"/>. For integration with the
/// standard .NET tracing infrastructure, use <see cref="DiagnosticsLogger"/> instead.
/// </para>
/// </remarks>
public sealed class ConsoleLogger : ILogger
{
    private readonly object _lock = new();
    private readonly LoggerFilter _filter;

    /// <summary>
    /// The singleton instance of <see cref="ConsoleLogger"/> that writes to
    /// <see cref="Console.Out"/> with default settings (all levels, no filters).
    /// </summary>
    public static readonly ConsoleLogger Instance = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsoleLogger"/> class
    /// with optional log level, category, and event-type filtering.
    /// </summary>
    /// <param name="minLevel">
    /// The minimum <see cref="LogLevel"/> to log. Messages below this level
    /// are discarded. Defaults to <see cref="LogLevel.Trace"/> (all messages).
    /// </param>
    /// <param name="categoryFilter">
    /// Optional set of category names to include or exclude.
    /// When null, all categories are allowed.
    /// </param>
    /// <param name="categoryFilterMode">
    /// <see cref="LogFilterMode.Include"/> — only matching categories are logged;
    /// <see cref="LogFilterMode.Exclude"/> — matching categories are suppressed.
    /// Ignored when <paramref name="categoryFilter"/> is null.
    /// </param>
    /// <param name="eventTypeFilter">
    /// Optional set of event type names to include or exclude (applies to <see cref="LogEvent"/> only).
    /// When null, all event types are allowed.
    /// </param>
    /// <param name="eventTypeFilterMode">
    /// <see cref="LogFilterMode.Include"/> — only matching event types are logged;
    /// <see cref="LogFilterMode.Exclude"/> — matching event types are suppressed.
    /// Ignored when <paramref name="eventTypeFilter"/> is null.
    /// </param>
    public ConsoleLogger(
        LogLevel minLevel = LogLevel.Trace,
        IEnumerable<string>? categoryFilter = null,
        LogFilterMode categoryFilterMode = LogFilterMode.Include,
        IEnumerable<string>? eventTypeFilter = null,
        LogFilterMode eventTypeFilterMode = LogFilterMode.Include)
    {
        _filter = new LoggerFilter(minLevel, categoryFilter, categoryFilterMode, eventTypeFilter, eventTypeFilterMode);
    }

    /// <inheritdoc />
    public void LogInfo(string category, string message, string? traceId = null)
    {
        if (!_filter.ShouldLog(LogLevel.Info, category)) return;
        WriteLine(ConsoleColor.White, "INFO", category, message, traceId);
    }

    /// <inheritdoc />
    public void LogDebug(string category, string message, string? traceId = null)
    {
        if (!_filter.ShouldLog(LogLevel.Debug, category)) return;
        WriteLine(ConsoleColor.Gray, "DEBUG", category, message, traceId);
    }

    /// <inheritdoc />
    public void LogTrace(string category, string message, string? traceId = null)
    {
        if (!_filter.ShouldLog(LogLevel.Trace, category)) return;
        WriteLine(ConsoleColor.Gray, "TRACE", category, message, traceId);
    }

    /// <inheritdoc />
    public void LogWarning(string category, string message, string? traceId = null)
    {
        if (!_filter.ShouldLog(LogLevel.Warning, category)) return;
        WriteLine(ConsoleColor.Yellow, "WARN", category, message, traceId);
    }

    /// <inheritdoc />
    public void LogError(string category, string message, Exception? exception = null, string? traceId = null)
    {
        if (!_filter.ShouldLog(LogLevel.Error, category)) return;
        var msg = exception is null
            ? message
            : $"{message}{Environment.NewLine}Exception: {exception}";

        WriteLine(ConsoleColor.Red, "ERROR", category, msg, traceId);
    }

    /// <inheritdoc />
    public void LogCritical(string category, string message, Exception? exception = null, string? traceId = null)
    {
        if (!_filter.ShouldLog(LogLevel.Critical, category)) return;
        var msg = exception is null
            ? message
            : $"{message}{Environment.NewLine}Exception: {exception}";

        WriteLine(ConsoleColor.Red, "CRITICAL", category, msg, traceId, ConsoleColor.Black);
    }

    /// <inheritdoc />
    public void LogEvent(string category, string eventType, string details, string? traceId = null)
    {
        if (!_filter.ShouldLogEvent(LogLevel.Info, category, eventType)) return;
        var msg = $"[{eventType}] {details}";
        WriteLine(ConsoleColor.Cyan, "EVENT", category, msg, traceId);
    }

    private void WriteLine(ConsoleColor color, string level, string category, string message, string? traceId = null, ConsoleColor? bgColor = null)
    {
        lock (_lock)
        {
            var originalColor = Console.ForegroundColor;
            var originalBgColor = Console.BackgroundColor;

            try
            {
                if (bgColor.HasValue)
                    Console.BackgroundColor = bgColor.Value;

                Console.ForegroundColor = color;
                var timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
                var trace = !string.IsNullOrEmpty(traceId) ? $" [trace:{traceId}]" : "";
                Console.WriteLine($"[{timestamp}] [{level}] [{category}]{trace} {message}");
            }
            finally
            {
                Console.ForegroundColor = originalColor;
                if (bgColor.HasValue)
                    Console.BackgroundColor = originalBgColor;
            }
        }
    }
}
