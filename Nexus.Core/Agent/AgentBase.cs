using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent.Context;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
using Nexus.Core.Tools;

namespace Nexus.Core.Agent;

/// <summary>
/// Abstract base class for agent implementations.
/// Provides shared utilities for:
/// <list type="bullet">
///   <item><description><see cref="ExecuteAsync"/> wrapper that collects <see cref="RunFinished{T}"/> / <see cref="RunError"/></description></item>
///   <item><description>Message list construction from conversation history</description></item>
///   <item><description>LLM request building via <see cref="ModelConfig.ToLlmRequest"/></description></item>
///   <item><description>Message persistence via <see cref="IConversation"/></description></item>
///   <item><description>Event factory helpers for lifecycle, text, reasoning, and tool call events</description></item>
///   <item><description>Stream flush helpers for text and reasoning content</description></item>
///   <item><description>JSON structural output deserialization via <see cref="TryGetOutput"/></description></item>
///   <item><description>Token usage tracking</description></item>
/// </list>
/// </summary>
/// <typeparam name="T">The structured output type for the agent's final result.</typeparam>
public abstract class AgentBase<T> : IAgent<T>
{
    // ── Configuration ──

    /// <summary>JSON serializer options used for structured output deserialization.</summary>
    protected static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>Diagnostic logger for agent operations.</summary>
    protected ILlmLogger Logger { get; }

    /// <summary>Conversation store for persisting/retrieving message history.</summary>
    protected IConversation ConversationStore { get; }

    /// <summary>The collection of registered tools.</summary>
    protected ToolCollection Tools { get; }

    /// <summary>Model configuration (temperature, max tokens, sampling, etc.).</summary>
    protected ModelConfig? ModelConfig { get; }

    /// <summary>Whether to include the system prompt in every LLM request.</summary>
    protected bool IncludeSystemPromptEachRequest { get; }

    // ── IAgent properties ──

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public abstract AgentConfig Config { get; }

