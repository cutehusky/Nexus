using System;
using System.Collections.Generic;
using System.Linq;
using Nexus.Core.Agent.Context;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;

namespace Nexus.Core.Agent;

/// <summary>
/// Holds mutable runtime state for a single agent execution.
/// This class is a pure data store — it only stores data and provides
/// data manipulation operations. It does NOT create or expose event objects.
/// Event creation is the responsibility of <see cref="AgentBase{T}"/>.
///
/// <para>Message layering:</para>
/// <list type="bullet">
///   <item><see cref="_messages"/> — cached full conversation (parent chain + current run messages).
///   Used to build LLM requests. Set via <see cref="SetMessages"/> at load time.</item>
///   <item><see cref="CurrentRun"/>.<see cref="RunRecord.Messages"/> — messages generated
///   ONLY in this run. Persisted via <see cref="IRunStore"/>.</item>
///   <item><see cref="NewMessages"/> — delta tracking for persistence.</item>
/// </list>
/// </summary>
public class AgentRuntimeData
{
    // ── Private fields ──

    /// <summary>
    /// Cached full conversation: parent chain messages + current run messages.
    /// Set by <see cref="SetMessages"/> and appended to by <see cref="AddNewMessages"/> / <see cref="AddNewMessage"/>.
    /// Used to build LLM requests — this is NOT persisted directly.
    /// </summary>
    private readonly List<IMessage> _messages = [];

    private readonly List<(string Id, string Name, string Arguments, string MessageId)> _toolCallsInThisIteration = new(); 
    private readonly MessageBuilder _textMessage = new(); 
    private readonly MessageBuilder _reasoningMessage = new();
    
    // ── Read-only data access ──

    /// <summary>
    /// The working message list built from conversation history + new input + assistant/tool responses.
    /// This is the cached full conversation including parent chain messages.
    /// </summary>
    public IReadOnlyList<IMessage> Messages => _messages;

    /// <summary>
    /// Tool calls that have been fully collected for the current iteration.
    /// These are ready to be executed after the LLM stream completes.
    /// </summary>
    public IReadOnlyList<(string Id, string Name, string Arguments, string MessageId)> ToolCallsInThisIteration
        => _toolCallsInThisIteration;

    public LlmUsage? IterationUsage { get; private set; }
    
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
    public string ThreadId { get; init; } = null!;

    /// <summary>
    /// The run ID for this execution.
    /// </summary>
    public string RunId { get; init; } = null!;

    /// <summary>
    /// A unique trace identifier for correlating all log entries
    /// associated with this agent run across the system.
    /// </summary>
    public string? TraceId { get; set; }

    /// <summary>
    /// The state snapshot from the current run record.
    /// Delegates directly to <see cref="RunRecord.StateSnapshot"/>.
    /// </summary>
    public AgentRunSnapshot StateSnapshot =>
        CurrentRun?.StateSnapshot ?? throw new InvalidOperationException(
            "StateSnapshot is only available when CurrentRun is loaded.");

    /// <summary>
    /// The current run record loaded from <see cref="IRunStore"/>.
    /// Its <see cref="RunRecord.Messages"/> list contains ONLY messages
    /// generated in this run (not parent chain messages).
    /// </summary>
    public RunRecord? CurrentRun { get; set; }

    // ── Message operations ──

    public bool HasToolCallsInThisIteration => _toolCallsInThisIteration.Count > 0;
    
    /// <summary>
    /// Sets the cached message list (typically from parent-chain aggregation).
    /// These messages are NOT added to <see cref="CurrentRun"/> — they are the
    /// existing conversation history from parent runs.
    /// The new-message tracking is cleared since these are "known" history.
    /// </summary>
    public void SetMessages(IEnumerable<IMessage> messages)
    {
        _messages.Clear();
        _messages.AddRange(messages);
    }
    
    /// <summary>
    /// Adds messages to both the working cache AND the current run record.
    /// These are tracked as "new" for persistence.
    /// </summary>
    public void AddNewMessages(IEnumerable<IMessage> messages)
    {
        foreach (var msg in messages)
        {
            _messages.Add(msg);
            CurrentRun?.Messages.Add(msg);
        }
    }

    /// <summary>
    /// Adds a single message to both the working cache AND the current run record.
    /// This is the primary method for adding assistant responses, tool results, etc.
    /// </summary>
    public void AddNewMessage(IMessage message)
    {
        _messages.Add(message);
        CurrentRun?.Messages.Add(message);
    }

    // ── Tool call tracking ──

