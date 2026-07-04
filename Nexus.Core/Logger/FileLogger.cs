using System;
using System.Collections.Generic;
using System.IO;

namespace Nexus.Core.Logger;

/// <summary>
/// An <see cref="ILogger"/> implementation that writes formatted log output
/// to a file. Supports configurable log level filtering, category/event-type
/// filtering, file path, and append/create mode.
/// </summary>
/// <remarks>
/// <para>
/// Output format: <c>[timestamp] [LEVEL] [category][ trace:{traceId}] message</c>
/// </para>
/// <para>
/// This logger is thread-safe. All write operations are synchronized via a lock.
/// The underlying <see cref="StreamWriter"/> is opened in the constructor and
/// can be configured to auto-flush after each write.
/// </para>
/// </remarks>
public sealed class FileLogger : ILogger, IDisposable
{
    private readonly object _lock = new();
    private readonly LoggerFilter _filter;
    private StreamWriter? _writer;
    private bool _disposed;

    /// <summary>
    /// Gets the full path to the log file being written to.
    /// Resolves to the absolute path at construction time.
    /// </summary>
    public string FilePath { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="FileLogger"/> class.
    /// </summary>
    /// <param name="filePath">
    /// The full path to the log file. If the directory does not exist, it will be created.
    /// </param>
    /// <param name="minLevel">
    /// The minimum <see cref="LogLevel"/> to log. Messages below this level are discarded.
    /// Defaults to <see cref="LogLevel.Trace"/> (all messages).
    /// </param>
    /// <param name="append">
    /// If <c>true</c>, appends to the existing file; if <c>false</c>, overwrites it.
    /// Defaults to <c>true</c>.
    /// </param>
    /// <param name="autoFlush">
    /// If <c>true</c>, flushes the <see cref="StreamWriter"/> after every write.
    /// Defaults to <c>true</c> for real-time log visibility.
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
    /// <exception cref="ArgumentNullException"><paramref name="filePath"/> is null or empty.</exception>
    public FileLogger(
        string filePath,
        LogLevel minLevel = LogLevel.Trace,
        bool append = true,
        bool autoFlush = true,
        IEnumerable<string>? categoryFilter = null,
        LogFilterMode categoryFilterMode = LogFilterMode.Include,
        IEnumerable<string>? eventTypeFilter = null,
        LogFilterMode eventTypeFilterMode = LogFilterMode.Include)
    {
        if (string.IsNullOrEmpty(filePath))
            throw new ArgumentNullException(nameof(filePath));

        FilePath = Path.GetFullPath(filePath);
        _filter = new LoggerFilter(minLevel, categoryFilter, categoryFilterMode, eventTypeFilter, eventTypeFilterMode);

        // Ensure the directory exists
        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        // Open the stream immediately to fail fast on invalid paths
        _writer = new StreamWriter(FilePath, append)
        {
            AutoFlush = autoFlush
        };
    }

    /// <inheritdoc />
    public void LogInfo(string category, string message, string? traceId = null)
    {
        if (!_filter.ShouldLog(LogLevel.Info, category)) return;
        WriteLine("INFO", category, message, traceId);
    }

    /// <inheritdoc />
    public void LogDebug(string category, string message, string? traceId = null)
    {
        if (!_filter.ShouldLog(LogLevel.Debug, category)) return;
        WriteLine("DEBUG", category, message, traceId);
    }

    /// <inheritdoc />
    public void LogTrace(string category, string message, string? traceId = null)
    {
        if (!_filter.ShouldLog(LogLevel.Trace, category)) return;
        WriteLine("TRACE", category, message, traceId);
    }

    /// <inheritdoc />
    public void LogWarning(string category, string message, string? traceId = null)
    {
        if (!_filter.ShouldLog(LogLevel.Warning, category)) return;
        WriteLine("WARN", category, message, traceId);
    }

    /// <inheritdoc />
    public void LogError(string category, string message, Exception? exception = null, string? traceId = null)
    {
        if (!_filter.ShouldLog(LogLevel.Error, category)) return;

        var msg = exception is null
            ? message
            : $"{message}{Environment.NewLine}Exception: {exception}";

        WriteLine("ERROR", category, msg, traceId);
    }

    /// <inheritdoc />
    public void LogCritical(string category, string message, Exception? exception = null, string? traceId = null)
    {
        if (!_filter.ShouldLog(LogLevel.Critical, category)) return;

        var msg = exception is null
            ? message
            : $"{message}{Environment.NewLine}Exception: {exception}";

        WriteLine("CRITICAL", category, msg, traceId);
    }

    /// <inheritdoc />
    public void LogEvent(string category, string eventType, string details, string? traceId = null)
    {
        if (!_filter.ShouldLogEvent(LogLevel.Info, category, eventType)) return;

        var msg = $"[{eventType}] {details}";
        WriteLine("EVENT", category, msg, traceId);
    }

    /// <summary>
    /// Forces any buffered log data to be written to the file.
    /// </summary>
    public void Flush()
    {
        lock (_lock)
        {
            _writer?.Flush();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _writer?.Flush();
            _writer?.Dispose();
            _writer = null;
        }
    }

    private void WriteLine(string level, string category, string message, string? traceId)
    {
        lock (_lock)
        {
            if (_disposed || _writer == null) return;

            var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            var trace = !string.IsNullOrEmpty(traceId) ? $" [trace:{traceId}]" : "";
            _writer.WriteLine($"[{timestamp}] [{level}] [{category}]{trace} {message}");
        }
    }
}
