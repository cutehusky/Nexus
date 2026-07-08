using System.Collections.Generic;
using Nexus.Core.Agent.Event;
using Nexus.Core.LLM;

namespace Nexus.Core.ReAct;

/// <summary>
/// Shared utility that dispatches <see cref="LlmStreamEvent"/> subtypes to the appropriate
/// handler, producing <see cref="IEvent"/> instances. Extracted from
/// <see cref="ReActAgent{T}.HandleLlmStreamEvent"/> so that both <see cref="ReActAgent{T}"/>
/// and <see cref="PlanExecutor.PlanExecutorAgent{T}"/> can reuse the same logic without
/// duplicating the switch-dispatch boilerplate.
/// </summary>
public static class LlmEventDispatcher
{
    /// <summary>
    /// Dispatches an <see cref="LlmStreamEvent"/> to the appropriate handler based on its type.
    /// </summary>
    public static IEnumerable<IEvent> Dispatch(LlmStreamEvent streamEvent, ReActAgentRuntimeData runtime)
    {
        switch (streamEvent)
        {
            case ReasoningDeltaEvent reasoningEvent:
                foreach (var e in HandleReasoningDeltaEvent(reasoningEvent, runtime))
                    yield return e;
                break;

            case TextDeltaEvent textEvent:
                foreach (var e in HandleTextDeltaEvent(textEvent, runtime))
                    yield return e;
                break;

            case ToolCallStartedEvent tcStarted:
                foreach (var e in HandleToolCallStartedEvent(tcStarted))
                    yield return e;
                break;

            case ToolCallArgumentsEvent tcArgs:
                foreach (var e in HandleToolCallArgumentsEvent(tcArgs))
                    yield return e;
                break;

            case ToolCallFinishedEvent tcFinished:
                foreach (var e in HandleToolCallFinishedEvent(tcFinished, runtime))
                    yield return e;
                break;

            case StreamCompletedEvent completed:
                foreach (var e in HandleStreamCompletedEvent(completed, runtime))
                    yield return e;
                break;
        }
    }

    // ── Event handlers ──

    private static IEnumerable<IEvent> HandleReasoningDeltaEvent(ReasoningDeltaEvent reasoningEvent, ReActAgentRuntimeData runtime)
    {
        // If there's pending text content, flush it first (reasoning starts a new segment)
        var flushedContentMessageId = runtime.FlushContentMessage();
        if (flushedContentMessageId != null)
        {
            yield return CreateTextMessageEnd(flushedContentMessageId);
        }

        if (runtime.AcquireNewReasoningMessageBuilder(out var currentMsgId))
        {
            yield return CreateReasoningMessageStart(currentMsgId);
        }

        runtime.AppendReasoningDelta(reasoningEvent.ReasoningDelta);
        yield return CreateReasoningMessageContent(currentMsgId, reasoningEvent.ReasoningDelta);
    }

    private static IEnumerable<IEvent> HandleTextDeltaEvent(TextDeltaEvent textEvent, ReActAgentRuntimeData runtime)
    {
        // If there's pending reasoning content, flush it first (text starts a new segment)
        var flushedReasoningMessageId = runtime.FlushReasoningMessage();
        if (flushedReasoningMessageId != null)
        {
            yield return CreateReasoningMessageEnd(flushedReasoningMessageId);
        }

        if (runtime.AcquireNewTextMessageBuilder(out var currentMsgId))
        {
            yield return CreateTextMessageStart(currentMsgId);
        }
        runtime.AppendTextDelta(textEvent.ContentDelta);
        yield return CreateTextMessageContent(currentMsgId, textEvent.ContentDelta);
    }

    private static IEnumerable<IEvent> HandleToolCallStartedEvent(ToolCallStartedEvent tcStarted)
    {
        yield return CreateToolCallStart(tcStarted.ToolCallId, tcStarted.FunctionName);
    }

    private static IEnumerable<IEvent> HandleToolCallArgumentsEvent(ToolCallArgumentsEvent tcArgs)
    {
        yield return CreateToolCallArgs(tcArgs.ToolCallId, tcArgs.ArgumentsDelta);
    }

    private static IEnumerable<IEvent> HandleToolCallFinishedEvent(ToolCallFinishedEvent tcFinished, ReActAgentRuntimeData runtime)
    {
        runtime.RegisterToolCall(tcFinished.ToolCallId, tcFinished.FunctionName, tcFinished.Arguments);
        yield return CreateToolCallEnd(tcFinished.ToolCallId);
    }

    private static IEnumerable<IEvent> HandleStreamCompletedEvent(StreamCompletedEvent completed, ReActAgentRuntimeData runtime)
    {
        runtime.TrackUsage(completed.Usage);

        // Flush any remaining text content
        var flushedContentMessageId = runtime.FlushContentMessage();
        if (flushedContentMessageId != null)
        {
            yield return CreateTextMessageEnd(flushedContentMessageId);
        }

        // Flush any remaining reasoning content
        var flushedReasoningMessageId = runtime.FlushReasoningMessage();
        if (flushedReasoningMessageId != null)
        {
            yield return CreateReasoningMessageEnd(flushedReasoningMessageId);
        }
    }

    // ── Event factory helpers (mirroring AgentBase<T> static helpers) ──

    private static TextMessageStart CreateTextMessageStart(string messageId)
    {
        return new TextMessageStart { MessageId = messageId };
    }

    private static TextMessageEnd CreateTextMessageEnd(string messageId)
    {
        return new TextMessageEnd { MessageId = messageId };
    }

    private static TextMessageContent CreateTextMessageContent(string messageId, string delta)
    {
        return new TextMessageContent
        {
            MessageId = messageId,
            Delta = delta
        };
    }

    private static ReasoningMessageStart CreateReasoningMessageStart(string messageId)
    {
        return new ReasoningMessageStart { MessageId = messageId };
    }

    private static ReasoningMessageContent CreateReasoningMessageContent(string messageId, string delta)
    {
        return new ReasoningMessageContent
        {
            MessageId = messageId,
            Delta = delta
        };
    }

    private static ReasoningMessageEnd CreateReasoningMessageEnd(string messageId)
    {
        return new ReasoningMessageEnd { MessageId = messageId };
    }

    private static ToolCallStart CreateToolCallStart(string toolCallId, string functionName)
    {
        return new ToolCallStart
        {
            ToolCallId = toolCallId,
            ToolCallName = functionName
        };
    }

    private static ToolCallArgs CreateToolCallArgs(string toolCallId, string delta)
    {
        return new ToolCallArgs
        {
            ToolCallId = toolCallId,
            Delta = delta
        };
    }

    private static ToolCallEnd CreateToolCallEnd(string toolCallId)
    {
        return new ToolCallEnd { ToolCallId = toolCallId };
    }
}