    /// <summary>
    /// Registers a completed tool call from the stream. Creates a new
    /// <see cref="AssistantMessage"/> to hold the tool call and records
    /// the message ID alongside the tool call tuple so that interrupt
    /// creation can access <c>AssistantMessageId</c> without searching
    /// the message list.
    /// </summary>
    public void RegisterToolCall(string toolCallId, string functionName, string arguments)
    {
        var messageId = Guid.NewGuid().ToString("N");
        _toolCallsInThisIteration.Add((toolCallId, functionName, arguments, messageId));
        
        var message = new AssistantMessage
        {
            Id = messageId,
            ToolCalls = [new LlmToolCall
            {
                Id = toolCallId,
                FunctionName = functionName,
                FunctionArguments = arguments
            }]
        };
        AddNewMessage(message);
    }
    
    public bool AcquireNewTextMessageBuilder(out string messageId)
    {
        if (!_textMessage.Ready)
        {
            messageId = _textMessage.StartNew();
            return true;
        }
        messageId = _textMessage.MessageId!;
        return false;
    }
    
    public bool AcquireNewReasoningMessageBuilder(out string messageId)
    {
        if (!_reasoningMessage.Ready)
        {
            messageId = _reasoningMessage.StartNew();
            return true;
        }
        messageId = _reasoningMessage.MessageId!;
        return false;
    }
    
    public void AppendTextDelta(string delta)
    {
        if (!_textMessage.Ready)
            throw new InvalidOperationException("Cannot append text delta before starting a new message. Call AcquireNewTextMessageBuilder() first.");
        _textMessage.Append(delta);
    }
    
    public void AppendReasoningDelta(string delta)
    {
        if (!_reasoningMessage.Ready)
            throw new InvalidOperationException("Cannot append reasoning delta before starting a new message. Call AcquireNewReasoningMessageBuilder() first.");
        _reasoningMessage.Append(delta);
    }

    // ── Flush operations ──

    /// <summary>
    /// Flushes buffered text content into an <see cref="AssistantTextMessage"/>.
    /// The message is added to the cache, new-message tracking, and current run.
    /// </summary>
    public string? FlushContentMessage()
    {
        var msgId = _textMessage.MessageId;
        if (_textMessage is { HasContent: true, MessageId: not null })
        {
            var message = new AssistantTextMessage
            {
                Id = _textMessage.MessageId,
                Content = _textMessage.Content
            };

            AddNewMessage(message);
        }
        _textMessage.Reset();
        return msgId;
    }

    /// <summary>
    /// Flushes buffered reasoning content into a <see cref="ReasoningMessage"/>.
    /// The message is added to the cache, new-message tracking, and current run.
    /// </summary>
    public string? FlushReasoningMessage()
    {
        var msgId = _reasoningMessage.MessageId;
        if (_reasoningMessage is { HasContent: true, MessageId: not null })
        {
            var message = new ReasoningMessage
            {
                Id = _reasoningMessage.MessageId,
                Content = _reasoningMessage.Content
            };

            AddNewMessage(message);
        }
        _reasoningMessage.Reset();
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
        
        Iteration++;
        return true;
    }
    
    /// <summary>
    /// Resets per-iteration state: clears builders, tool call lists, and message IDs.
    /// </summary>
    private void ResetIterationState()
    {
        _textMessage.Reset();
        _reasoningMessage.Reset();
        _toolCallsInThisIteration.Clear();
        IterationUsage = null;
    }

    // ── Usage tracking ──

    /// <summary>
    /// Adds usage from a completed stream to the running total.
    /// </summary>
    public void TrackUsage(LlmUsage? usage)
    {
        if (usage == null) return;
        IterationUsage = IterationUsage == null
            ? usage
            : IterationUsage + usage;
        TotalUsage = TotalUsage == null
            ? usage
            : TotalUsage + usage;
    }

    public void SetRunFinished()
    {
        CurrentRun?.IsFinished = true;
    }

    public virtual bool Restore(AgentCheckpoint? checkpoint)
    {
        if (checkpoint?.Iteration == null)
            return false;
        
        Iteration = checkpoint.Iteration.Value;
        TotalUsage = checkpoint.TotalUsage;

        return true;
    }

    /// <summary>
    /// Builds a checkpoint from the current runtime data.
    /// Override in derived classes to include additional state in the checkpoint.
    /// </summary>
    public virtual AgentCheckpoint BuildCheckpoint()
    {
        return new AgentCheckpoint
        {
            Iteration = Iteration,
            TotalUsage = TotalUsage,
        };
    }
}
