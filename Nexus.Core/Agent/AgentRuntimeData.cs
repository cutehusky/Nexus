using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;

namespace Nexus.Core.Agent;

/// <summary>
/// Holds mutable runtime state for a single agent execution.
/// Encapsulates the message list, stream builders, tool call tracking,
/// usage accumulation, and flush/finalize helpers.
/// </summary>
public class AgentRuntimeData
{
    /// <summary>
    /// The working message list built from conversation history + new input + assistant/tool responses.
    /// </summary>
    public List<IMessage> Messages { get; } = new();

    /// <summary>
    /// Tracks only newly-added messages (not history/input).
    /// Used by <see cref="PersistMessagesAsync"/> to persist only deltas.
    /// Cleared after each persist call.
    /// </summary>
    public List<IMessage> NewMessages { get; } = new();

    /// <summary>
    /// Accumulates text content deltas from the current LLM stream segment.
    /// </summary>
    public StringBuilder ContentBuilder { get; } = new();

    /// <summary>
    /// Accumulates reasoning/thinking content deltas from the current LLM stream segment.
    /// </summary>
    public StringBuilder ReasoningBuilder { get; } = new();

    /// <summary>
    /// The message ID of the currently-streaming assistant message (text or reasoning).
    /// null when no assistant message is active.
    /// </summary>
    public string? CurrentAssistantMessageId { get; set; }

    /// <summary>
    /// Tool calls accumulated during the current stream iteration, before they are
    /// flushed alongside text content. Once flushed, they move to <see cref="ToolCallsInThisIteration"/>.
    /// </summary>
    public List<(string Id, string Name, string Arguments)> NewToolCalls { get; } = new();

    /// <summary>
    /// Tool calls that have been fully collected for the current iteration.
    /// These are ready to be executed after the LLM stream completes.
    /// </summary>
    public List<(string Id, string Name, string Arguments)> ToolCallsInThisIteration { get; } = new();

    /// <summary>
    /// Accumulated token usage across all LLM calls in this run.
    /// </summary>
    public LlmUsage? TotalUsage { get; set; }

    /// <summary>
    /// The current iteration index in the agent loop.
    /// </summary>
    public int Iteration { get; set; }

    /// <summary>
    /// Maximum number of iterations allowed. Set before the loop begins.
    /// </summary>
    public int MaxIterations { get; set; }

    /// <summary>
    /// The conversation thread ID for this execution.
    /// </summary>
    public string? ThreadId { get; set; }

    /// <summary>
    /// The run ID for this execution.
    /// </summary>
    public string? RunId { get; set; }

    // ── State management ──

    /// <summary>
    /// Attempts to begin a new iteration.
    /// The first call always succeeds (Iteration = 0).
    /// Subsequent calls increment the counter and reset per-iteration state.
    /// Returns false when <see cref="Iteration"/> reaches <see cref="MaxIterations"/>.
    /// </summary>
    public bool TryAdvanceIteration()
    {
        if (Iteration >= MaxIterations)
            return false;

        if (Iteration > 0)
            ResetIterationState();

        // On first call, Iteration is already 0 — don't increment yet.
        // On subsequent calls, Iteration was incremented at the end of the
        // previous loop body, so the value is correct for the next iteration.
        return true;
    }

    /// <summary>
    /// Called at the end of each iteration to advance the counter.
    /// </summary>
    public void EndIteration()
    {
        Iteration++;
    }

    /// <summary>
    /// Resets per-iteration state: clears builders, tool call lists, and message ID.
    /// </summary>
    private void ResetIterationState()
    {
        ContentBuilder.Clear();
        ReasoningBuilder.Clear();
        CurrentAssistantMessageId = null;
        NewToolCalls.Clear();
        ToolCallsInThisIteration.Clear();
    }

    /// <summary>
    /// Adds usage from a completed stream to the running total.
    /// Creates a new <see cref="LlmUsage"/> instance with accumulated values.
    /// </summary>
    public void TrackUsage(LlmUsage? usage)
    {
        if (usage == null) return;

        TotalUsage = TotalUsage == null
            ? usage
            : TotalUsage + usage;
    }

    // ── Flush helpers ──

    // ── Message start helpers ──

    /// <summary>
    /// Ensures a reasoning message is active. If no reasoning message has been started,
    /// assigns a new <see cref="CurrentAssistantMessageId"/> and returns a
    /// <see cref="ReasoningMessageStart"/> event. Returns null if already active.
    /// </summary>
    public ReasoningMessageStart? BeginReasoningMessage()
    {
        if (ReasoningBuilder.Length > 0 && CurrentAssistantMessageId != null)
            return null;

        CurrentAssistantMessageId = Guid.NewGuid().ToString("N");
        return new ReasoningMessageStart()
        {
            MessageId = CurrentAssistantMessageId,
        };
    }

