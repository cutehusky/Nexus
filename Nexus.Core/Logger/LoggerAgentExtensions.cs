using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;

namespace Nexus.Core.Logger;

/// <summary>
/// Extension methods for <see cref="ILogger"/> providing structured logging
/// helpers for LLM streaming events, tool calls, and agent lifecycle events.
/// These methods are not part of the interface itself but are available to all
/// <see cref="ILogger"/> implementations through C# extension method resolution.
/// </summary>
public static class LoggerAgentExtensions
{
    // ── Agent stream logging wrapper ──

    /// <summary>
    /// Wraps an <see cref="IAsyncEnumerable{T}"/> of <see cref="IEvent"/> and
    /// automatically logs each agent lifecycle event through the provided <paramref name="logger"/>.
    /// Replaces the manual <c>Logger.LogAgentEvent()</c> call inside the <c>StreamAsyncCore</c>
    /// foreach loop in <see cref="AgentBase{T}"/>.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="category">The log category (e.g., agent type name).</param>
    /// <param name="stream">The raw agent event stream to wrap.</param>
    /// <param name="runtime">Runtime data used to enrich event details.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>An async enumerable that yields the same events as <paramref name="stream"/>
    /// while logging each one.</returns>
    public static IAsyncEnumerable<IEvent> LogAgentStream(
        this ILogger logger,
        string category,
        IAsyncEnumerable<IEvent> stream,
        AgentRuntimeData runtime,
        CancellationToken cancellationToken = default)
    {
        return LogAgentStreamInner(logger, category, stream, runtime, cancellationToken);
    }

