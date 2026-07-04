using System;
using System.Collections.Generic;
using System.Linq;

namespace Nexus.Core.Logger;

/// <summary>
/// Defines log severity levels with increasing severity.
/// Used by <see cref="ILogger"/> implementations to filter log output.
/// </summary>
public enum LogLevel
{
    /// <summary>Most verbose level — all messages are logged.</summary>
    Trace = 0,

    /// <summary>Detailed debugging information.</summary>
    Debug = 1,

    /// <summary>Informational messages about normal operation.</summary>
    Info = 2,

    /// <summary>Warning messages about potential issues.</summary>
    Warning = 3,

    /// <summary>Error messages about failures.</summary>
    Error = 4,

    /// <summary>Critical failures that may require immediate attention.</summary>
    Critical = 5
}

/// <summary>
/// Defines whether filter rules operate in include mode
/// (only matching entries are shown) or exclude mode
/// (matching entries are hidden).
/// </summary>
public enum LogFilterMode
{
    /// <summary>Only entries matching one of the filter values are logged.</summary>
    Include,

    /// <summary>Entries matching one of the filter values are suppressed.</summary>
    Exclude
}

/// <summary>
/// Shared filtering logic for <see cref="ILogger"/> implementations.
/// Encapsulates minimum log level, category filtering, and event-type filtering
/// so that <see cref="ConsoleLogger"/> and <see cref="FileLogger"/> do not
/// duplicate the filtering code.
/// </summary>
public sealed class LoggerFilter
{
    private readonly LogLevel _minLevel;
    private readonly LogFilterMode _categoryFilterMode;
    private readonly HashSet<string> _categoryFilters;
    private readonly LogFilterMode _eventTypeFilterMode;
    private readonly HashSet<string> _eventTypeFilters;

    /// <summary>
    /// Initializes a new instance of the <see cref="LoggerFilter"/> class.
    /// </summary>
    /// <param name="minLevel">
    /// The minimum <see cref="LogLevel"/> to log. Messages below this level
    /// are discarded. Defaults to <see cref="LogLevel.Trace"/> (all messages).
    /// </param>
    /// <param name="categoryFilter">
    /// Optional set of category names to include or exclude.
    /// When null or empty, all categories are allowed.
    /// </param>
    /// <param name="categoryFilterMode">
    /// <see cref="LogFilterMode.Include"/> — only matching categories are logged;
    /// <see cref="LogFilterMode.Exclude"/> — matching categories are suppressed.
    /// Ignored when <paramref name="categoryFilter"/> is null or empty.
    /// </param>
    /// <param name="eventTypeFilter">
    /// Optional set of event type names to include or exclude (applies to <see cref="ILogger.LogEvent"/> only).
    /// When null or empty, all event types are allowed.
    /// </param>
    /// <param name="eventTypeFilterMode">
    /// <see cref="LogFilterMode.Include"/> — only matching event types are logged;
    /// <see cref="LogFilterMode.Exclude"/> — matching event types are suppressed.
    /// Ignored when <paramref name="eventTypeFilter"/> is null or empty.
    /// </param>
    public LoggerFilter(
        LogLevel minLevel = LogLevel.Trace,
        IEnumerable<string>? categoryFilter = null,
        LogFilterMode categoryFilterMode = LogFilterMode.Include,
        IEnumerable<string>? eventTypeFilter = null,
        LogFilterMode eventTypeFilterMode = LogFilterMode.Include)
    {
        _minLevel = minLevel;
        _categoryFilterMode = categoryFilterMode;
        _categoryFilters = categoryFilter?.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>();
        _eventTypeFilterMode = eventTypeFilterMode;
        _eventTypeFilters = eventTypeFilter?.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>();
    }

    /// <summary>
    /// Gets the minimum log level configured for this filter.
    /// </summary>
    public LogLevel MinLevel => _minLevel;

    /// <summary>
    /// Determines whether a message with the given level and category
    /// should be logged, considering the minimum log level and category filters.
    /// </summary>
    /// <param name="level">The log level of the message.</param>
    /// <param name="category">The category of the message.</param>
    /// <returns><c>true</c> if the message passes all filters; <c>false</c> otherwise.</returns>
    public bool ShouldLog(LogLevel level, string category)
    {
        if (_minLevel > level) return false;
        return ShouldLogCategory(category);
    }

    /// <summary>
    /// Determines whether a log event with the given level, category, and event type
    /// should be logged, considering the minimum log level, category filters,
    /// and event-type filters.
    /// </summary>
    /// <param name="level">The log level of the event.</param>
    /// <param name="category">The category of the event.</param>
    /// <param name="eventType">The event type (passed via <see cref="ILogger.LogEvent"/>).</param>
    /// <returns><c>true</c> if the event passes all filters; <c>false</c> otherwise.</returns>
    public bool ShouldLogEvent(LogLevel level, string category, string eventType)
    {
        if (_minLevel > level) return false;
        if (!ShouldLogCategory(category)) return false;
        return ShouldLogEventType(eventType);
    }

    private bool ShouldLogCategory(string category)
    {
        if (_categoryFilters.Count == 0)
            return true;

        var matches = _categoryFilters.Contains(category);
        return _categoryFilterMode == LogFilterMode.Include ? matches : !matches;
    }

    private bool ShouldLogEventType(string eventType)
    {
        if (_eventTypeFilters.Count == 0)
            return true;

        var matches = _eventTypeFilters.Contains(eventType);
        return _eventTypeFilterMode == LogFilterMode.Include ? matches : !matches;
    }
}
