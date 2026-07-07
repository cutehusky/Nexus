using System.Collections.Generic;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.LLM;

namespace Nexus.Core.ReAct;
public partial class ReActAgent<T>
{
    // ── Event handlers ──

    private static IEnumerable<IEvent> HandleReasoningDeltaEvent(ReasoningDeltaEvent reasoningEvent, AgentRuntimeData runtime)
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
        yield return CreateReasoningMessageContent(
            currentMsgId,
            reasoningEvent.ReasoningDelta);
    }

    private static IEnumerable<IEvent> HandleTextDeltaEvent(TextDeltaEvent textEvent, AgentRuntimeData runtime)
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

    private static IEnumerable<IEvent> HandleToolCallFinishedEvent(ToolCallFinishedEvent tcFinished, AgentRuntimeData runtime)
    {
        runtime.RegisterToolCall(tcFinished.ToolCallId, tcFinished.FunctionName, tcFinished.Arguments);
        yield return CreateToolCallEnd(tcFinished.ToolCallId);
    }

    private static IEnumerable<IEvent> HandleStreamCompletedEvent(StreamCompletedEvent completed, AgentRuntimeData runtime)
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

    /// <summary>
    /// Dispatches an <see cref="LlmStreamEvent"/> to the appropriate handler based on its type.
    /// Eliminates the <c>switch</c> boilerplate from the main agent loop.
    /// </summary>
    private static IEnumerable<IEvent> HandleLlmStreamEvent(LlmStreamEvent streamEvent, AgentRuntimeData runtime)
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
}