    /// <summary>
    /// Ensures a text message is active. If no text message has been started,
    /// assigns a new <see cref="CurrentAssistantMessageId"/> and returns a
    /// <see cref="TextMessageStart"/> event. Returns null if already active.
    /// </summary>
    public TextMessageStart? BeginTextMessage()
    {
        if (ContentBuilder.Length > 0 && CurrentAssistantMessageId != null)
            return null;

        CurrentAssistantMessageId = Guid.NewGuid().ToString("N");
        return new TextMessageStart
        {
            MessageId = CurrentAssistantMessageId,
        };
    }

    // ── Flush helpers ──

    // ── Message helpers ──

    /// <summary>
    /// Adds a message to both <see cref="Messages"/> and <see cref="NewMessages"/>.
    /// Use this instead of directly adding to <see cref="Messages"/> so that
    /// delta persistence works correctly.
    /// </summary>
    public void AddMessage(IMessage message)
    {
        Messages.Add(message);
        NewMessages.Add(message);
    }

    // ── Tool call helpers ──

    /// <summary>
    /// Registers a completed tool call from the stream.
    /// The call is added to <see cref="NewToolCalls"/> and will be moved to
    /// <see cref="ToolCallsInThisIteration"/> on the next flush or
    /// when <see cref="FinalizeToolCalls"/> is called.
    /// Returns a <see cref="ToolCallEnd"/> event for the caller to yield.
    /// </summary>
    public ToolCallEnd AddToolCall(string toolCallId, string functionName, string arguments)
    {
        NewToolCalls.Add((toolCallId, functionName, arguments));
        return new ToolCallEnd
        {
            ToolCallId = toolCallId
        };
    }

    // ── Append helpers ──

    /// <summary>
    /// Appends a reasoning delta and returns the corresponding <see cref="ReasoningMessageChunk"/> event.
    /// Requires <see cref="CurrentAssistantMessageId"/> to be set (call <see cref="BeginReasoningMessage"/> first).
    /// </summary>
    public ReasoningMessageChunk AppendReasoningDelta(string delta)
    {
        ReasoningBuilder.Append(delta);
        return new ReasoningMessageChunk
        {
            MessageId = CurrentAssistantMessageId!,
            Delta = delta
        };
    }

    /// <summary>
    /// Appends a text delta and returns the corresponding <see cref="TextMessageChunk"/> event.
    /// Requires <see cref="CurrentAssistantMessageId"/> to be set (call <see cref="BeginTextMessage"/> first).
    /// </summary>
    public TextMessageChunk AppendTextDelta(string delta)
    {
        ContentBuilder.Append(delta);
        return new TextMessageChunk()
        {
            MessageId = CurrentAssistantMessageId!,
            Delta = delta
        };
    }

    // ── Flush helpers ──

    /// <summary>
    /// Flushes buffered text content into an <see cref="AssistantTextMessage"/>,
    /// transfers accumulated tool calls to <see cref="ToolCallsInThisIteration"/>,
    /// and yields a <see cref="TextMessageEnd"/> event.
    /// </summary>
    public IEnumerable<IEvent> FlushTextContent()
    {
        if (ContentBuilder.Length <= 0 || CurrentAssistantMessageId == null)
            yield break;

        AddMessage(new AssistantTextMessage
        {
            Content = ContentBuilder.ToString(),
            ToolCalls = NewToolCalls.Select(tc => new LlmToolCall
            {
                Id = tc.Id,
                FunctionName = tc.Name,
                FunctionArguments = tc.Arguments
            }).ToList()
        });
        ContentBuilder.Clear();
        ToolCallsInThisIteration.AddRange(NewToolCalls);
        NewToolCalls.Clear();
        yield return new TextMessageEnd()
        {
            MessageId = CurrentAssistantMessageId,
        };
    }

    /// <summary>
    /// Flushes buffered reasoning content into a <see cref="ReasoningMessage"/>
    /// and yields a <see cref="ReasoningMessageEnd"/> event.
    /// </summary>
    public IEnumerable<IEvent> FlushReasoningContent()
    {
        if (ReasoningBuilder.Length <= 0 || CurrentAssistantMessageId == null)
            yield break;

        AddMessage(new ReasoningMessage
        {
            Content = ReasoningBuilder.ToString()
        });
        ReasoningBuilder.Clear();
        yield return new ReasoningMessageEnd()
        {
            MessageId = CurrentAssistantMessageId,
        };
    }

    /// <summary>
    /// Moves any remaining tool calls from <see cref="NewToolCalls"/>
    /// to <see cref="ToolCallsInThisIteration"/>.
    /// Handles the case where tool calls arrived without accompanying text content.
    /// </summary>
    public void FinalizeToolCalls()
    {
        if (NewToolCalls.Count > 0)
        {
            ToolCallsInThisIteration.AddRange(NewToolCalls);
            NewToolCalls.Clear();
        }
    }
}