    // ── Constructor ──

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentBase{T}"/>.
    /// </summary>
    protected AgentBase(
        string id,
        string name,
        ILlmLogger? logger,
        IConversation conversationStore,
        ToolCollection tools,
        ModelConfig? modelConfig,
        bool includeSystemPromptEachRequest)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Logger = logger ?? NullLlmLogger.Instance;
        ConversationStore = conversationStore ?? throw new ArgumentNullException(nameof(conversationStore));
        Tools = tools ?? new ToolCollection();
        ModelConfig = modelConfig;
        IncludeSystemPromptEachRequest = includeSystemPromptEachRequest;
    }

    // ── ExecuteAsync wrapper ──

    /// <inheritdoc />
    public async Task<AgentResult<T>> ExecuteAsync(
        string threadId,
        AgentRunInput input,
        CancellationToken cancellationToken = default)
    {
        Logger.LogInfo(GetType().Name, $"ExecuteAsync starting — threadId={threadId}, runId={input.RunId}");

        try
        {
            var output = default(T);
            string? errorMessage = null;
            var success = false;

            await foreach (var evt in StreamAsync(threadId, input, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                switch (evt)
                {
                    case RunFinished<T> finished:
                    {
                        success = finished.Outcome is null || finished.Outcome.Type == "success";
                        output = finished.Result;
                        break;
                    }
                    case RunError error:
                        success = false;
                        errorMessage = error.Message;
                        break;
                }
            }

            if (!success && errorMessage == null)
            {
                errorMessage = "Agent execution completed without a final result.";
            }

            Logger.LogInfo(GetType().Name, $"ExecuteAsync completed — success={success}");

            return new AgentResult<T>
            {
                Output = output,
                Success = success,
                ErrorMessage = errorMessage
            };
        }
        catch (OperationCanceledException)
        {
            Logger.LogInfo(GetType().Name, "ExecuteAsync cancelled");
            return new AgentResult<T>
            {
                Success = false,
                ErrorMessage = "Agent execution was cancelled."
            };
        }
        catch (Exception ex)
        {
            Logger.LogInfo(GetType().Name, $"ExecuteAsync failed: {ex.Message}");
            return new AgentResult<T>
            {
                Success = false,
                ErrorMessage = $"Agent execution failed: {ex.Message}"
            };
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<IEvent> StreamAsync(
        string threadId,
        AgentRunInput input,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var runtime = new AgentRuntimeData
        {
            ThreadId = threadId,
            RunId = input.RunId,
        };

        await foreach (var evt in StreamAsyncCore(threadId, input, runtime, cancellationToken))
        {
            yield return evt;
        }
    }

    /// <summary>
    /// Agent-specific streaming implementation.
    /// Subclasses implement the agent loop here.
    /// </summary>
    protected abstract IAsyncEnumerable<IEvent> StreamAsyncCore(
        string threadId,
        AgentRunInput input,
        AgentRuntimeData runtime,
        CancellationToken cancellationToken);

    // ── Message list building ──

    /// <summary>
    /// Builds the working message list by combining conversation history with new input messages.
    /// </summary>
    protected async Task<List<IMessage>> BuildMessageListAsync(
        string threadId,
        AgentRunInput input,
        CancellationToken cancellationToken)
    {
        var messages = new List<IMessage>();

        try
        {
            var history = await ConversationStore.GetMessagesAsync(threadId);
            messages.AddRange(history);
        }
        catch
        {
            // If conversation store fails, start fresh
        }

        foreach (var userMsg in input.InputMessages)
        {
            messages.Add(userMsg);
        }

        return messages;
    }

    // ── LLM request building ──

    /// <summary>
    /// Builds an <see cref="LlmRequest"/> from the current message list and configuration.
    /// Delegates model-level settings to <see cref="ModelConfig.ToLlmRequest"/>.
    /// </summary>
    protected LlmRequest BuildLlmRequest(IReadOnlyList<IMessage> messages, bool isFirstRequest)
    {
        var tools = Tools.Count > 0 ? Tools.ToToolDefinitions() : null;
        var systemPrompt = isFirstRequest || IncludeSystemPromptEachRequest
            ? Config.SystemPrompt
            : null;

        var modelConfig = ModelConfig ?? new LLM.ModelConfig();
        return modelConfig.ToLlmRequest(
            messages,
            tools,
            systemPrompt);
    }

    // ── Message persistence ──

    /// <summary>
    /// Persists only the newly-added messages from <see cref="AgentRuntimeData.NewMessages"/>
    /// to the conversation store. Clears the new-message tracking after success.
    /// Failures are non-fatal (logged but not thrown).
    /// </summary>
    protected async Task PersistMessagesAsync(
        string threadId,
        AgentRuntimeData runtime,
        CancellationToken cancellationToken)
    {
        if (runtime.NewMessages.Count == 0)
            return;

        try
        {
            await ConversationStore.AddMessagesAsync(threadId, runtime.NewMessages);
            runtime.ClearNewMessages();
        }
        catch
        {
            // Persistence failures are non-fatal
        }
    }

    // ── JSON output deserialization ──

    /// <summary>
    /// Attempts to convert the run result (typically a JSON string from the LLM)
    /// into the target type <typeparamref name="T"/>.
    /// When <c>T</c> is <see cref="string"/>, returns the content directly.
    /// For other types, deserializes from JSON.
    /// </summary>
    protected static bool TryGetOutput(object? result, out T? output)
    {
        switch (result)
        {
            case null:
                output = default;
                return false;

            case T typed:
                output = typed;
                return true;

            case string json when typeof(T) != typeof(string):
                try
                {
                    output = JsonSerializer.Deserialize<T>(json, JsonOptions);
                    return output is not null;
                }
                catch (JsonException)
                {
                    output = default;
                    return false;
                }

            default:
                output = default;
                return false;
        }
    }

    // ── Event factory helpers (Lifecycle) ──

    /// <summary>
    /// Creates a <see cref="RunStarted"/> event.
    /// </summary>
    protected static RunStarted CreateRunStarted(string threadId, AgentRunInput input)
    {
        return new RunStarted
        {
            ThreadId = threadId,
            RunId = input.RunId,
            ParentRunId = string.IsNullOrEmpty(input.ParentRunId) ? null : input.ParentRunId
        };
    }

    /// <summary>
    /// Creates a <see cref="RunFinished{T}"/> event with the given outcome type, result, and optional error.
    /// </summary>
    protected static RunFinished<T> CreateRunFinished(string outcomeType, T? result = default)
    {
        return new RunFinished<T>
        {
            Outcome = new RunOutcome { Type = outcomeType },
            Result = result
        };
    }

    /// <summary>
    /// Creates a <see cref="StepStarted"/> event for the given iteration.
    /// </summary>
    protected static StepStarted CreateStepStarted(int iteration)
    {
        return new StepStarted
        {
            StepName = $"iteration_{iteration}",
            Metadata = new Dictionary<string, object> { { "iteration", iteration } }
        };
    }

    /// <summary>
    /// Creates a <see cref="StepFinished"/> event for the given iteration.
    /// </summary>
    protected static StepFinished CreateStepFinished(int iteration)
    {
        return new StepFinished
        {
            StepName = $"iteration_{iteration}",
            Metadata = new Dictionary<string, object> { { "iteration", iteration } }
        };
    }

    /// <summary>
    /// Creates a <see cref="RunError"/> event with the given message and optional code.
    /// </summary>
    protected static RunError CreateRunError(string message, string? code = null)
    {
        return new RunError
        {
            Message = message,
            Code = code
        };
    }

    // ── Event factory helpers (Stream message lifecycle) ──

    /// <summary>
    /// Begins a reasoning message by assigning a new message ID via <see cref="MessageBuilder.StartNew"/>
    /// and returning a <see cref="ReasoningMessageStart"/> event.
    /// Returns null if a reasoning message is already active.
    /// </summary>
    protected ReasoningMessageStart? BeginReasoningMessage(AgentRuntimeData runtime)
    {
        if (runtime.ReasoningMessage.Ready)
            return null;

        var messageId = runtime.ReasoningMessage.StartNew();
        return new ReasoningMessageStart
        {
            MessageId = messageId,
        };
    }

    /// <summary>
    /// Begins a text message by assigning a new message ID via <see cref="MessageBuilder.StartNew"/>
    /// and returning a <see cref="TextMessageStart"/> event.
    /// Returns null if a text message is already active.
    /// </summary>
    protected TextMessageStart? BeginTextMessage(AgentRuntimeData runtime)
    {
        if (runtime.TextMessage.Ready)
            return null;

        var messageId = runtime.TextMessage.StartNew();
        return new TextMessageStart
        {
            MessageId = messageId,
        };
    }

    /// <summary>
    /// Appends a reasoning delta to the runtime's reasoning message builder and returns
    /// the corresponding <see cref="ReasoningMessageChunk"/> event.
    /// Requires a message to be started (call <see cref="BeginReasoningMessage"/> first).
    /// </summary>
    protected ReasoningMessageChunk AppendReasoningDelta(AgentRuntimeData runtime, string delta)
    {
        runtime.ReasoningMessage.Append(delta);
        return new ReasoningMessageChunk
        {
            MessageId = runtime.ReasoningMessage.MessageId!,
            Delta = delta
        };
    }

    /// <summary>
    /// Appends a text delta to the runtime's text message builder and returns
    /// the corresponding <see cref="TextMessageChunk"/> event.
    /// Requires a message to be started (call <see cref="BeginTextMessage"/> first).
    /// </summary>
    protected TextMessageChunk AppendTextDelta(AgentRuntimeData runtime, string delta)
    {
        runtime.TextMessage.Append(delta);
        return new TextMessageChunk
        {
            MessageId = runtime.TextMessage.MessageId!,
            Delta = delta
        };
    }

    /// <summary>
    /// Registers a completed tool call from the stream into the runtime data
    /// and returns a <see cref="ToolCallEnd"/> event.
    /// </summary>
    protected ToolCallEnd AddToolCall(AgentRuntimeData runtime, string toolCallId, string functionName, string arguments)
    {
        runtime.RegisterToolCall(toolCallId, functionName, arguments);
        return new ToolCallEnd
        {
            ToolCallId = toolCallId
        };
    }

    // ── Stream flush helpers ──

    /// <summary>
    /// Flushes buffered text content from the runtime's <see cref="MessageBuilder"/>
    /// into an <see cref="AssistantTextMessage"/> and yields a <see cref="TextMessageEnd"/> event.
    /// </summary>
    protected IEnumerable<IEvent> FlushTextContent(AgentRuntimeData runtime)
    {
        if (runtime.TextMessage.MessageId == null)
            yield break;

        var messageId = runtime.TextMessage.MessageId;
        runtime.FlushContentMessage();
        yield return new TextMessageEnd
        {
            MessageId = messageId,
        };
    }

    /// <summary>
    /// Flushes buffered reasoning content from the runtime's <see cref="MessageBuilder"/>
    /// into a <see cref="ReasoningMessage"/> and yields a <see cref="ReasoningMessageEnd"/> event.
    /// </summary>
    protected IEnumerable<IEvent> FlushReasoningContent(AgentRuntimeData runtime)
    {
        if (runtime.ReasoningMessage.MessageId == null)
            yield break;

        var messageId = runtime.ReasoningMessage.MessageId;
        runtime.FlushReasoningMessage();
        yield return new ReasoningMessageEnd
        {
            MessageId = messageId,
        };
    }

    // ── Final result extraction ──

    /// <summary>
    /// Finds the last <see cref="AssistantTextMessage"/> in the message list
    /// and attempts to deserialize its content to <typeparamref name="T"/>.
    /// </summary>
    protected static bool TryGetFinalResult(IReadOnlyList<IMessage> messages, out T? result)
    {
        for (var i = messages.Count - 1; i >= 0; i--)
        {
            if (messages[i] is AssistantTextMessage finalMsg)
            {
                return TryGetOutput(finalMsg.Content, out result);
            }
        }

        result = default;
        return false;
    }
}
