using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
using OpenAI;
using OpenAI.Chat;
using System.ClientModel; // For ApiKeyCredential

namespace Nexus.OpenAI;

/// <summary>
/// OpenAI implementation of the <see cref="ILlmProvider"/> interface.
/// Uses the official OpenAI SDK (v2) to communicate with OpenAI's API.
/// Supports both standard completions and streaming, including tool/function calling.
/// Tool calls are streamed incrementally: Started → ArgumentsDelta* → Finished.
/// </summary>
public class OpenAiLlmProvider : ILlmProvider
{
    private readonly OpenAIClient _client;
    private readonly string _defaultModel;
    private readonly ILlmLogger _logger;

    /// <inheritdoc />
    public string ProviderName => "OpenAI";

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenAiLlmProvider"/> class.
    /// </summary>
    /// <param name="apiKey">The OpenAI API key.</param>
    /// <param name="defaultModel">The default model to use (e.g., "gpt-4o", "gpt-4o-mini").</param>
    /// <param name="options">Optional client configuration.</param>
    /// <param name="logger">Optional diagnostic logger.</param>
    public OpenAiLlmProvider(
        string apiKey,
        string defaultModel = "gpt-4o",
        OpenAIClientOptions? options = null,
        ILlmLogger? logger = null)
    {
        _defaultModel = defaultModel;
        _logger = logger ?? NullLlmLogger.Instance;
        var credential = new ApiKeyCredential(apiKey);
        _client = new OpenAIClient(credential, options);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenAiLlmProvider"/> class with a custom endpoint.
    /// </summary>
    /// <param name="apiKey">The API key.</param>
    /// <param name="endpoint">Custom API endpoint (e.g., for Azure OpenAI or self-hosted).</param>
    /// <param name="defaultModel">The default model to use.</param>
    /// <param name="logger">Optional diagnostic logger.</param>
    public OpenAiLlmProvider(
        string apiKey,
        Uri endpoint,
        string defaultModel = "gpt-4o",
        ILlmLogger? logger = null)
    {
        _defaultModel = defaultModel;
        _logger = logger ?? NullLlmLogger.Instance;
        var credential = new ApiKeyCredential(apiKey);
        var options = new OpenAIClientOptions { Endpoint = endpoint };
        _client = new OpenAIClient(credential, options);
    }

    /// <summary>
    /// Gets the <see cref="ChatClient"/> for the specified model, falling back to the default.
    /// </summary>
    private ChatClient GetChatClient(LlmRequest request)
    {
        var model = request.Model ?? _defaultModel;
        return _client.GetChatClient(model);
    }

    /// <inheritdoc />
    public async Task<LlmResponse> CompleteAsync(
        LlmRequest request,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInfo("OpenAI", "CompleteAsync starting");
        var messages = MapMessages(request);
        var options = BuildOptions(request);
        var chatClient = GetChatClient(request);

        var response = await chatClient.CompleteChatAsync(messages, options, cancellationToken);
        var chatCompletion = response.Value;

        _logger.LogInfo("OpenAI", $"CompleteAsync finished. FinishReason={chatCompletion.FinishReason}, ToolCalls={chatCompletion.ToolCalls?.Count ?? 0}");
        return MapResponse(chatCompletion);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<LlmStreamEvent> StreamAsync(
        LlmRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        _logger.LogInfo("OpenAI", "StreamAsync starting");
        var messages = MapMessages(request);
        var options = BuildOptions(request);
        var chatClient = GetChatClient(request);

        var index = 0;
        var streamedToolCalls = new Dictionary<int, (string Id, string Name, System.Text.StringBuilder ArgsBuilder)>();

        await foreach (var update in chatClient.CompleteChatStreamingAsync(messages, options, cancellationToken))
        {
            // Process reasoning/thinking content (e.g. DeepSeek-R1, Qwen-2.5-Max)
            // Uses the SDK's Patch property to extract "reasoning_content" from the raw delta JSON.
#pragma warning disable SCME0001 // Patch is experimental
            if (update.Patch.TryGetValue("$.choices[0].delta.reasoning_content"u8, out string? reasoningChunk)
                && !string.IsNullOrEmpty(reasoningChunk))
#pragma warning restore SCME0001
            {
                _logger.LogReasoningDelta("OpenAI", reasoningChunk, reasoningChunk.Length);
                yield return new ReasoningDeltaEvent
                {
                    ReasoningDelta = reasoningChunk,
                    Index = index++
                };
            }

            // Process content updates
            if (update.ContentUpdate?.Count > 0)
            {
                foreach (var part in update.ContentUpdate)
                {
                    if (!string.IsNullOrEmpty(part.Text))
                    {
                        _logger.LogTextDelta("OpenAI", part.Text, part.Text.Length);
                        yield return new TextDeltaEvent
                        {
                            ContentDelta = part.Text,
                            Index = index++
                        };
                    }
                }
            }

            // Process tool call updates — emit incremental events
            if (update.ToolCallUpdates?.Count > 0)
            {
                foreach (var toolCallUpdate in update.ToolCallUpdates)
                {
                    var toolCallIndex = toolCallUpdate.Index;

                    if (!streamedToolCalls.ContainsKey(toolCallIndex))
                    {
                        // First sighting: emit ToolCallStarted
                        streamedToolCalls[toolCallIndex] = (
                            toolCallUpdate.ToolCallId ?? string.Empty,
                            toolCallUpdate.FunctionName ?? string.Empty,
                            new System.Text.StringBuilder()
                        );

                        _logger.LogToolCallStarted(
                            "OpenAI",
                            toolCallUpdate.ToolCallId ?? string.Empty,
                            toolCallUpdate.FunctionName ?? string.Empty);

                        yield return new ToolCallStartedEvent
                        {
                            ToolCallId = toolCallUpdate.ToolCallId ?? string.Empty,
                            FunctionName = toolCallUpdate.FunctionName ?? string.Empty,
                            Index = index++
                        };
                    }

                    if (toolCallUpdate.FunctionArgumentsUpdate != null)
                    {
                        var argsDelta = toolCallUpdate.FunctionArgumentsUpdate.ToString();
                        var existing = streamedToolCalls[toolCallIndex];
                        existing.ArgsBuilder.Append(argsDelta);

                        // Store back the updated tuple
                        streamedToolCalls[toolCallIndex] = existing;

                        _logger.LogToolCallArguments("OpenAI", existing.Id, argsDelta);
                        yield return new ToolCallArgumentsEvent
                        {
                            ToolCallId = existing.Id,
                            ArgumentsDelta = argsDelta,
                            Index = index++
                        };
                    }
                }
            }

            // Check for finish reason (last chunk)
            if (update.FinishReason.HasValue)
            {
                var finishReason = MapFinishReason(update.FinishReason.Value);

                // Emit ToolCallFinished for each completed tool call
                foreach (var (toolCallIndex, toolCall) in streamedToolCalls)
                {
                    if (!string.IsNullOrEmpty(toolCall.Name))
                    {
                        _logger.LogToolCallFinished("OpenAI", toolCall.Id, toolCall.Name, toolCall.ArgsBuilder.ToString());
                        yield return new ToolCallFinishedEvent
                        {
                            ToolCallId = toolCall.Id,
                            FunctionName = toolCall.Name,
                            Arguments = toolCall.ArgsBuilder.ToString(),
                            Index = index++
                        };
                    }
                }

                LlmUsage? usage = null;
                if (update.Usage != null)
                {
                    usage = new LlmUsage
                    {
                        InputTokens = (int)update.Usage.InputTokenCount,
                        OutputTokens = (int)update.Usage.OutputTokenCount,
                    };
                }

                _logger.LogStreamCompleted("OpenAI", finishReason, usage);
                yield return new StreamCompletedEvent
                {
                    FinishReason = finishReason,
                    Usage = usage,
                    SystemFingerprint = update.SystemFingerprint,
                    Index = index++
                };
            }
        }

        _logger.LogInfo("OpenAI", "StreamAsync completed");
    }

    /// <summary>
    /// Maps the Nexus Core <see cref="IMessage"/> list to OpenAI <see cref="ChatMessage"/> list.
    /// </summary>
    private static List<ChatMessage> MapMessages(LlmRequest request)
    {
        var messages = new List<ChatMessage>();

        // If system prompt is provided, use it; otherwise extract from messages
        if (!string.IsNullOrEmpty(request.SystemPrompt))
        {
            messages.Add(ChatMessage.CreateSystemMessage(request.SystemPrompt));
        }

        foreach (var message in request.Messages)
        {
            switch (message.Role)
            {
                case MessageRole.System:
                {
                    if (message is ITextMessage textMsg)
                    {
                        // Only add if we didn't already add a system prompt
                        if (string.IsNullOrEmpty(request.SystemPrompt))
                        {
                            messages.Add(ChatMessage.CreateSystemMessage(textMsg.Content));
                        }
                    }

                    break;
                }

                case MessageRole.User:
                {
                    if (message is ITextMessage textMsg)
                    {
                        messages.Add(ChatMessage.CreateUserMessage(textMsg.Content));
                    }

                    break;
                }

                case MessageRole.Assistant:
                {
                    if (message is AssistantTextMessage assistantMsg)
                    {
                        var hasToolCalls = assistantMsg.ToolCalls is { Count: > 0 };

                        if (hasToolCalls)
                        {
                            var toolCalls = assistantMsg.ToolCalls!
                                .Select(tc => ChatToolCall.CreateFunctionToolCall(
                                    tc.Id,
                                    tc.FunctionName,
                                    BinaryData.FromString(tc.FunctionArguments ?? "{}")))
                                .ToArray();

                            // Note: OpenAI SDK v2.12 doesn't have a combined content+toolCalls factory method.
                            // When tool calls are present, we send them via the toolCalls-only overload.
                            // The content text (if any) is embedded in the assistant message model and will
                            // be preserved in the conversation history for the next request.
                            messages.Add(ChatMessage.CreateAssistantMessage(toolCalls));
                        }
                        else if (!string.IsNullOrEmpty(assistantMsg.Content))
                        {
                            messages.Add(ChatMessage.CreateAssistantMessage(assistantMsg.Content));
                        }
                    }

                    break;
                }

                case MessageRole.Tool:
                {
                    if (message is ToolMessage toolMsg
                        && toolMsg is ITextMessage textMsg)
                    {
                        messages.Add(ChatMessage.CreateToolMessage(
                            toolMsg.ToolCallId,
                            textMsg.Content));

                        break;
                    }

                    // Fallback: if ToolMessage without ITextMessage, use empty content
                    if (message is ToolMessage fallbackTool)
                    {
                        messages.Add(ChatMessage.CreateToolMessage(
                            fallbackTool.ToolCallId,
                            string.Empty));
                    }

                    break;
                }
            }
        }

        return messages;
    }

    /// <summary>
    /// Builds the <see cref="ChatCompletionOptions"/> from the <see cref="LlmRequest"/>.
    /// Maps all standard Nexus configuration fields to OpenAI SDK equivalents.
    /// </summary>
    private ChatCompletionOptions BuildOptions(LlmRequest request)
    {
        var options = new ChatCompletionOptions
        {
            MaxOutputTokenCount = request.MaxTokens,
            Temperature = (float)request.Temperature,
        };

        // ── Sampling ──
        if (request.TopP.HasValue)
            options.TopP = (float)request.TopP.Value;

        if (request.FrequencyPenalty.HasValue)
            options.FrequencyPenalty = (float)request.FrequencyPenalty.Value;

        if (request.PresencePenalty.HasValue)
            options.PresencePenalty = (float)request.PresencePenalty.Value;

        // ── Determinism ──
#pragma warning disable OPENAI001 // Experimental API
        if (request.Seed.HasValue)
            options.Seed = request.Seed.Value;
#pragma warning restore OPENAI001

        // ── Stop sequences ──
        if (request.StopSequences?.Count > 0)
        {
            foreach (var stop in request.StopSequences)
            {
                options.StopSequences.Add(stop);
            }
        }

        // ── Response format ──
        if (request.ResponseFormat.HasValue)
        {
            options.ResponseFormat = request.ResponseFormat.Value switch
            {
                ResponseFormatType.JsonObject => ChatResponseFormat.CreateJsonObjectFormat(),
                ResponseFormatType.JsonSchema => BuildJsonSchemaFormat(request),
                _ => null
            };
        }

        // ── Tool / function calling ──
        if (request.Tools?.Count > 0)
        {
            foreach (var tool in request.Tools)
            {
                BinaryData? parameters = null;
                if (tool.Parameters?.Count > 0)
                {
                    parameters = BinaryData.FromString(
                        JsonSerializer.Serialize(tool.Parameters));
                }

                options.Tools.Add(
                    ChatTool.CreateFunctionTool(
                        tool.Name,
                        tool.Description,
                        parameters,
                        tool.Strict));
            }
        }

        if (request.ToolChoice != null)
            options.ToolChoice = MapToolChoice(request.ToolChoice);

        if (request.ParallelToolCallsEnabled.HasValue)
            options.AllowParallelToolCalls = request.ParallelToolCallsEnabled.Value;

        // ── Log probabilities ──
        if (request.Logprobs == true)
        {
            options.IncludeLogProbabilities = true;
            if (request.TopLogprobs.HasValue)
            {
                options.TopLogProbabilityCount = request.TopLogprobs.Value;
            }
        }

        // ── Logit bias ──
        if (request.LogitBias?.Count > 0)
        {
            foreach (var (tokenId, bias) in request.LogitBias)
            {
                options.LogitBiases[tokenId] = (int)bias;
            }
        }

        // ── User / metadata ──
        if (request.User != null)
            options.EndUserId = request.User;

        if (request.Metadata?.Count > 0)
        {
            foreach (var (key, value) in request.Metadata)
            {
                options.Metadata.Add(key, value);
            }
        }

        return options;
    }

    /// <summary>
    /// Builds a <see cref="ChatResponseFormat"/> for JSON Schema structured output.
    /// </summary>
    private static ChatResponseFormat BuildJsonSchemaFormat(LlmRequest request)
    {
        var schemaName = request.JsonSchemaName ?? "structured_output";
        var schema = request.JsonSchema ?? new Dictionary<string, object>();
        var schemaBinary = BinaryData.FromString(JsonSerializer.Serialize(schema));
        return ChatResponseFormat.CreateJsonSchemaFormat(
            schemaName,
            schemaBinary,
            null,  // description
            request.JsonSchemaStrict ? true : null);  // strict
    }

    /// <summary>
    /// Maps a Nexus tool_choice string to an OpenAI <see cref="ChatToolChoice"/>.
    /// </summary>
    private static ChatToolChoice? MapToolChoice(string toolChoice)
    {
        return toolChoice.ToLowerInvariant() switch
        {
            "none" => ChatToolChoice.CreateNoneChoice(),
            "auto" => ChatToolChoice.CreateAutoChoice(),
            "required" => ChatToolChoice.CreateRequiredChoice(),
            _ => ChatToolChoice.CreateFunctionChoice(toolChoice)
        };
    }

    /// <summary>
    /// Maps an OpenAI <see cref="ChatCompletion"/> to a Nexus <see cref="LlmResponse"/>.
    /// </summary>
    private static LlmResponse MapResponse(ChatCompletion response)
    {
        var toolCalls = response.ToolCalls?.Select(tc => new LlmToolCall
        {
            Id = tc.Id,
            FunctionName = tc.FunctionName,
            FunctionArguments = tc.FunctionArguments?.ToString() ?? "{}"
        }).ToList();

        LlmUsage? usage = null;
        if (response.Usage != null)
        {
            usage = new LlmUsage
            {
                InputTokens = (int)response.Usage.InputTokenCount,
                OutputTokens = (int)response.Usage.OutputTokenCount,
            };
        }

        return new LlmResponse
        {
            Content = response.Content?.FirstOrDefault()?.Text,
            FinishReason = MapFinishReason(response.FinishReason),
            ToolCalls = toolCalls,
            Usage = usage,
            Model = response.Model,
            Refusal = response.Refusal,
            SystemFingerprint = response.SystemFingerprint
        };
    }

    /// <summary>
    /// Maps an OpenAI <see cref="ChatFinishReason"/> to a string.
    /// </summary>
    private static string? MapFinishReason(ChatFinishReason? reason)
    {
        if (reason == null) return null;

        if (reason == ChatFinishReason.Stop) return "stop";
        if (reason == ChatFinishReason.Length) return "length";
        if (reason == ChatFinishReason.ToolCalls) return "tool_calls";
        if (reason == ChatFinishReason.ContentFilter) return "content_filter";

        return reason.ToString();
    }
}
