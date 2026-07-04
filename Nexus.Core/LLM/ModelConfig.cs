using System.Collections.Generic;
using Nexus.Core.Agent.Messages;

namespace Nexus.Core.LLM;

/// <summary>
/// Common model configuration for LLM requests.
/// Holds all standard sampling, determinism, response format, tool calling,
/// and miscellaneous parameters. Designed to be provider-agnostic but
/// extensible — subclass for provider-specific features (e.g., OpenAiModelConfig).
/// </summary>
public class ModelConfig
{
    // ── Model ──

    /// <summary>
    /// The model identifier (e.g., "gpt-4o", "gpt-4o-mini", "claude-3-opus").
    /// If null, the provider's default model is used.
    /// </summary>
    public string? Model { get; set; }

    /// <summary>
    /// The maximum number of tokens to generate in the response.
    /// </summary>
    public int? MaxTokens { get; set; }

    // ── Sampling ──

    /// <summary>
    /// Sampling temperature (0.0 = deterministic, 2.0 = very creative).
    /// Default: 0.7
    /// </summary>
    public double Temperature { get; set; } = 0.7;

    /// <summary>
    /// Nucleus sampling: considers tokens with top_p probability mass.
    /// Default: null (provider default, typically 1.0)
    /// </summary>
    public double? TopP { get; set; }

    /// <summary>
    /// Penalizes tokens based on their frequency in the text so far.
    /// Range: -2.0 to 2.0. Positive values reduce repetition.
    /// </summary>
    public double? FrequencyPenalty { get; set; }

    /// <summary>
    /// Penalizes tokens that have already appeared in the text.
    /// Range: -2.0 to 2.0. Positive values encourage diverse topics.
    /// </summary>
    public double? PresencePenalty { get; set; }

    /// <summary>
    /// Sequences where the LLM will stop generating further tokens.
    /// </summary>
    public IReadOnlyList<string>? StopSequences { get; set; }

    // ── Determinism ──

    /// <summary>
    /// If specified, the system will make a best effort to sample deterministically.
    /// </summary>
    public long? Seed { get; set; }

    // ── Response format ──

    /// <summary>
    /// The type of response format to request.
    /// null = text (default), JsonObject = JSON mode, JsonSchema = structured output.
    /// </summary>
    public ResponseFormatType? ResponseFormat { get; set; }

    /// <summary>
    /// A JSON schema definition for structured output.
    /// Only used when <see cref="ResponseFormat"/> is <see cref="Llm.ResponseFormatType.JsonSchema"/>.
    /// </summary>
    public IReadOnlyDictionary<string, object>? JsonSchema { get; set; }

    /// <summary>
    /// Optional name for the JSON schema output type.
    /// </summary>
    public string? JsonSchemaName { get; set; }

    /// <summary>
    /// Whether the JSON schema is strict (no additional properties beyond the schema).
    /// </summary>
    public bool JsonSchemaStrict { get; set; }

    // ── Tool calling ──

    /// <summary>
    /// Controls how the model uses tools.
    /// "none" = no tool calls, "auto" = model decides, "required" = must call a tool,
    /// or a specific tool name to force that tool.
    /// </summary>
    public string? ToolChoice { get; set; }

    /// <summary>
    /// Whether the model may execute multiple tool calls in parallel.
    /// </summary>
    public bool? ParallelToolCallsEnabled { get; set; }

    // ── Log probabilities ──

    /// <summary>
    /// Whether to return log probabilities of the generated tokens.
    /// </summary>
    public bool? Logprobs { get; set; }

    /// <summary>
    /// Number of top log probabilities to return for each token.
    /// Only used when <see cref="Logprobs"/> is true. Range: 0 to 5.
    /// </summary>
    public int? TopLogprobs { get; set; }

    // ── Miscellaneous ──

    /// <summary>
    /// Modifies the likelihood of specified tokens appearing in the completion.
    /// Maps token IDs to bias values (-100 to 100).
    /// </summary>
    public IReadOnlyDictionary<int, float>? LogitBias { get; set; }

    /// <summary>
    /// A unique identifier for the end-user for monitoring and abuse detection.
    /// </summary>
    public string? User { get; set; }

    /// <summary>
    /// Optional metadata tags for tracking requests.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Metadata { get; set; }

    /// <summary>
    /// Maps this <see cref="ModelConfig"/> to an <see cref="LlmRequest"/>,
    /// using the provided messages, tools, and system prompt.
    /// </summary>
    /// <param name="messages">The conversation messages.</param>
    /// <param name="tools">Optional tool definitions for function calling.</param>
    /// <param name="systemPrompt">Optional system prompt override.</param>
    /// <param name="traceId">Optional trace identifier for correlating log entries.</param>
    public LlmRequest ToLlmRequest(
        IReadOnlyList<IMessage> messages,
        IReadOnlyList<LlmToolDefinition>? tools,
        string? systemPrompt = null,
        string? traceId = null)
    {
        return new LlmRequest
        {
            Messages = messages,
            Temperature = Temperature,
            Model = Model,
            MaxTokens = MaxTokens,
            Tools = tools,

            // Sampling
            TopP = TopP,
            FrequencyPenalty = FrequencyPenalty,
            PresencePenalty = PresencePenalty,
            StopSequences = StopSequences,

            // Determinism
            Seed = Seed,

            // Response format
            ResponseFormat = ResponseFormat,
            JsonSchema = JsonSchema,
            JsonSchemaName = JsonSchemaName,
            JsonSchemaStrict = JsonSchemaStrict,

            // Tool calling
            ToolChoice = ToolChoice,
            ParallelToolCallsEnabled = ParallelToolCallsEnabled,

            // Log probabilities
            Logprobs = Logprobs,
            TopLogprobs = TopLogprobs,

            // Miscellaneous
            LogitBias = LogitBias,
            User = User,
            Metadata = Metadata,

            SystemPrompt = systemPrompt,
            TraceId = traceId,
        };
    }
}

/// <summary>
/// Provider-specific model configuration for OpenAI-compatible APIs.
/// Extends <see cref="ModelConfig"/> with OpenAI-specific features.
/// </summary>
public class OpenAiModelConfig : ModelConfig
{
    /// <summary>
    /// Reasoning effort level for models that support it (e.g., "low", "medium", "high").
    /// </summary>
    public string? ReasoningEffort { get; set; }

    /// <summary>
    /// Whether to enable stored outputs for prompt caching.
    /// </summary>
    public bool? StoredOutputEnabled { get; set; }
}