    private static async IAsyncEnumerable<IEvent> LogAgentStreamInner(
        ILogger logger,
        string category,
        IAsyncEnumerable<IEvent> stream,
        AgentRuntimeData runtime,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var evt in stream.WithCancellation(cancellationToken))
        {
            logger.LogAgentEvent(category, evt, runtime);
            yield return evt;
        }
    }

    // ── Agent event logging ──

    /// <summary>
    /// Logs an agent lifecycle event from an <see cref="IEvent"/> instance,
    /// enriched with full <see cref="AgentRuntimeData"/> context.
    /// Extracts the event type, category, and relevant details automatically
    /// using pattern matching on known event types.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="category">The log category (e.g., agent type name).</param>
    /// <param name="evt">The event to log.</param>
    /// <param name="runtime">The runtime data for the agent (used to enrich details with thread/run/iteration info).</param>
    private static void LogAgentEvent(this ILogger logger, string category, IEvent evt, AgentRuntimeData runtime)
    {
        var details = BuildEventDetails(evt, runtime);
        logger.LogEvent(category, evt.Type, details, runtime.TraceId);
    }

    // ── Agent runtime-enriched raw logging ──

    /// <summary>
    /// Returns a runtime context prefix string from <see cref="AgentRuntimeData"/>.
    /// </summary>
    private static string BuildRuntimePrefix(AgentRuntimeData runtime)
    {
        return $"[thr={runtime.ThreadId}, run={runtime.RunId}, iter={runtime.Iteration}] ";
    }

    /// <summary>
    /// Logs an informational message enriched with <see cref="AgentRuntimeData"/> context.
    /// </summary>
    public static void LogAgentInfo(this ILogger logger, string category, string message, AgentRuntimeData runtime)
    {
        logger.LogInfo(category, BuildRuntimePrefix(runtime) + message, runtime.TraceId);
    }

    /// <summary>
    /// Logs a debug message enriched with <see cref="AgentRuntimeData"/> context.
    /// </summary>
    public static void LogAgentDebug(this ILogger logger, string category, string message, AgentRuntimeData runtime)
    {
        logger.LogDebug(category, BuildRuntimePrefix(runtime) + message, runtime.TraceId);
    }

    /// <summary>
    /// Logs a trace message enriched with <see cref="AgentRuntimeData"/> context.
    /// </summary>
    public static void LogAgentTrace(this ILogger logger, string category, string message, AgentRuntimeData runtime)
    {
        logger.LogTrace(category, BuildRuntimePrefix(runtime) + message, runtime.TraceId);
    }

    /// <summary>
    /// Logs a warning message enriched with <see cref="AgentRuntimeData"/> context.
    /// </summary>
    public static void LogAgentWarning(this ILogger logger, string category, string message, AgentRuntimeData runtime)
    {
        logger.LogWarning(category, BuildRuntimePrefix(runtime) + message, runtime.TraceId);
    }

    /// <summary>
    /// Logs an error message enriched with <see cref="AgentRuntimeData"/> context.
    /// </summary>
    public static void LogAgentError(this ILogger logger, string category, string message, AgentRuntimeData runtime, Exception? exception = null)
    {
        logger.LogError(category, BuildRuntimePrefix(runtime) + message, exception, runtime.TraceId);
    }

    /// <summary>
    /// Logs a critical message enriched with <see cref="AgentRuntimeData"/> context.
    /// </summary>
    public static void LogAgentCritical(this ILogger logger, string category, string message, AgentRuntimeData runtime, Exception? exception = null)
    {
        logger.LogCritical(category, BuildRuntimePrefix(runtime) + message, exception, runtime.TraceId);
    }
    
    // ── Event details builders ──

    /// <summary>
    /// Builds a human-readable details string from an <see cref="IEvent"/> instance
    /// using pattern matching on the known concrete event types.
    /// When <paramref name="runtime"/> is provided, enriches all event details
    /// with the current agent context (threadId, runId, iteration).
    /// </summary>
    private static string BuildEventDetails(IEvent evt, AgentRuntimeData? runtime)
    {
        var runtimePrefix = runtime != null
            ? $"[thr={runtime.ThreadId}, run={runtime.RunId}, iter={runtime.Iteration}] "
            : "";

        var specific = evt switch
        {
            RunStarted => "",
            RunError re                 => $"code={re.Code}, message={re.Message}",
            StepStarted ss              => $"stepName={ss.StepName}",
            StepFinished sf             => $"stepName={sf.StepName}",
            TextMessageStart tms        => $"messageId={tms.MessageId}",
            TextMessageContent tmc      => $"messageId={tmc.MessageId}, deltaLength={tmc.Delta?.Length ?? 0}",
            TextMessageEnd tme          => $"messageId={tme.MessageId}",
            TextMessageChunk tmc2       => $"messageId={tmc2.MessageId}, deltaLength={tmc2.Delta?.Length ?? 0}",
            ReasoningStart rrs          => $"messageId={rrs.MessageId}",
            ReasoningMessageStart rms   => $"messageId={rms.MessageId}",
            ReasoningMessageChunk rmc   => $"messageId={rmc.MessageId}, deltaLength={rmc.Delta?.Length ?? 0}",
            ReasoningMessageEnd rme     => $"messageId={rme.MessageId}",
            ReasoningEnd rre            => $"messageId={rre.MessageId}",
            ToolCallStart tcs           => $"toolCallId={tcs.ToolCallId}, function={tcs.ToolCallName}",
            ToolCallArgs tca            => $"toolCallId={tca.ToolCallId}, deltaLength={tca.Delta?.Length ?? 0}",
            ToolCallEnd tce             => $"toolCallId={tce.ToolCallId}",
            ToolCallResult tcr          => $"toolCallId={tcr.ToolCallId}, contentLength={tcr.Content?.Length ?? 0}",
            ToolCallChunk tcc           => $"toolCallId={tcc.ToolCallId}, function={tcc.ToolCallName}",
            StateSnapshot ss            => BuildStateSnapshotDetails(ss),
            _ when IsRunFinished(evt)   => BuildRunFinishedDetails(evt),
            _                           => $"id={evt.Id}"
        };

        return runtimePrefix + specific;
    }

    private static bool IsRunFinished(IEvent evt) => evt.Type == "run_finished";

    /// <summary>
    /// Extracts details from a <c>RunFinished<T></c> event via reflection,
    /// since the type is generic and cannot be pattern-matched directly.
    /// </summary>
    private static string BuildRunFinishedDetails(IEvent evt)
    {
        var outcomeProp = evt.GetType().GetProperty("Outcome");
        if (outcomeProp?.GetValue(evt) is RunOutcome outcome)
        {
            var interruptCount = outcome.Interrupts?.Count ?? 0;
            return $"outcome={outcome.Type}, interrupts={interruptCount}";
        }
        return "outcome=unknown";
    }

    private static string BuildStateSnapshotDetails(StateSnapshot ss)
    {
        var payload = ss.Snapshot;
        if (payload == null)
            return "snapshot=null";
        return $"threadId={payload.ThreadId}, iteration={payload.Iteration}, interrupts={payload.PendingInterrupts.Count}";
    }
}
