using System;
using System.Diagnostics;

namespace Nexus.Core.Logger;

/// <summary>
/// A <see cref="TraceListener"/> that formats and writes trace events to
/// <see cref="Console"/> with level-based coloring.
/// </summary>
/// <remarks>
/// <para>
/// This listener is designed to be attached to a <see cref="TraceSource"/> (or
/// <see cref="System.Diagnostics.Trace"/> static methods) to provide colored
/// console output from the standard <see cref="System.Diagnostics"/> tracing
/// infrastructure. Unlike <see cref="ConsoleLogger"/>, which implements the
/// project's <see cref="ILogger"/> interface directly, this class plugs into
/// the existing <c>System.Diagnostics</c> pipeline so that any
/// <see cref="DiagnosticsLogger"/> output can be visualized on the console
/// without changing application code.
/// </para>
/// <para>
/// <b>Usage:</b>
/// <code>
/// // Attach to a specific TraceSource
/// var source = new TraceSource("Nexus");
/// source.Listeners.Add(new ConsoleTraceListener());
/// source.Listeners.Remove("Default");
/// source.Switch.Level = SourceLevels.All;
/// </code>
/// </para>
/// <para>
/// Color scheme by <see cref="TraceEventType"/>:
/// <list type="bullet">
///   <item><description>Verbose → Gray</description></item>
///   <item><description>Information → Cyan (Event) or White</description></item>
///   <item><description>Warning → Yellow</description></item>
///   <item><description>Error → Red</description></item>
///   <item><description>Critical → Red on black background</description></item>
/// </list>
/// </para>
/// </remarks>
public sealed class ConsoleTraceListener : TraceListener
{
    private readonly object _lock = new();
    private readonly string _timestampFormat;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsoleTraceListener"/> class.
    /// </summary>
    /// <param name="timestampFormat">
    /// Optional timestamp format string passed to <see cref="DateTime.ToString(string)"/>.
    /// Defaults to <c>"HH:mm:ss.fff"</c>. Set to <c>null</c> or <c>string.Empty</c>
    /// to suppress timestamps.
    /// </param>
    public ConsoleTraceListener(string? timestampFormat = "HH:mm:ss.fff")
    {
        _timestampFormat = timestampFormat ?? string.Empty;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsoleTraceListener"/> class
    /// with the specified name.
    /// </summary>
    public ConsoleTraceListener(string name, string? timestampFormat = "HH:mm:ss.fff")
        : base(name)
    {
        _timestampFormat = timestampFormat ?? string.Empty;
    }

    /// <inheritdoc />
    public override void Write(string? message)
    {
        WriteToConsole(ConsoleColor.White, null, message);
    }

    /// <inheritdoc />
    public override void WriteLine(string? message)
    {
        WriteToConsole(ConsoleColor.White, null, message);
    }

    /// <inheritdoc />
    public override void Write(string? message, string? category)
    {
        WriteToConsole(ConsoleColor.White, category, message);
    }

    /// <inheritdoc />
    public override void WriteLine(string? message, string? category)
    {
        WriteToConsole(ConsoleColor.White, category, message);
    }

    /// <inheritdoc />
    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message)
    {
        var (color, level, bgColor) = GetLevelInfo(eventType);
        var msg = FormatMessage(level, source, message);
        WriteToConsole(color, null, msg, bgColor);
    }

    /// <inheritdoc />
    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? format, params object?[]? args)
    {
        var message = args is { Length: > 0 }
            ? string.Format(format ?? string.Empty, args)
            : format;

        TraceEvent(eventCache, source, eventType, id, message);
    }

    /// <inheritdoc />
    public override void TraceData(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, object? data)
    {
        var message = data?.ToString() ?? string.Empty;
        TraceEvent(eventCache, source, eventType, id, message);
    }

    /// <inheritdoc />
    public override void TraceData(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, params object?[]? data)
    {
        var message = data is { Length: > 0 }
            ? string.Join(", ", data)
            : string.Empty;

        TraceEvent(eventCache, source, eventType, id, message);
    }

    /// <inheritdoc />
    public override void Fail(string? message)
    {
        var msg = $"FAIL: {message}";
        WriteToConsole(ConsoleColor.Red, null, msg, ConsoleColor.Black);
    }

    /// <inheritdoc />
    public override void Fail(string? message, string? detailMessage)
    {
        var msg = $"FAIL: {message}{Environment.NewLine}Detail: {detailMessage}";
        WriteToConsole(ConsoleColor.Red, null, msg, ConsoleColor.Black);
    }

    /// <inheritdoc />
    public override void Flush()
    {
        Console.Out.Flush();
    }

    /// <inheritdoc />
    public override void Close()
    {
        // No-op: console doesn't need closing
    }

    // ── Private helpers ──

    private string FormatMessage(string level, string source, string? message)
    {
        var ts = string.IsNullOrEmpty(_timestampFormat)
            ? string.Empty
            : $"[{DateTime.Now.ToString(_timestampFormat)}] ";

        return $"{ts}[{level}] [{source}] {message}";
    }

    private void WriteToConsole(ConsoleColor color, string? category, string? message, ConsoleColor? bgColor = null)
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

                if (category != null)
                    Console.WriteLine($"[{category}] {message}");
                else
                    Console.WriteLine(message);
            }
            finally
            {
                Console.ForegroundColor = originalColor;
                if (bgColor.HasValue)
                    Console.BackgroundColor = originalBgColor;
            }
        }
    }

    private static (ConsoleColor Color, string Level, ConsoleColor? BgColor) GetLevelInfo(TraceEventType eventType)
    {
        return eventType switch
        {
            TraceEventType.Verbose       => (ConsoleColor.Gray, "TRACE", null),
            TraceEventType.Information   => (ConsoleColor.White, "INFO", null),
            TraceEventType.Warning       => (ConsoleColor.Yellow, "WARN", null),
            TraceEventType.Error         => (ConsoleColor.Red, "ERROR", null),
            TraceEventType.Critical      => (ConsoleColor.Red, "CRITICAL", ConsoleColor.Black),
            TraceEventType.Start         => (ConsoleColor.Green, "START", null),
            TraceEventType.Stop          => (ConsoleColor.Green, "STOP", null),
            TraceEventType.Suspend       => (ConsoleColor.Magenta, "SUSPEND", null),
            TraceEventType.Resume        => (ConsoleColor.Magenta, "RESUME", null),
            TraceEventType.Transfer      => (ConsoleColor.Cyan, "TRANSFER", null),
            _                            => (ConsoleColor.White, "INFO", null),
        };
    }
}
