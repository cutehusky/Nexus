using System;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the datetime tool.
/// The LLM specifies the format and optional timezone for the current date/time.
/// </summary>
public sealed record DateTimeParams : IToolParameter
{
    /// <summary>
    /// The format to return the current date/time in.
    /// </summary>
    [ToolParameter("The format to return: 'utc' (default, Coordinated Universal Time), 'local' (system local time), 'unix' (Unix epoch seconds), 'iso' (ISO 8601 format), 'date' (date only), 'time' (time only).")]
    public string Format { get; init; } = "utc";

    /// <summary>
    /// Optional timezone identifier for local/iso formats.
    /// </summary>
    [ToolParameter("Optional timezone identifier (e.g., 'America/New_York', 'Asia/Tokyo', 'Europe/London'). Only used with 'local' or 'iso' format. Uses Windows timezone IDs by default.")]
    public string? Timezone { get; init; }
}

/// <summary>
/// Returns the current date and time in various formats.
/// Useful when the agent needs to know the current time, date, or timestamp
/// for context-aware responses, scheduling, logging, or time-sensitive operations.
/// Supports UTC, local time, Unix timestamps, and ISO 8601 formats.
/// </summary>
public sealed class DateTimeTool : ToolBase<DateTimeParams>
{
    public override string Name => "datetime";
    public override string Description =>
        "Get the current date and time in the specified format. " +
        "Supports UTC time, local system time, Unix epoch timestamps, " +
        "ISO 8601 strings, date-only, and time-only formats. " +
        "Use this when you need a temporal reference point for answering " +
        "time-sensitive questions, generating timestamps, or scheduling.";

    public override Task<ToolResult> ExecuteAsync(
        DateTimeParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var result = parameters.Format?.ToLowerInvariant() switch
        {
            "local" => parameters.Timezone != null
                ? $"Current time ({parameters.Timezone}): {TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, parameters.Timezone):yyyy-MM-dd HH:mm:ss}"
                : $"Current local time: {now.ToLocalTime():yyyy-MM-dd HH:mm:ss}",
            "unix" => $"Unix timestamp: {new DateTimeOffset(now).ToUnixTimeSeconds()}",
            "iso" => parameters.Timezone != null
                ? $"ISO 8601: {TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, parameters.Timezone):O}"
                : $"ISO 8601: {now:O}",
            "date" => $"Current date: {now:yyyy-MM-dd}",
            "time" => $"Current time (UTC): {now:HH:mm:ss}",
            _ => $"Current UTC time: {now:yyyy-MM-dd HH:mm:ss} UTC"
        };

        return Task.FromResult(ToolResult.FromSuccess(result));
    }
}
