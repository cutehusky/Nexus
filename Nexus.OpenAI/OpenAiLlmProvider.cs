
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
using System.ClientModel.Primitives;
using Nexus.Core.Logger;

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
    private readonly ILogger _logger;

    /// <inheritdoc />
    public string ProviderName => "OpenAI";

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenAiLlmProvider"/> class.
    /// </summary>
    /// <param name="apiKey">The OpenAI API key.</param>
    /// <param name="defaultModel">The default model to use.</param>
    /// <param name="options">Optional client configuration.</param>
    /// <param name="logger">Optional diagnostic logger.</param>
    public OpenAiLlmProvider(
        string apiKey,
        string defaultModel,
        OpenAIClientOptions? options = null,
        ILogger? logger = null)
    {
        _defaultModel = defaultModel;
        _logger = logger ?? NullLogger.Instance;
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
        string defaultModel,
        ILogger? logger = null)
    {
        _defaultModel = defaultModel;
        _logger = logger ?? NullLogger.Instance;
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
        var traceId = request.TraceId;
        var model = request.Model ?? _defaultModel;
        _logger.LogTrace("OpenAI", $"CompleteAsync starting — model={model}, messages={request.Messages.Count}, tools={request.Tools?.Count ?? 0}", traceId);
        
        var messages = MapMessages(request);
        DebugRequestMessages(messages, _logger, traceId);
        var options = BuildOptions(request);
        DebugOptions(options, _logger, traceId);
        
        var chatClient = GetChatClient(request);

        var response = await chatClient.CompleteChatAsync(messages, options, cancellationToken);
        var chatCompletion = response.Value;

        var usage = MapUsage(chatCompletion.Usage);
        var usageStr = usage != null ? usage.ToString() : "usage=N/A";
        _logger.LogTrace("OpenAI", $"CompleteAsync finished — model={chatCompletion.Model}, finishReason={chatCompletion.FinishReason}, toolCalls={chatCompletion.ToolCalls?.Count ?? 0}, {usageStr}", traceId);
        return MapResponse(chatCompletion);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<LlmStreamEvent> StreamAsync(
        LlmRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var traceId = request.TraceId;
        var model = request.Model ?? _defaultModel;
        _logger.LogTrace("OpenAI", $"StreamAsync starting — model={model}, messages={request.Messages.Count}, tools={(request.Tools?.Count ?? 0)}", traceId);
        
        var messages = MapMessages(request);
        DebugRequestMessages(messages, _logger, traceId);
        var options = BuildOptions(request);
        DebugOptions(options, _logger, traceId);
        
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
                yield return new ReasoningDeltaEvent
                {
                    ReasoningDelta = reasoningChunk,
                    Index = index++,
                    TraceId = traceId
                };
            }

            // Process content updates
            if (update.ContentUpdate?.Count > 0)
            {
                foreach (var part in update.ContentUpdate)
                {
                    if (!string.IsNullOrEmpty(part.Text))
                    {
                        yield return new TextDeltaEvent
                        {
                            ContentDelta = part.Text,
                            Index = index++,
                            TraceId = traceId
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

                        yield return new ToolCallStartedEvent
                        {
                            ToolCallId = toolCallUpdate.ToolCallId ?? string.Empty,
                            FunctionName = toolCallUpdate.FunctionName ?? string.Empty,
                            Index = index++,
                            TraceId = traceId
                        };
                    }

                    if (toolCallUpdate.FunctionArgumentsUpdate != null)
                    {
                        var argsDelta = toolCallUpdate.FunctionArgumentsUpdate.ToString();
                        var existing = streamedToolCalls[toolCallIndex];
                        existing.ArgsBuilder.Append(argsDelta);

                        // Store back the updated tuple
                        streamedToolCalls[toolCallIndex] = existing;

                        yield return new ToolCallArgumentsEvent
                        {
                            ToolCallId = existing.Id,
                            ArgumentsDelta = argsDelta,
                            Index = index++,
                            TraceId = traceId
                        };
                    }
                }
            }

            // Check for finish reason (last chunk)
            if (update.FinishReason.HasValue)
            {
                var finishReason = MapFinishReason(update.FinishReason.Value);

                // Emit ToolCallFinished for each completed tool call
                foreach (var (_, toolCall) in streamedToolCalls)
                {
                    if (!string.IsNullOrEmpty(toolCall.Name))
                    {
                        yield return new ToolCallFinishedEvent
                        {
                            ToolCallId = toolCall.Id,
                            FunctionName = toolCall.Name,
                            Arguments = toolCall.ArgsBuilder.ToString(),
                            Index = index++,
                            TraceId = traceId
                        };
                    }
                }

                var usage = MapUsage(update.Usage);

                yield return new StreamCompletedEvent
                {
                    FinishReason = finishReason,
                    Usage = usage,
                    SystemFingerprint = update.SystemFingerprint,
                    Index = index++,
                    TraceId = traceId
                };
            }
        }

        _logger.LogTrace("OpenAI", $"StreamAsync completed — totalEvents={index}", traceId);
    }

    /// <summary>
    /// Maps the Nexus Core <see cref="IMessage"/> list to OpenAI <see cref="ChatMessage"/> list.
    /// Consecutive assistant-turn messages (Reasoning, AssistantText, AssistantMessage with tool calls)
    /// are merged into a single OpenAI assistant message, since DeepSeek and other reasoning models
    /// expect reasoning content, text, and tool calls to appear in the same assistant message.
    /// A turn boundary is detected at User, Tool, or System messages.
    /// </summary>
    private static List<ChatMessage> MapMessages(LlmRequest request)
    {
        var messages = new List<ChatMessage>();

        // If system prompt is provided, use it; otherwise extract from messages
        if (!string.IsNullOrEmpty(request.SystemPrompt))
        {
            messages.Add(ChatMessage.CreateSystemMessage(request.SystemPrompt));
        }

        var turnContent = new System.Text.StringBuilder();
        var turnReasoning = new System.Text.StringBuilder();
        var turnToolCalls = new List<ChatToolCall>();

        void FlushTurn()
        {
            if (turnContent.Length == 0 && turnReasoning.Length == 0 && turnToolCalls.Count == 0)
                return;

            var content = turnContent.ToString();
            var reasoning = turnReasoning.ToString();

            ChatMessage msg;
            if (turnToolCalls.Count > 0)
            {
                var assistantMsg = new AssistantChatMessage(turnToolCalls);
                if (!string.IsNullOrEmpty(content))
                {
                    assistantMsg.Content.Add(ChatMessageContentPart.CreateTextPart(content));
// #pragma warning disable SCME0001
//                     assistantMsg.Patch.Set("$.content"u8, content);
// #pragma warning restore SCME0001
                }
                msg = assistantMsg;
            }
            else
            {
                msg = ChatMessage.CreateAssistantMessage(content);
//                 var assistantMsg = new AssistantChatMessage();
// #pragma warning disable SCME0001
//                 assistantMsg.Patch.Set("$.content"u8, content);
// #pragma warning restore SCME0001
//                 msg = assistantMsg;
            }

            if (!string.IsNullOrEmpty(reasoning))
            {
#pragma warning disable SCME0001
                msg.Patch.Set("$.reasoning_content"u8, reasoning);
#pragma warning restore SCME0001
            }

            messages.Add(msg);
            
            turnContent.Clear();
            turnReasoning.Clear();
            turnToolCalls.Clear();
        }

        foreach (var message in request.Messages)
        {
            switch (message.Role)
            {
                case MessageRole.System:
                {
                    // Flush any pending assistant turn before system message
                    FlushTurn();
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
                    // Flush any pending assistant turn before user message
                    FlushTurn();
                    if (message is ITextMessage textMsg)
                    {
                        messages.Add(ChatMessage.CreateUserMessage(textMsg.Content));
                    }
                    break;
                }

                case MessageRole.Reasoning:
                {
                    // Accumulate reasoning content into the current turn
                    if (message is ITextMessage reasoningMsg)
                    {
                        turnReasoning.Append(reasoningMsg.Content);
                    }
                    break;
                }

                case MessageRole.Assistant:
                {
                    // Accumulate text content and tool calls into the current turn
                    if (message is ITextMessage textMsg)
                    {
                        turnContent.Append(textMsg.Content);
                    }
                    if (message is AssistantMessage { ToolCalls.Count: > 0 } assistantMsg)
                    {
                        foreach (var tc in assistantMsg.ToolCalls)
                        {
                            turnToolCalls.Add(ChatToolCall.CreateFunctionToolCall(
                                tc.Id,
                                tc.FunctionName,
                                BinaryData.FromString(tc.FunctionArguments)));
                        }
                    }
                    break;
                }

                case MessageRole.Tool:
                {
                    // Tool message is a turn boundary — flush pending assistant turn first
                    FlushTurn();
                    if (message is ToolTextMessage toolTextMsg)
                    {
                        messages.Add(ChatMessage.CreateToolMessage(
                            toolTextMsg.ToolCallId,
                            toolTextMsg.IsSuccess ? toolTextMsg.Content : $"${toolTextMsg.Content}[Tool Error] {toolTextMsg.Error ?? "Unknown error"}")
                        );
                        break;
                    }

                    // Handle SubAgentTextMessage (sub-agent tool results) — same format as ToolTextMessage
                    if (message is SubAgentTextMessage subAgentTextMsg)
                    {
                        var content = subAgentTextMsg.IsSuccess
                            ? subAgentTextMsg.Content
                            : $"${subAgentTextMsg.Content}[Tool Error] {subAgentTextMsg.Error ?? "Unknown error"}";
                        messages.Add(ChatMessage.CreateToolMessage(
                            subAgentTextMsg.ToolCallId,
                            content));
                        break;
                    }

                    // Fallback: if ToolMessage without ITextMessage, use empty content
                    if (message is ToolMessage fallbackTool)
                    {
                        messages.Add(ChatMessage.CreateToolMessage(
                            fallbackTool.ToolCallId,
                            string.Empty));
                        break;
                    }
                    
                    if (message is SubAgentMessage fallbackSubAgent)
                    {
                        messages.Add(ChatMessage.CreateToolMessage(
                            fallbackSubAgent.ToolCallId,
                            string.Empty));
                        break;
                    }
                    break;
                }
            }
        }

        // Flush any remaining assistant turn at end of messages
        FlushTurn();
        return messages;
    }

    private static void DebugRequestMessages(IReadOnlyList<ChatMessage> messages, ILogger logger, string? traceId = null)
    {
        for (var i = 0; i < messages.Count; i++)
        {
            var msg = messages[i];
            var optionsFormat = ModelReaderWriterOptions.Json;
            try
            {
                var rawBytes = ModelReaderWriter.Write(msg, optionsFormat);
                var jsonString = rawBytes.ToString();
                logger.LogTrace("OpenAI", $"[Request Message #{i}] {jsonString}", traceId);
            }
            catch (Exception ex)
            {
                logger.LogError("OpenAI", $"[Request Message #{i}] Failed to serialize", ex, traceId);
            }
        }
    }
    
    private static void DebugOptions(ChatCompletionOptions options, ILogger logger, string? traceId = null)
    {
        var optionsFormat = ModelReaderWriterOptions.Json;
        try
        {
            var rawBytes = ModelReaderWriter.Write(options, optionsFormat);
            var jsonString = rawBytes.ToString();
            logger.LogTrace("OpenAI", $"[Request Options] {jsonString}", traceId);
        }
        catch (Exception ex)
        {
            logger.LogError("OpenAI", $"[Request Options] Failed to serialize", ex, traceId);
        }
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

        string? reasoningContent = null;
#pragma warning disable SCME0001
        if (response.Patch.TryGetValue("$.choices[0].reasoning_content"u8, out string? reasoningChunk)
            && !string.IsNullOrEmpty(reasoningChunk))
#pragma warning restore SCME0001
        {
            reasoningContent = reasoningChunk;
        }

        var usage = MapUsage(response.Usage);
        return new LlmResponse
        {
            Content = response.Content?.FirstOrDefault()?.Text,
            Reasoning = reasoningContent,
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
        return reason switch
        {
            null => null,
            ChatFinishReason.Stop => "stop",
            ChatFinishReason.Length => "length",
            ChatFinishReason.ToolCalls => "tool_calls",
            ChatFinishReason.ContentFilter => "content_filter",
            _ => reason.ToString()
        };
    }
    
    private static LlmUsage? MapUsage(ChatTokenUsage? openAiUsage)
    {
        if (openAiUsage == null) return null;

        var inputTokens = openAiUsage.InputTokenCount;
        var outputTokens = openAiUsage.OutputTokenCount;

        var inputCacheHitTokens = 0;
        
        if (openAiUsage.InputTokenDetails?.CachedTokenCount > 0)
        {
            inputCacheHitTokens = openAiUsage.InputTokenDetails.CachedTokenCount;
        }
#pragma warning disable SCME0001
        // deepseek
        else if (openAiUsage.Patch.TryGetJson("$.prompt_cache_hit_tokens"u8, out var rawHitBytes))
#pragma warning restore SCME0001
        {
            using var doc = JsonDocument.Parse(rawHitBytes);
            if (doc.RootElement.ValueKind == JsonValueKind.Number)
            {
                inputCacheHitTokens = doc.RootElement.GetInt32();
            }
        }

        var inputCacheMissToken = 0;
#pragma warning disable SCME0001
        // deepseek
        if (openAiUsage.Patch.TryGetJson("$.prompt_cache_miss_tokens"u8, out var rawMissBytes))
#pragma warning restore SCME0001
        {
            using var doc = JsonDocument.Parse(rawMissBytes);
            if (doc.RootElement.ValueKind == JsonValueKind.Number)
            {
                inputCacheMissToken = doc.RootElement.GetInt32();
            }
        }
        else
        {
            // fallback
            inputCacheMissToken = Math.Max(0, inputTokens - inputCacheHitTokens);
        }

        var reasoningTokens = 0;
        if (openAiUsage.OutputTokenDetails?.ReasoningTokenCount > 0)
        {
            reasoningTokens = openAiUsage.OutputTokenDetails.ReasoningTokenCount;
        }
#pragma warning disable SCME0001
        // deepseek
        else if (openAiUsage.Patch.TryGetJson("$.completion_tokens_details.reasoning_tokens"u8, out var rawReasoningDetailsBytes))
#pragma warning restore SCME0001
        {
            using var doc = JsonDocument.Parse(rawReasoningDetailsBytes);
            if (doc.RootElement.ValueKind == JsonValueKind.Number)
            {
                reasoningTokens = doc.RootElement.GetInt32();
            }
        }
#pragma warning disable SCME0001
        else if (openAiUsage.Patch.TryGetJson("$.reasoning_tokens"u8, out var rawReasoningRootBytes))
#pragma warning restore SCME0001
        {
            using var doc = JsonDocument.Parse(rawReasoningRootBytes);
            if (doc.RootElement.ValueKind == JsonValueKind.Number)
            {
                reasoningTokens = doc.RootElement.GetInt32();
            }
        }

        int inputAudioTokens = openAiUsage.InputTokenDetails?.AudioTokenCount ?? 0;
        int outputAudioTokens = openAiUsage.OutputTokenDetails?.AudioTokenCount ?? 0;
        
        return new LlmUsage
        {
            Requests = 1,
            InputTokens = inputTokens,
            InputCacheHitTokens = inputCacheHitTokens,
            InputCacheMissTokens = inputCacheMissToken,
            OutputTokens = outputTokens,
            InputAudioTokens = inputAudioTokens,
            InputAudioCacheHitToken = 0,
            InputAudioCacheMissToken = 0,
            OutputAudioTokens = outputAudioTokens,
            ReasoningTokens = reasoningTokens,
        };
    }
}
