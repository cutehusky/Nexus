using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.LLM;

namespace Nexus.Core.Logger;

/// <summary>
/// Extension methods for <see cref="ILogger"/> providing structured logging
/// helpers for LLM streaming events, tool calls, and agent lifecycle events.
/// These methods are not part of the interface itself but are available to all
/// <see cref="ILogger"/> implementations through C# extension method resolution.
/// </summary>
public static class LoggerLlmStreamExtensions
{
    // ── LLM stream logging wrapper ──

    /// <summary>
    /// Wraps an <see cref="IAsyncEnumerable{T}"/> of <see cref="LlmStreamEvent"/> and
    /// automatically logs each event through the provided <paramref name="logger"/>.
    /// Replaces manual <c>Logger.Log*</c> calls in per-event handlers.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="category">The log category (e.g., agent type name).</param>
    /// <param name="stream">The raw LLM stream to wrap.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>An async enumerable that yields the same events as <paramref name="stream"/>
    /// while logging each one.</returns>
    public static IAsyncEnumerable<LlmStreamEvent> LogLlmStream(
        this ILogger logger,
        string category,
        IAsyncEnumerable<LlmStreamEvent> stream,
        CancellationToken cancellationToken = default)
    {
        return LogLlmStreamInner(logger, category, stream, cancellationToken);
    }

    private static async IAsyncEnumerable<LlmStreamEvent> LogLlmStreamInner(
        ILogger logger,
        string category,
        IAsyncEnumerable<LlmStreamEvent> stream,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var evt in stream.WithCancellation(cancellationToken))
        {
            switch (evt)
            {
                case ReasoningDeltaEvent rde:
                    logger.LogReasoningDelta(category, rde.ReasoningDelta, rde.ReasoningDelta.Length, rde.TraceId);
                    break;
                case TextDeltaEvent tde:
                    logger.LogTextDelta(category, tde.ContentDelta, tde.ContentDelta.Length, tde.TraceId);
                    break;
                case ToolCallStartedEvent tcs:
                    logger.LogToolCallStarted(category, tcs.ToolCallId, tcs.FunctionName, tcs.TraceId);
                    break;
                case ToolCallArgumentsEvent tca:
                    logger.LogToolCallArguments(category, tca.ToolCallId, tca.ArgumentsDelta, tca.TraceId);
                    break;
                case ToolCallFinishedEvent tcf:
                    logger.LogToolCallFinished(category, tcf.ToolCallId, tcf.FunctionName, tcf.Arguments, tcf.TraceId);
                    break;
                case StreamCompletedEvent sce:
                    logger.LogStreamCompleted(category, sce.FinishReason, sce.Usage, sce.TraceId);
                    break;
            }
            yield return evt;
        }
    }
    
    // ── LLM stream event logging helpers ──

    /// <summary>
    /// Logs a reasoning/thinking content delta received from the LLM stream.
    /// </summary>
    public static void LogReasoningDelta(this ILogger logger, string category, string delta, int length, string? traceId = null)
    {
        var preview = length > 80 ? delta[..80] + "..." : delta;
        logger.LogTrace(category, $"Reasoning delta ({length} chars): {preview}", traceId);
    }

    /// <summary>
    /// Logs a text content delta received from the LLM stream.
    /// </summary>
    public static void LogTextDelta(this ILogger logger, string category, string delta, int length, string? traceId = null)
    {
        var preview = length > 80 ? delta[..80] + "..." : delta;
        logger.LogTrace(category, $"Text delta ({length} chars): {preview}", traceId);
    }

    /// <summary>
    /// Logs the start of a tool call from the LLM stream.
    /// </summary>
    public static void LogToolCallStarted(this ILogger logger, string category, string toolCallId, string functionName, string? traceId = null)
    {
        logger.LogTrace(category, $"Tool call started: toolCallId={toolCallId}, function={functionName}", traceId);
    }

    /// <summary>
    /// Logs incremental arguments received for an in-progress tool call.
    /// </summary>
    public static void LogToolCallArguments(this ILogger logger, string category, string toolCallId, string argumentsDelta, string? traceId = null)
    {
        logger.LogTrace(category, $"Tool call args: toolCallId={toolCallId}, deltaLength={argumentsDelta.Length}", traceId);
    }

    /// <summary>
    /// Logs the completion of a tool call with its full arguments.
    /// </summary>
    public static void LogToolCallFinished(this ILogger logger, string category, string toolCallId, string functionName, string fullArguments, string? traceId = null)
    {
        logger.LogTrace(category, $"Tool call finished: toolCallId={toolCallId}, function={functionName}, argsLength={fullArguments.Length}", traceId);
    }

    /// <summary>
    /// Logs the completion of an LLM stream with its finish reason and usage statistics.
    /// </summary>
    public static void LogStreamCompleted(this ILogger logger, string category, string? finishReason, LlmUsage? usage, string? traceId = null)
    {
        var usageStr = usage != null ? usage.ToString() : " (no usage info)";
        logger.LogTrace(category, $"Stream completed: finishReason={finishReason}{usageStr}", traceId);
    }
}
