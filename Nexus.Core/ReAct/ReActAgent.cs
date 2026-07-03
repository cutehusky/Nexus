using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
using Nexus.Core.Tools;

namespace Nexus.Core.ReAct;

/// <summary>
/// Implements the ReAct (Reasoning + Acting) loop, the core execution engine for Nexus agents.
/// 
/// The ReAct loop iterates between:
/// 1. <b>Thought</b>: Sends conversation history + tool schemas to the LLM, which responds with
///    either a final text answer or one or more tool calls.
/// 2. <b>Action</b>: Executes the requested tool(s) with the provided arguments.
/// 3. <b>Observation</b>: Appends tool results back to the conversation as new messages.
/// 4. <b>Repeat</b>: Continues the loop until a final answer is produced or the maximum
///    number of iterations is reached.
///
/// Messages are persisted after each assistant response and each tool result,
/// ensuring conversation history survives crashes.
/// </summary>
/// <typeparam name="T">The structured JSON output type for the agent's final result.
/// When <c>T</c> is <see cref="string"/>, the LLM's final text answer is used directly.
/// For other types, the final answer is expected to be JSON and is deserialized into <c>T</c>.</typeparam>
public class ReActAgent<T> : IAgent<T>
{
    private readonly ReActConfig _config;
    private readonly ILlmLogger _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Initializes a new instance of the <see cref="ReActAgent{T}"/>.
    /// </summary>
    /// <param name="id">Unique identifier for this agent instance.</param>
    /// <param name="name">Human-readable name for this agent.</param>
    /// <param name="config">Configuration governing the agent's execution behavior.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="config"/> is null.</exception>
    public ReActAgent(string id, string name, ReActConfig config)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Name = name ?? throw new ArgumentNullException(nameof(name));
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _logger = config.Logger ?? NullLlmLogger.Instance;
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public AgentConfig Config => _config;

