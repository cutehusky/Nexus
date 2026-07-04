using System;
using System.Diagnostics;

namespace Nexus.Core.Logger;

/// <summary>
/// An <see cref="ILogger"/> implementation backed by <see cref="System.Diagnostics.TraceSource"/>.
/// Maps the application-level log levels to <see cref="TraceEventType"/> and writes
/// structured entries through the standard <see cref="System.Diagnostics"/> tracing
/// infrastructure (listeners, switches, etc.).
/// </summary>
/// <remarks>
/// <para>
/// By default, <see cref="TraceSource"/> writes to the <see cref="DefaultTraceListener"/>,
/// which outputs to the debugger and attached trace listeners. To route output to the
/// console, event log, or a file, add additional listeners either programmatically or
/// via the application's configuration file (app.config / web.config).
/// </para>
/// <para>
/// To control verbosity at runtime, set the <see cref="SourceSwitch.Level"/> on the
/// underlying <see cref="TraceSource"/>.
/// </para>
/// <para>
/// Configuration example (app.config):
/// <code>
/// <configuration>
///   <system.diagnostics>
///     <sources>
///       <source name="Nexus" switchName="NexusSwitch" switchType="System.Diagnostics.SourceSwitch">
///         <listeners>
///           <add name="console" type="System.Diagnostics.ConsoleTraceListener"/>
///           <remove name="Default"/>
///         </listeners>
///       </source>
///     </sources>
///     <switches>
///       <add name="NexusSwitch" value="Information"/>
///     </switches>
///   </system.diagnostics>
/// </configuration>
/// </code>
/// </remarks>
public class DiagnosticsLogger : ILogger, IDisposable
{
    private readonly TraceSource _traceSource;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiagnosticsLogger"/> class
    /// with the specified source name.
    /// </summary>
    /// <param name="sourceName">
    /// The name of the <see cref="TraceSource"/>. This is used for configuration matching
    /// in app.config and for identifying the source in trace output. Defaults to "Nexus".
    /// </param>
    public DiagnosticsLogger(string sourceName = "Nexus")
    {
        _traceSource = new TraceSource(sourceName);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DiagnosticsLogger"/> class
    /// with an existing <see cref="TraceSource"/>.
    /// </summary>
    /// <param name="traceSource">The <see cref="TraceSource"/> to write to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="traceSource"/> is null.</exception>
    public DiagnosticsLogger(TraceSource traceSource)
    {
        _traceSource = traceSource ?? throw new ArgumentNullException(nameof(traceSource));
    }

    /// <inheritdoc />
    public void LogInfo(string category, string message, string? traceId = null)
    {
        TraceEvent(TraceEventType.Information, category, BuildMessage(message, traceId));
    }

    /// <inheritdoc />
    public void LogDebug(string category, string message, string? traceId = null)
    {
        TraceEvent(TraceEventType.Verbose, category, BuildMessage(message, traceId));
    }

    /// <inheritdoc />
    public void LogTrace(string category, string message, string? traceId = null)
    {
        TraceEvent(TraceEventType.Verbose, category, BuildMessage(message, traceId));
    }

    /// <inheritdoc />
    public void LogWarning(string category, string message, string? traceId = null)
    {
        TraceEvent(TraceEventType.Warning, category, BuildMessage(message, traceId));
    }

    /// <inheritdoc />
    public void LogError(string category, string message, Exception? exception = null, string? traceId = null)
    {
        var msg = exception is null
            ? message
            : $"{message}{Environment.NewLine}Exception: {exception}";

        TraceEvent(TraceEventType.Error, category, BuildMessage(msg, traceId));
    }

    /// <inheritdoc />
    public void LogCritical(string category, string message, Exception? exception = null, string? traceId = null)
    {
        var msg = exception is null
            ? message
            : $"{message}{Environment.NewLine}Exception: {exception}";

        TraceEvent(TraceEventType.Critical, category, BuildMessage(msg, traceId));
    }

    /// <inheritdoc />
    public void LogEvent(string category, string eventType, string details, string? traceId = null)
    {
        var msg = $"[{eventType}] {details}";
        TraceEvent(TraceEventType.Information, category, BuildMessage(msg, traceId));
    }

    /// <summary>
    /// Flushes all buffered trace output and releases managed resources.
    /// </summary>
    public void Flush()
    {
        _traceSource.Flush();
    }

    /// <summary>
    /// Closes the underlying <see cref="TraceSource"/> and flushes listeners.
    /// After calling this method, no further trace output will be written.
    /// </summary>
    protected void Close()
    {
        _traceSource.Close();
    }

    private static string BuildMessage(string message, string? traceId)
    {
        if (string.IsNullOrEmpty(traceId))
            return message;
        return $"[trace:{traceId}] {message}";
    }

    private void TraceEvent(TraceEventType eventType, string category, string message)
    {
        _traceSource.TraceEvent(eventType, category.GetHashCode(), "[{0}] {1}", category, message);
    }

    public void Dispose()
    {
        Close();
    }
}
