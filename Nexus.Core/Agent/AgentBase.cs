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
using Nexus.Core.Logger;
using Nexus.Core.Tools;

namespace Nexus.Core.Agent;

/// <summary>
/// Abstract base class for agent implementations.
/// Provides shared utilities for:
/// <list type="bullet">
///   <item><description><see cref="ExecuteAsync"/> wrapper that collects <see cref="RunFinished{T}"/> / <see cref="RunError"/></description></item>
///   <item><description>Message list and state construction from conversation and state storage</description></item>
///   <item><description>LLM request building via <see cref="ModelConfig.ToLlmRequest"/></description></item>
///   <item><description>Context persistence via <see cref="IConversation"/> and <see cref="IStateStorage"/></description></item>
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
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>Diagnostic logger for agent operations.</summary>
    protected ILogger Logger { get; }

    /// <summary>
    /// Unified run store for per-run message, state, and checkpoint persistence.
    /// Supports run branching via parent-run chain and crash-recovery checkpoints.
    /// </summary>
    protected IRunStore RunStore { get; }

    protected IReadOnlyList<ToolCollection> ToolCollections { get; }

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
    /// Initializes a new instance of the <see cref="AgentBase{T}"/> with multiple tool collections.
    /// </summary>
    protected AgentBase(
        string id,
        string name,
        ILogger? logger,
        IReadOnlyList<ToolCollection>? toolCollections,
        ModelConfig? modelConfig,
        bool includeSystemPromptEachRequest,
        IRunStore? runStore = null)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Logger = logger ?? NullLogger.Instance;
        RunStore = runStore ?? new InMemoryRunStore();
        ToolCollections = toolCollections is { Count: > 0 } ? toolCollections : [new ToolCollection()];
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
        Logger.LogInfo(GetType().Name, $"Starting agent execution for thread '{threadId}' with run ID '{input.RunId}'. (runId={input.RunId})");

        try
        {
            Task<AgentResult<T>> resultTask;
            // Drive the stream to completion and get the result via the out parameter
            await foreach (var _ in StreamAsync(threadId, input, out resultTask, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            return await resultTask;
        }
        catch (OperationCanceledException)
        {
            Logger.LogError(GetType().Name, $"Agent execution was cancelled. (runId={input.RunId})");
            return new AgentResult<T>
            {
                Success = false,
                ErrorMessage = "Agent execution was cancelled."
            };
        }
        catch (Exception ex)
        {
            Logger.LogError(GetType().Name, $"Agent execution failed: {ex.Message}. (runId={input.RunId})");
            return new AgentResult<T>
            {
                Success = false,
                ErrorMessage = $"Agent execution failed: {ex.Message}"
            };
        }
    }

    /// <inheritdoc />
    public IAsyncEnumerable<IEvent> StreamAsync(
        string threadId,
        AgentRunInput input,
        out Task<AgentResult<T>> resultTask,
        CancellationToken cancellationToken = default)
    {
        var tcs = new TaskCompletionSource<AgentResult<T>>(TaskCreationOptions.RunContinuationsAsynchronously);
        resultTask = tcs.Task;
        return StreamAsyncInternal(threadId, input, tcs, cancellationToken);
    }

    private async IAsyncEnumerable<IEvent> StreamAsyncInternal(
        string threadId,
        AgentRunInput input,
        TaskCompletionSource<AgentResult<T>> tcs,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Generate a unique trace ID for correlating all log entries in this run
        var traceId = Guid.NewGuid().ToString("N")[..12];

        var runtime = new AgentRuntimeData
        {
            ThreadId = threadId,
            RunId = input.RunId,
            TraceId = traceId,
        };
    
        var loggedStream = Logger.LogAgentStream(
            GetType().Name,
            StreamAsyncCore(threadId, input, runtime, cancellationToken),
            runtime,
            cancellationToken);

        var completedNormally = false;
        try
        {
            await foreach (var evt in loggedStream)
            {
                cancellationToken.ThrowIfCancellationRequested();

                switch (evt)
                {
                    case RunFinished<T> finished:
                        var outcome = finished.Outcome;
                        var success = outcome is null || outcome.Type == "success";
                        tcs.TrySetResult(new AgentResult<T>
                        {
                            Result = finished.Result,
                            Success = success,
                            Outcome = outcome
                        });
                        break;
                    case RunError error:
                        tcs.TrySetResult(new AgentResult<T>
                        {
                            Success = false,
                            ErrorMessage = error.Message
                        });
                        break;
                }

                if (evt is RunFinished<T> or RunError && Config.EmitSnapshots)
                {
                    foreach (var e in YieldSnapshotEvents(runtime))
                        yield return e;
                }
                yield return evt;
            }

            completedNormally = true;
        }
        finally
        {
            // Ensure the TCS is always completed.
            // If already set (via RunFinished or RunError), TrySetResult is a no-op.
            if (!tcs.Task.IsCompleted)
            {
                var message = completedNormally
                    ? "Agent execution completed without a final result."
                    : "Agent execution failed unexpectedly.";
                tcs.TrySetResult(new AgentResult<T>
                {
                    Success = false,
                    ErrorMessage = message
                });
            }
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

    // ── Context loading ──

    /// <summary>
    /// Loads context for the current run using the run-store with run-chain
    /// context restoration logic:
    ///
    /// <list type="bullet">
    ///   <item><description>
    ///     If <c>input.RunId</c> exists and the run is <b>not finished</b> → resume:
    ///     restore state from snapshot + checkpoint, load aggregated messages.
    ///   </description></item>
    ///   <item><description>
    ///     If <c>input.RunId</c> does <b>not</b> exist and <c>input.ParentRunId</c>
    ///     is provided → new branch: load parent state, create new run with parent pointer.
    ///   </description></item>
    ///   <item><description>
    ///     If <c>input.RunId</c> does <b>not</b> exist and no parent → new root run.
    ///   </description></item>
    /// </list>
    /// </summary>
    protected async Task BuildContextAsync(
        string threadId,
        AgentRunInput input,
        AgentRuntimeData runtime,
        CancellationToken cancellationToken)
    {
        var existingRun = await RunStore.GetRunAsync(threadId, input.RunId);

        if (existingRun != null)
        {
            // ── Run exists → resume or retry ──
            if (existingRun.IsFinished)
            {
                Logger.LogAgentInfo(GetType().Name,
                    $"Run '{input.RunId}' is already finished. Starting a new run with the same ID will overwrite it.",
                    runtime);
                throw new InvalidOperationException(
                    $"Run '{input.RunId}' is already finished. Cannot resume or retry a finished run.");
            }
            
            runtime.CurrentRun = existingRun;

            Logger.LogAgentInfo(GetType().Name,
                $"Resuming unfinished run '{input.RunId}' (iteration checkpoint may apply)", runtime);

            // Run was not finished (interrupted or error) → restore checkpoint
            TryRestoreRunCheckpoint(runtime);
            
            Logger.LogAgentInfo(GetType().Name,
                $"Restored unfinished run '{input.RunId}' (iteration={runtime.Iteration})", runtime);

            // Load aggregated messages from the parent chain
            // Input messages are NOT re-added for restored runs to avoid duplication.
            var messages = await RunStore.GetAggregatedMessagesAsync(threadId, input.RunId);
            runtime.SetMessages(messages); // set the message list in runtime
        }
        else if (!string.IsNullOrEmpty(input.ParentRunId))
        {
            // ── New branch from parent run ──
            var parentRun = await RunStore.GetRunAsync(threadId, input.ParentRunId)
                             ?? throw new InvalidOperationException(
                                 $"Parent run '{input.ParentRunId}' not found.");

            // Create a new run record branching from the parent
            var newRun = new RunRecord
            {
                RunId = input.RunId,
                ParentRunId = input.ParentRunId,
                ThreadId = threadId,
                StateSnapshot = parentRun.StateSnapshot.Clone(),
                IsFinished = false,
            };
            runtime.CurrentRun = newRun;
            
            Logger.LogAgentInfo(GetType().Name,
                $"Creating new branch run '{input.RunId}' from parent '{input.ParentRunId}'", runtime);
            await RunStore.SaveRunAsync(newRun);
            Logger.LogAgentInfo(GetType().Name,
                $"Created new branch run '{input.RunId}' from parent '{input.ParentRunId}'", runtime);
           
            // Load aggregated messages from the parent chain
            var aggregatedMessages = await RunStore.GetAggregatedMessagesAsync(threadId, input.ParentRunId);
            runtime.SetMessages(aggregatedMessages); // set the message list in runtime
            
            // Add input messages for the new branch run after loading parent messages
            runtime.AddNewMessages(input.InputMessages);
        }
        else
        {
            // ── New root run ──
            var newRun = new RunRecord
            {
                RunId = input.RunId,
                ThreadId = threadId,
                StateSnapshot = new AgentRunSnapshot(),
                IsFinished = false,
            };
            runtime.CurrentRun = newRun;
            
            Logger.LogAgentInfo(GetType().Name,
                $"Creating new root run '{input.RunId}' in thread '{threadId}'", runtime);
            await RunStore.SaveRunAsync(newRun);
            Logger.LogAgentInfo(GetType().Name,
                $"Created new root run '{input.RunId}' in thread '{threadId}'", runtime);
            
            // Add input messages for the new root run
            runtime.AddNewMessages(input.InputMessages);
        }
    }

    // ── Context persistence ──

    /// <summary>
    /// Persists the current agent runtime data to the run store.
    /// Updates the checkpoint on the current run record with the current
    /// iteration count and token usage, then saves the entire run record.
    /// Messages are already stored on <see cref="AgentRuntimeData.CurrentRun"/>
    /// (via <see cref="AgentRuntimeData.AddNewMessage"/> / <see cref="AgentRuntimeData.AddNewMessages"/>).
    ///
    /// <para>The checkpoint stored on <see cref="RunRecord.Checkpoint"/> allows
    /// any agent type to be resumed from the saved iteration on retry after
    /// a crash or error.</para>
    /// </summary>
    protected async Task PersistContextAsync(
        string threadId,
        AgentRuntimeData runtime,
        CancellationToken cancellationToken)
    {
        if (runtime.CurrentRun == null)
        {
            Logger.LogAgentInfo(GetType().Name,
                "PersistContextAsync: No current run record. Skipping persistence.", runtime);
            return;
        }

        // Update the checkpoint with current iteration and token usage
        runtime.CurrentRun.Checkpoint = runtime.BuildCheckpoint();

        await RunStore.SaveRunAsync(runtime.CurrentRun);
    }

    // ═══════════════════════════════════════════════════════════
    // Run Checkpoint (restore runtime state for error recovery)
    // ═══════════════════════════════════════════════════════════

    /// <summary>
    /// Attempts to restore a previously saved run checkpoint from
    /// <see cref="RunRecord.Checkpoint"/>.
    /// On success, the runtime's iteration is set back by one so that
    /// <see cref="AgentRuntimeData.TryAdvanceIteration"/> will increment
    /// back to the saved iteration, allowing the agent loop to retry from
    /// the point of failure.
    /// Returns true if a checkpoint was found and restored.
    /// </summary>
    protected static bool TryRestoreRunCheckpoint(AgentRuntimeData runtime)
    {
        var checkpoint = runtime.CurrentRun?.Checkpoint;
        return runtime.Restore(checkpoint);
    }

    // ── LLM request building ──

    /// <summary>
    /// Builds an <see cref="LlmRequest"/> from the current message list and configuration.
    /// Aggregates tool definitions from all <see cref="ToolCollections"/> and injects
    /// collection descriptions into the system prompt.
    /// Delegates model-level settings to <see cref="ModelConfig.ToLlmRequest"/>.
    ///
    /// When <typeparamref name="T"/> is not <see cref="string"/>, automatically generates
    /// a JSON Schema from the type <typeparamref name="T"/> and configures the request
    /// for structured output (<see cref="ResponseFormatType.JsonSchema"/>). This enables
    /// LLM providers to produce output that strictly matches the expected JSON structure
    /// without any manual schema configuration.
    /// </summary>
    protected LlmRequest BuildLlmRequest(IReadOnlyList<IMessage> messages, bool isFirstRequest, string? traceId = null)
    {
        // ── Aggregate tool definitions from all collections ──
        var allDefs = new List<LlmToolDefinition>();
        var seenNames = new HashSet<string>();
        foreach (var collection in ToolCollections)
        {
            foreach (var def in collection.ToToolDefinitions())
            {
                if (!seenNames.Add(def.Name))
                {
                    Logger.LogWarning(GetType().Name, $"Duplicate tool name '{def.Name}' found in collection '{collection}'. Skipping this tool definition.");
                    continue;
                }
                allDefs.Add(def);
            }
        }
        var tools = allDefs.Count > 0 ? allDefs : null;

        // ── System prompt ──
        var systemPrompt = isFirstRequest || IncludeSystemPromptEachRequest
            ? Config.SystemPrompt
            : null;

        var modelConfig = ModelConfig ?? new ModelConfig();
        var request = modelConfig.ToLlmRequest(
            messages,
            tools,
            systemPrompt,
            traceId);

        // ── Auto-generate JSON schema for structured output ──
        // When T is a structured type (not string), automatically configure the request
        // to use JSON Schema response format, unless the user has explicitly set one.
        if (typeof(T) != typeof(string) && request.ResponseFormat == null)
        {
            var schema = JsonSchemaGenerator.GenerateResponseSchema(typeof(T));
            request = request with
            {
                ResponseFormat = ResponseFormatType.JsonSchema,
                JsonSchema = schema,
                JsonSchemaName = typeof(T).Name,
                JsonSchemaStrict = true
            };
        }

        return request;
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
    /// Creates a <see cref="RunFinished{T}"/> event with the given outcome type, result, and optional usage.
    /// </summary>
    protected static RunFinished<T> CreateRunFinished(
        string outcomeType, 
        T? result = default,
        LlmUsage? usage = null)
    {
        return new RunFinished<T>
        {
            Outcome = new RunOutcome { Type = outcomeType },
            Result = result,
            TotalUsage = usage
        };
    }

    /// <summary>
    /// Creates a <see cref="RunFinished{T}"/> event with interrupt outcome.
    /// </summary>
    protected static RunFinished<T> CreateRunFinished(
        string outcomeType,
        T? result,
        LlmUsage? usage,
        IReadOnlyList<Interrupt> interrupts)
    {
        return new RunFinished<T>
        {
            Outcome = new RunOutcome
            {
                Type = outcomeType,
                Interrupts = interrupts
            },
            Result = result,
            TotalUsage = usage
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
    /// Creates a <see cref="StepFinished"/> event for the given iteration and optional usage.
    /// </summary>
    protected static StepFinished CreateStepFinished(int iteration, LlmUsage? usage = null)
    {
        return new StepFinished
        {
            StepName = $"iteration_{iteration}",
            Metadata = new Dictionary<string, object> { { "iteration", iteration } },
            Usage = usage
        };
    }

    /// <summary>
    /// Creates a <see cref="RunError"/> event with the given message, optional code, and optional usage.
    /// </summary>
    protected static RunError CreateRunError(string message, string? code = null, LlmUsage? usage = null)
    {
        return new RunError
        {
            Message = message,
            Code = code,
            TotalUsage = usage
        };
    }

    // ── Event factory helpers (Stream message lifecycle) ──

    /// <summary>
    /// Creates a <see cref="TextMessageStart"/> event for the given message ID.
    /// </summary>
    protected static TextMessageStart CreateTextMessageStart(string messageId)
    {
        return new TextMessageStart { MessageId = messageId };
    }

    /// <summary>
    /// Creates a <see cref="TextMessageEnd"/> event for the given message ID.
    /// </summary>
    protected static TextMessageEnd CreateTextMessageEnd(string messageId)
    {
        return new TextMessageEnd { MessageId = messageId };
    }
    
    protected static TextMessageContent CreateTextMessageContent(string messageId, string delta)
    {
        return new TextMessageContent
        {
            MessageId = messageId,
            Delta = delta
        };
    }

    /// <summary>
    /// Creates a <see cref="ReasoningMessageStart"/> event for the given message ID.
    /// </summary>
    protected static ReasoningMessageStart CreateReasoningMessageStart(string messageId)
    {
        return new ReasoningMessageStart { MessageId = messageId };
    }

    protected static ReasoningMessageContent CreateReasoningMessageContent(string messageId, string delta)
    {
        return new ReasoningMessageContent
        {
            MessageId = messageId,
            Delta = delta
        };
    }

    /// <summary>
    /// Creates a <see cref="ReasoningMessageEnd"/> event for the given message ID.
    /// </summary>
    protected static ReasoningMessageEnd CreateReasoningMessageEnd(string messageId)
    {
        return new ReasoningMessageEnd { MessageId = messageId };
    }

    /// <summary>
    /// Creates a <see cref="ToolCallEnd"/> event for the given tool call ID.
    /// </summary>
    protected static ToolCallEnd CreateToolCallEnd(string toolCallId)
    {
        return new ToolCallEnd { ToolCallId = toolCallId };
    }

    /// <summary>
    /// Creates a <see cref="ToolCallStart"/> event for the given tool call.
    /// </summary>
    protected static ToolCallStart CreateToolCallStart(string toolCallId, string functionName)
    {
        return new ToolCallStart
        {
            ToolCallId = toolCallId,
            ToolCallName = functionName
        };
    }

    /// <summary>
    /// Creates a <see cref="ToolCallArgs"/> event with a chunk of argument data.
    /// </summary>
    protected static ToolCallArgs CreateToolCallArgs(string toolCallId, string delta)
    {
        return new ToolCallArgs
        {
            ToolCallId = toolCallId,
            Delta = delta
        };
    }

    /// <summary>
    /// Creates a <see cref="ToolCallResult"/> event representing the output of a tool execution.
    /// </summary>
    protected static ToolCallResult CreateToolCallResult(string toolCallId, string content, string? role = null)
    {
        return new ToolCallResult
        {
            MessageId = Guid.NewGuid().ToString("N"),
            ToolCallId = toolCallId,
            Content = content
        };
    }

    // ── Event factory helpers (State/Messages snapshot) ──

    /// <summary>
    /// Creates a <see cref="StateSnapshot"/> event with the current agent state.
    /// </summary>
    protected static StateSnapshot CreateStateSnapshot(
        AgentRuntimeData runtime
        )
    {
        return new StateSnapshot
        {
            Snapshot = new StateSnapshotPayload()
            {
                Iteration = runtime.Iteration,
                PendingInterrupts = runtime.StateSnapshot.PendingInterrupts,
                ActiveRunId = string.IsNullOrEmpty(runtime.RunId) ? null : runtime.RunId,
                ThreadId = runtime.ThreadId,
                TotalUsage = runtime.TotalUsage,
                Variables = runtime.StateSnapshot.GetAll(),
            }
        };
    }

    /// <summary>
    /// Creates a <see cref="MessagesSnapshot"/> event with the current conversation messages.
    /// </summary>
    protected static MessagesSnapshot CreateMessagesSnapshot(IReadOnlyList<IMessage> messages)
    {
        return new MessagesSnapshot
        {
            Messages = messages
        };
    }

    /// <summary>
    /// Yields both <see cref="StateSnapshot"/> and <see cref="MessagesSnapshot"/> events from
    /// the current <see cref="AgentRuntimeData"/>. Convenience helper for subclasses that need
    /// to emit both snapshots together (e.g., before an interrupt <see cref="RunFinished{T}"/>).
    /// </summary>
    protected static IEnumerable<IEvent> YieldSnapshotEvents(AgentRuntimeData runtime)
    {
        yield return CreateStateSnapshot(runtime);

        yield return CreateMessagesSnapshot(runtime.Messages);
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