    /// <inheritdoc />
    public async Task<AgentResult<T>> ExecuteAsync(
        string threadId,
        AgentRunInput input,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInfo("ReActAgent", $"ExecuteAsync starting — threadId={threadId}, runId={input.RunId}");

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

            _logger.LogInfo("ReActAgent", $"ExecuteAsync completed — success={success}");

            return new AgentResult<T>
            {
                Output = output,
                Success = success,
                ErrorMessage = errorMessage
            };
        }
        catch (OperationCanceledException)
        {
            _logger.LogInfo("ReActAgent", "ExecuteAsync cancelled");
            return new AgentResult<T>
            {
                Success = false,
                ErrorMessage = "Agent execution was cancelled."
            };
        }
        catch (Exception ex)
        {
            _logger.LogInfo("ReActAgent", $"ExecuteAsync failed: {ex.Message}");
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
        _logger.LogInfo("ReActAgent", $"StreamAsync starting — threadId={threadId}, runId={input.RunId}");
        var messages = await BuildMessageListAsync(threadId, input, cancellationToken);

        // Emit RunStarted at the beginning
        _logger.LogAgentEvent("ReActAgent", "RunStarted", $"threadId={threadId}, runId={input.RunId}");
        yield return new RunStarted
        {
            ThreadId = threadId,
            RunId = input.RunId,
            ParentRunId = string.IsNullOrEmpty(input.ParentRunId) ? null : input.ParentRunId
        };

        for (int iteration = 0; iteration < _config.MaxIterations; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            _logger.LogAgentEvent("ReActAgent", "StepStarted", $"iteration={iteration}");
            yield return CreateStepStarted(iteration);

            var llmRequest = BuildLlmRequest(messages, iteration == 0);
            var toolCallsInThisIteration = new List<(string Id, string Name, string Arguments)>();

            string? currentAssistantMessageId = null;
            var contentBuilder = new StringBuilder();
            var reasoningBuilder = new StringBuilder();
            var newToolCalls = new List<(string Id, string Name, string Arguments)>();

            await foreach (var streamEvent in _config.LlmProvider.StreamAsync(llmRequest, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                switch (streamEvent)
                {
                    case ReasoningDeltaEvent reasoningEvent:
                        // If there's pending text content, flush it first (reasoning starts a new segment)
                        foreach (var evt in FlushTextContent(
                            contentBuilder, currentAssistantMessageId,
                            newToolCalls, toolCallsInThisIteration, messages))
                        {
                            yield return evt;
                        }

                        if (reasoningBuilder.Length == 0 || currentAssistantMessageId == null)
                        {
                            currentAssistantMessageId = Guid.NewGuid().ToString("N");
                            yield return new ReasoningMessageStart()
                            {
                                MessageId = currentAssistantMessageId,
                            };
                        }

                        _logger.LogReasoningDelta("ReActAgent", reasoningEvent.ReasoningDelta, reasoningEvent.ReasoningDelta.Length);
                        reasoningBuilder.Append(reasoningEvent.ReasoningDelta);
                        yield return new ReasoningMessageChunk
                        {
                            MessageId = currentAssistantMessageId,
                            Delta = reasoningEvent.ReasoningDelta
                        };
                        break;

                    case TextDeltaEvent textEvent:
                        // If there's pending reasoning content, flush it first (text starts a new segment)
                        foreach (var evt in FlushReasoningContent(
                            reasoningBuilder, currentAssistantMessageId, messages))
                        {
                            yield return evt;
                        }

                        if (contentBuilder.Length == 0 || currentAssistantMessageId == null)
                        {
                            currentAssistantMessageId = Guid.NewGuid().ToString("N");
                            yield return new TextMessageStart
                            {
                                MessageId = currentAssistantMessageId,
                            };
                        }
                        _logger.LogTextDelta("ReActAgent", textEvent.ContentDelta, textEvent.ContentDelta.Length);
                        contentBuilder.Append(textEvent.ContentDelta);
                        yield return new TextMessageChunk()
                        {
                            MessageId = currentAssistantMessageId,
                            Delta = textEvent.ContentDelta
                        };
                        break;

                    case ToolCallStartedEvent tcStarted:
                        _logger.LogToolCallStarted("ReActAgent", tcStarted.ToolCallId, tcStarted.FunctionName);
                        yield return new ToolCallStart
                        {
                            ToolCallId = tcStarted.ToolCallId,
                            ToolCallName = tcStarted.FunctionName
                        };
                        break;

                    case ToolCallArgumentsEvent tcArgs:
                        _logger.LogToolCallArguments("ReActAgent", tcArgs.ToolCallId, tcArgs.ArgumentsDelta);
                        yield return new ToolCallArgs
                        {
                            ToolCallId = tcArgs.ToolCallId,
                            Delta = tcArgs.ArgumentsDelta
                        };
                        break;

                    case ToolCallFinishedEvent tcFinished:
                        _logger.LogToolCallFinished("ReActAgent", tcFinished.ToolCallId, tcFinished.FunctionName, tcFinished.Arguments);
                        newToolCalls.Add((
                            tcFinished.ToolCallId,
                            tcFinished.FunctionName,
                            tcFinished.Arguments
                        ));
                        yield return new ToolCallEnd
                        {
                            ToolCallId = tcFinished.ToolCallId
                        };
                        break;

                    case StreamCompletedEvent completed:
                        _logger.LogStreamCompleted("ReActAgent", completed.FinishReason, completed.Usage);

                        // Flush any remaining text content
                        foreach (var evt in FlushTextContent(
                            contentBuilder, currentAssistantMessageId,
                            newToolCalls, toolCallsInThisIteration, messages))
                        {
                            yield return evt;
                        }

                        // Flush any remaining reasoning content
                        foreach (var evt in FlushReasoningContent(
                            reasoningBuilder, currentAssistantMessageId, messages))
                        {
                            yield return evt;
                        }
                        break;
                }
            }

            // Move any remaining tool calls that arrived without accompanying text content
            if (newToolCalls.Count > 0)
            {
                toolCallsInThisIteration.AddRange(newToolCalls);
                newToolCalls.Clear();
            }

            var hasToolCalls = toolCallsInThisIteration.Count > 0;
            // Persist after assistant message
            await PersistMessagesAsync(threadId, messages, cancellationToken);

            if (!hasToolCalls)
            {
                _logger.LogAgentEvent("ReActAgent", "StepFinished", $"iteration={iteration}, finalText=true");
                yield return CreateStepFinished(iteration);

                _logger.LogAgentEvent("ReActAgent", "RunFinished", "success — final answer produced");

                // Find the last AssistantTextMessage and convert its content to T
                for (var i = messages.Count - 1; i >= 0; i--)
                {
                    if (messages[i] is not AssistantTextMessage finalMsg)
                        continue;

                    if (TryGetOutput(finalMsg.Content, out var result))
                    {
                        yield return new RunFinished<T>
                        {
                            Outcome = new RunOutcome { Type = "success" },
                            Result = result
                        };
                    }
                    else
                    {
                        // Fallback: return the raw string as default(T) if deserialization fails
                        yield return new RunFinished<T>
                        {
                            Outcome = new RunOutcome { Type = "success" },
                            Result = result
                        };
                    }
                    yield break;
                }

                yield return new RunFinished<T>
                {
                    Outcome = new RunOutcome { Type = "success" },
                    Result = default
                };
                yield break;
            }

            foreach (var (toolCallId, funcName, funcArgs) in toolCallsInThisIteration)
            {
                var tool = _config.Tools.Get(funcName);
                ToolResult result;

                if (tool != null)
                {
                    try
                    {
                        _logger.LogAgentEvent("ReActAgent", "ToolExecution", $"tool={funcName}, toolCallId={toolCallId}");
                        result = await tool.ExecuteAsync(funcArgs, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogInfo("ReActAgent", $"Tool execution error for '{funcName}': {ex.Message}");
                        result = ToolResult.FromError($"Tool execution error: {ex.Message}");
                    }
                }
                else
                {
                    _logger.LogInfo("ReActAgent", $"Unknown tool: '{funcName}'");
                    result = ToolResult.FromError($"Unknown tool: '{funcName}'");
                }

                messages.Add(new ToolTextMessage
                {
                    ToolCallId = toolCallId,
                    Content = result.Content ?? result.ErrorMessage ?? ""
                });

                // Persist after each tool result
                await PersistMessagesAsync(threadId, messages, cancellationToken);

                _logger.LogAgentEvent("ReActAgent", "ToolCallResult", $"toolCallId={toolCallId}, resultLength={(result.Content ?? result.ErrorMessage ?? "").Length}");
                yield return new ToolCallResult
                {
                    MessageId = Guid.NewGuid().ToString("N"),
                    ToolCallId = toolCallId,
                    Content = result.Content ?? result.ErrorMessage ?? "",
                    Role = "tool"
                };
            }

            _logger.LogAgentEvent("ReActAgent", "StepFinished", $"iteration={iteration}, toolCalls={toolCallsInThisIteration.Count}");
            yield return CreateStepFinished(iteration);
        }

        // Fallback: max iterations reached without a final answer
        _logger.LogAgentEvent("ReActAgent", "RunFinished", "maxIterations — no final answer");
        yield return new RunFinished<T>
        {
            Outcome = new RunOutcome { Type = "success" }
        };

        await PersistMessagesAsync(threadId, messages, cancellationToken);
    }

    private static bool TryGetOutput(object? result, out T? output)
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

    /// <summary>
    /// Flushes buffered text content into an <see cref="AssistantTextMessage"/>,
    /// transfers accumulated tool calls to the iteration-level list, and yields
    /// a <see cref="TextMessageEnd"/> event.
    /// </summary>
    private static IEnumerable<IEvent> FlushTextContent(
        StringBuilder contentBuilder,
        string? currentAssistantMessageId,
        List<(string Id, string Name, string Arguments)> newToolCalls,
        List<(string Id, string Name, string Arguments)> toolCallsInThisIteration,
        List<IMessage> messages)
    {
        if (contentBuilder.Length <= 0 || currentAssistantMessageId == null)
            yield break;

        messages.Add(new AssistantTextMessage
        {
            Content = contentBuilder.ToString(),
            ToolCalls = newToolCalls.Select(tc => new LlmToolCall
            {
                Id = tc.Id,
                FunctionName = tc.Name,
                FunctionArguments = tc.Arguments
            }).ToList()
        });
        contentBuilder.Clear();
        toolCallsInThisIteration.AddRange(newToolCalls);
        newToolCalls.Clear();
        yield return new TextMessageEnd()
        {
            MessageId = currentAssistantMessageId,
        };
    }

    /// <summary>
    /// Flushes buffered reasoning content into a <see cref="ReasoningMessage"/>
    /// and yields a <see cref="ReasoningMessageEnd"/> event.
    /// </summary>
    private static IEnumerable<IEvent> FlushReasoningContent(
        StringBuilder reasoningBuilder,
        string? currentAssistantMessageId,
        List<IMessage> messages)
    {
        if (reasoningBuilder.Length <= 0 || currentAssistantMessageId == null)
            yield break;

        messages.Add(new ReasoningMessage
        {
            Content = reasoningBuilder.ToString()
        });
        reasoningBuilder.Clear();
        yield return new ReasoningMessageEnd()
        {
            MessageId = currentAssistantMessageId,
        };
    }

    /// <summary>
    /// Creates a <see cref="StepStarted"/> event for the given iteration.
    /// </summary>
    private static StepStarted CreateStepStarted(int iteration)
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
    private static StepFinished CreateStepFinished(int iteration)
    {
        return new StepFinished
        {
            StepName = $"iteration_{iteration}",
            Metadata = new Dictionary<string, object> { { "iteration", iteration } }
        };
    }

    /// <summary>
    /// Builds the working message list for this execution by combining
    /// existing conversation history with the new input messages.
    /// </summary>
    private async Task<List<IMessage>> BuildMessageListAsync(
        string threadId,
        AgentRunInput input,
        CancellationToken cancellationToken)
    {
        var messages = new List<IMessage>();

        try
        {
            var history = await _config.ConversationStore.GetMessagesAsync(threadId);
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

    /// <summary>
    /// Builds an <see cref="LlmRequest"/> from the current message list and configuration.
    /// Delegates model-level settings to <see cref="ModelConfig.ToLlmRequest"/>.
    /// </summary>
    private LlmRequest BuildLlmRequest(List<IMessage> messages, bool isFirstRequest)
    {
        var tools = _config.Tools.Count > 0 ? _config.Tools.ToToolDefinitions() : null;
        var systemPrompt = isFirstRequest || _config.IncludeSystemPromptEachRequest
            ? _config.SystemPrompt
            : null;

        var modelConfig = _config.ModelConfig ?? new ModelConfig();
        return modelConfig.ToLlmRequest(
            messages.AsReadOnly(),
            tools,
            systemPrompt);
    }

    private async Task PersistMessagesAsync(
        string threadId,
        IEnumerable<IMessage> messages,
        CancellationToken cancellationToken)
    {
        try
        {
            await _config.ConversationStore.AddMessagesAsync(threadId, messages);
        }
        catch
        {
            // Persistence failures are non-fatal
        }
    }
}
