using System;
using System.Collections.Generic;
using System.Linq;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;

namespace Nexus.Core.Agent;

/// <summary>
/// Holds mutable runtime state for a single agent execution.
/// This class is a pure data store — it only stores data and provides
/// data manipulation operations. It does NOT create or expose event objects.
/// Event creation is the responsibility of <see cref="AgentBase{T}"/>.
/// </summary>
public class AgentRuntimeData
{
    // ── Private fields ──

    private readonly List<IMessage> _messages = new();
    private readonly List<IMessage> _newMessages = new();
    private readonly List<(string Id, string Name, string Arguments)> _toolCallsInThisIteration = new();

    // ── Read-only data access ──

    /// <summary>
    /// The working message list built from conversation history + new input + assistant/tool responses.
    /// </summary>
    public IReadOnlyList<IMessage> Messages => _messages;

    /// <summary>
    /// Tracks only newly-added messages (not history/input).
    /// Used by persistence logic to persist only deltas.
    /// Cleared after each persist call.
    /// </summary>
    public IReadOnlyList<IMessage> NewMessages => _newMessages;

    /// <summary>
    /// Builder for the currently streaming text content segment.
    /// </summary>
    public MessageBuilder TextMessage { get; } = new();

    /// <summary>
    /// Builder for the currently streaming reasoning content segment.
    /// </summary>
    public MessageBuilder ReasoningMessage { get; } = new();

    /// <summary>
    /// Tool calls that have been fully collected for the current iteration.
    /// These are ready to be executed after the LLM stream completes.
    /// </summary>
    public IReadOnlyList<(string Id, string Name, string Arguments)> ToolCallsInThisIteration
        => _toolCallsInThisIteration;

    /// <summary>
    /// Accumulated token usage across all LLM calls in this run.
    /// </summary>
    public LlmUsage? TotalUsage { get; private set; }

    /// <summary>
    /// The current iteration index in the agent loop.
    /// </summary>
    public int Iteration { get; private set; }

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

    // ── Message operations ──

    public bool HasToolCallsInThisIteration => _toolCallsInThisIteration.Count > 0;
    
    /// <summary>
    /// Adds a range of messages to both the working list and the new-message tracking list.
    /// </summary>
    public void AddMessages(IEnumerable<IMessage> messages)
    {
        foreach (var msg in messages)
        {
            _messages.Add(msg);
            _newMessages.Add(msg);
        }
    }

    /// <summary>
    /// Adds a message to both the working list and the new-message tracking list.
    /// Use this instead of directly adding to <see cref="Messages"/> so that
    /// delta persistence works correctly.
    /// </summary>
    public void AddMessage(IMessage message)
    {
        _messages.Add(message);
        _newMessages.Add(message);
    }

    /// <summary>
    /// Clears the new-message tracking list after persistence.
    /// </summary>
    public void ClearNewMessages()
    {
        _newMessages.Clear();
    }

    // ── Tool call tracking ──

    /// <summary>
    /// Registers a completed tool call from the stream.
    /// </summary>
    public void RegisterToolCall(string toolCallId, string functionName, string arguments)
    {
        _toolCallsInThisIteration.Add((toolCallId, functionName, arguments));
        
        var message = new AssistantMessage
        {
            ToolCalls = [new LlmToolCall
            {
                Id = toolCallId,
                FunctionName = functionName,
                FunctionArguments = arguments
            }]
        };
        AddMessage(message);
    }

    // ── Flush operations (data only, no events) ──

    /// <summary>
    /// Flushes buffered text content into an <see cref="AssistantTextMessage"/>.
    /// The message is added to both <see cref="Messages"/> and <see cref="NewMessages"/>.
    /// </summary>
    public string? FlushContentMessage()
    {
        var msgId = TextMessage.MessageId;
        if (TextMessage is { HasContent: true, MessageId: not null })
        {
            var message = new AssistantTextMessage
            {
                Id = TextMessage.MessageId,
                Content = TextMessage.Content
            };

            AddMessage(message);
        }
        TextMessage.Reset();
        return msgId;
    }

    /// <summary>
    /// Flushes buffered reasoning content into a <see cref="ReasoningMessage"/>.
    /// The message is added to both <see cref="Messages"/> and <see cref="NewMessages"/>.
    /// Returns the created message, or null if there is nothing to flush.
    /// </summary>
    public string? FlushReasoningMessage()
    {
        var msgId = ReasoningMessage.MessageId;
        if (ReasoningMessage is { HasContent: true, MessageId: not null })
        {
            var message = new ReasoningMessage
            {
                Id = ReasoningMessage.MessageId,
                Content = ReasoningMessage.Content
            };

            AddMessage(message);
        }
        ReasoningMessage.Reset();
        return msgId;
    }

    // ── Iteration management ──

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
    /// Resets per-iteration state: clears builders, tool call lists, and message IDs.
    /// </summary>
    private void ResetIterationState()
    {
        TextMessage.Reset();
        ReasoningMessage.Reset();
        _toolCallsInThisIteration.Clear();
    }

    // ── Usage tracking ──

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
}
