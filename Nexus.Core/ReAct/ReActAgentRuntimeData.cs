using System;
using System.Collections.Generic;
using System.Linq;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Context;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;

namespace Nexus.Core.ReAct;

/// <summary>
/// Extends <see cref="AgentRuntimeData"/> with ReAct-specific state:
/// tool call tracking, streaming message builders, and checkpoint recovery
/// for tool execution crash protection.
///
/// <para>Tool calls are tracked via <see cref="ToolCallsInThisIteration"/>.
/// Whether a tool call was registered from an interrupt resolution is inferred
/// from <see cref="PendingToolCall.MessageId"/>: if empty (<c>null</c> or <c>string.Empty</c>),
/// the tool call came from an interrupt resolution (uses <c>ExecuteAsyncAfterResolve</c>);
/// otherwise it came from the LLM stream (uses <c>ExecuteAsync</c>).</para>
///
/// <para>After each tool is executed, it is <b>popped</b> from the list via
/// <see cref="RemoveFirstToolCall"/>. The list always contains only the
/// tool calls that still need execution.</para>
/// </summary>
public class ReActAgentRuntimeData : AgentRuntimeData
{
    // ── Private fields ──

    private readonly List<PendingToolCall> _toolCallsInThisIteration = new();
    private readonly MessageBuilder _textMessage = new();
    private readonly MessageBuilder _reasoningMessage = new();

    /// <summary>
    /// Backup of checkpoint-restored tool calls that survives
    /// <see cref="ResetIterationState"/>. Populated by <see cref="Restore"/>
    /// and consumed by <see cref="TryRecoverPendingToolCalls"/> inside the
    /// agent loop, after the iteration advance has already cleared
    /// <see cref="_toolCallsInThisIteration"/>.
    /// </summary>
    private List<PendingToolCall>? _pendingToolCallBackup;

    // ── ReAct-specific public API ──

    /// <summary>
    /// Tool calls pending execution for the current iteration.
    /// <see cref="PendingToolCall.IsInterruptResolved"/> is inferred from
    /// <see cref="PendingToolCall.MessageId"/>: if empty, the tool call was
    /// registered from an interrupt resolution.
    /// After each tool is executed, it is removed via <see cref="RemoveFirstToolCall"/>.
    /// </summary>
    public IReadOnlyList<PendingToolCall> ToolCallsInThisIteration
        => _toolCallsInThisIteration;

    /// <summary>
    /// Whether any tool calls remain to be executed in this iteration.
    /// </summary>
    public bool HasToolCallsInThisIteration => _toolCallsInThisIteration.Count > 0;

    // ── Tool call management ──

    /// <summary>
    /// Registers a completed tool call from the LLM stream.
    /// Creates an <see cref="AssistantMessage"/> with the tool call info and
    /// adds it to the pending execution list with a non-empty <c>MessageId</c>
    /// (indicating it was NOT from an interrupt resolution).
    /// </summary>
    public void RegisterToolCall(string toolCallId, string functionName, string arguments)
    {
        var messageId = Guid.NewGuid().ToString("N");
        _toolCallsInThisIteration.Add(new PendingToolCall
        {
            Id = toolCallId,
            Name = functionName,
            Arguments = arguments,
            MessageId = messageId,
        });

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

    /// <summary>
    /// Registers a tool call from an interrupt resolution.
    /// Adds to the pending execution list with an empty <c>MessageId</c>
    /// (indicating it IS from an interrupt resolution), so the execution loop
    /// uses <c>ExecuteAsyncAfterResolve</c>.
    ///
    /// <b>Does NOT create an AssistantMessage</b> — the original tool call's
    /// AssistantMessage was already added during the initial LLM response.
    /// Adding another would duplicate the tool call in the message history.
    /// </summary>
    public void RegisterInterruptResolvedToolCall(string toolCallId, string functionName, string arguments)
    {
        // Use an empty messageId since no AssistantMessage is created.
        // The original AssistantMessage from the LLM response is already in messages.
        // Empty MessageId signals that this is an interrupt-resolved tool call.
        _toolCallsInThisIteration.Add(new PendingToolCall
        {
            Id = toolCallId,
            Name = functionName,
            Arguments = arguments,
            MessageId = "", // signals interrupt-resolved
        });
    }

    /// <summary>
    /// Removes and returns the first tool call from the pending list.
    /// </summary>
    public void RemoveFirstToolCall()
    {
        _toolCallsInThisIteration.RemoveAt(0);
    }

    /// <summary>
    /// Replaces the current tool call list with the provided items.
    /// </summary>
    private void SetToolCalls(IEnumerable<PendingToolCall> toolCalls)
    {
        _toolCallsInThisIteration.Clear();
        _toolCallsInThisIteration.AddRange(toolCalls);
    }

    /// <summary>
    /// Appends tool calls to the existing list.
    /// </summary>
    public void AppendToolCalls(IEnumerable<PendingToolCall> toolCalls)
    {
        _toolCallsInThisIteration.AddRange(toolCalls);
    }

    // ── Streaming message builders ──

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

    // ── Iteration state reset ──

    protected override void ResetIterationState()
    {
        base.ResetIterationState();
        _textMessage.Reset();
        _reasoningMessage.Reset();
        _toolCallsInThisIteration.Clear();
    }

    // ── Checkpoint ──

    public override void Restore(AgentCheckpoint checkpoint)
    {
        base.Restore(checkpoint);
        if (checkpoint is ReActCheckpoint reactCheckpoint &&
            reactCheckpoint.PendingToolCalls is { Count: > 0 })
        {
            // Save to a backup that survives ResetIterationState().
            // The backup is consumed by TryRecoverPendingToolCalls()
            // inside the agent loop, after TryAdvanceIteration().
            // We deliberately do NOT inject into _toolCallsInThisIteration
            // here — ResetIterationState() would clear them anyway.
            _pendingToolCallBackup = new List<PendingToolCall>(reactCheckpoint.PendingToolCalls);
        }
    }

    /// <summary>
    /// Recovers pending tool calls from the checkpoint backup after
    /// <see cref="ResetIterationState"/> cleared the runtime list.
    /// Called once per resume, inside the agent loop, right after
    /// <see cref="AgentRuntimeData.TryAdvanceIteration"/>.
    /// </summary>
    /// <returns>True if tool calls were recovered.</returns>
    public bool TryRecoverPendingToolCalls()
    {
        if (_pendingToolCallBackup is not { Count: > 0 }) 
            return false;

        SetToolCalls(_pendingToolCallBackup);
        _pendingToolCallBackup = null;
        return true;
    }

    public override AgentCheckpoint BuildCheckpoint()
    {
        return new ReActCheckpoint
        {
            Iteration = Iteration,
            TotalUsage = TotalUsage,
            PendingToolCalls = _toolCallsInThisIteration.ToList(),
        };
    }

    private sealed class ReActCheckpoint : AgentCheckpoint
    {
        public List<PendingToolCall>? PendingToolCalls { get; init; }
    }
}
