using System.Collections.Generic;
using Nexus.Core.Agent.Messages;

namespace Nexus.Core.LLM;

/// <summary>
/// Represents a request to an LLM provider for text generation.
/// Carries the conversation messages, configuration, and optional tool definitions.
/// Maps to the superset of common LLM API parameters (OpenAI, Anthropic, Ollama, etc.).
/// </summary>
public record LlmRequest
{
    /// <summary>
    /// The conversation messages to send to the LLM.
    /// The provider is responsible for mapping these to its native message format.
    /// </summary>
    public IReadOnlyList<IMessage> Messages { get; init; } = [];

    /// <summary>
    /// Optional system prompt override. If not set, the system message from <see cref="Messages"/> is used.
    /// </summary>
    public string? SystemPrompt { get; init; }

    /// <summary>
    /// The model identifier to use for generation (e.g., "gpt-4o", "gpt-4o-mini").
    /// If null, the provider's default model will be used.
    /// </summary>
    public string? Model { get; init; }

    // ── Sampling parameters ──

    /// <summary>
    /// Sampling temperature (0.0 = deterministic, 2.0 = very creative).
    /// Higher values make output more random, lower values more deterministic.
    /// Default: 0.7
    /// </summary>
    public double Temperature { get; init; } = 0.7;

    /// <summary>
    /// Nucleus sampling: considers tokens with top_p probability mass.
    /// 0.1 means only the top 10% probability mass is considered.
    /// Default: null (provider default, typically 1.0)
    /// </summary>
    public double? TopP { get; init; }

    /// <summary>
    /// The maximum number of tokens to generate in the response.
    /// </summary>
    public int? MaxTokens { get; init; }

    /// <summary>
    /// Sequences where the LLM will stop generating further tokens.
    /// </summary>
    public IReadOnlyList<string>? StopSequences { get; init; }

    /// <summary>
    /// Penalizes tokens based on their frequency in the text so far.
    /// Range: -2.0 to 2.0. Positive values reduce repetition.
    /// Default: null (provider default, typically 0.0)
    /// </summary>
    public double? FrequencyPenalty { get; init; }

    /// <summary>
    /// Penalizes tokens that have already appeared in the text.
    /// Range: -2.0 to 2.0. Positive values encourage diverse topics.
    /// Default: null (provider default, typically 0.0)
    /// </summary>
    public double? PresencePenalty { get; init; }

    /// <summary>
    /// A unique identifier for the end-user for monitoring and abuse detection.
    /// </summary>
    public string? User { get; init; }

    /// <summary>
    /// If specified, the system will make a best effort to sample deterministically.
    /// Reproducible results are not guaranteed with all models.
    /// </summary>
    public long? Seed { get; init; }

    // ── Response format ──

    /// <summary>
    /// The type of response format to request.
    /// null = text (default), "json_object" = JSON mode, "json_schema" = structured output.
    /// When set to "json_schema", <see cref="JsonSchema"/> must be provided.
    /// </summary>
    public ResponseFormatType? ResponseFormat { get; init; }

    /// <summary>
    /// A JSON schema definition for structured output.
    /// Only used when <see cref="ResponseFormat"/> is <see cref="ResponseFormatType.JsonSchema"/>.
    /// </summary>
    public IReadOnlyDictionary<string, object>? JsonSchema { get; init; }

    /// <summary>
    /// Optional name for the JSON schema output type.
    /// Only used when <see cref="ResponseFormat"/> is <see cref="ResponseFormatType.JsonSchema"/>.
    /// </summary>
    public string? JsonSchemaName { get; init; }

    /// <summary>
    /// Whether the JSON schema is strict (no additional properties beyond the schema).
    /// Only used when <see cref="ResponseFormat"/> is <see cref="ResponseFormatType.JsonSchema"/>.
    /// </summary>
    public bool JsonSchemaStrict { get; init; }

    // ── Tool / function calling ──

    /// <summary>
    /// Tool definitions available for the LLM to call via function calling.
    /// </summary>
    public IReadOnlyList<LlmToolDefinition>? Tools { get; init; }

    /// <summary>
    /// Controls how the model uses tools.
    /// "none" = no tool calls, "auto" = model decides, "required" = must call a tool,
    /// or a specific tool name to force that tool.
    /// Default: null (provider default, typically "auto")
    /// </summary>
    public string? ToolChoice { get; init; }

    /// <summary>
    /// Whether the model may execute multiple tool calls in parallel.
    /// Default: null (provider default, typically true)
    /// </summary>
    public bool? ParallelToolCallsEnabled { get; init; }

    // ── Logprobs ──

    /// <summary>
    /// Whether to return log probabilities of the generated tokens.
    /// </summary>
    public bool? Logprobs { get; init; }

    /// <summary>
    /// Number of top log probabilities to return for each token.
    /// Only used when <see cref="Logprobs"/> is true.
    /// Range: 0 to 5.
    /// </summary>
    public int? TopLogprobs { get; init; }

    // ── Miscellaneous ──

    /// <summary>
    /// Modifies the likelihood of specified tokens appearing in the completion.
    /// Maps token IDs to bias values (-100 to 100).
    /// </summary>
    public IReadOnlyDictionary<int, float>? LogitBias { get; init; }

    /// <summary>
    /// Optional API endpoint override for self-hosted or compatible providers.
    /// </summary>
    public string? Endpoint { get; init; }

    /// <summary>
    /// Optional metadata tags for tracking requests.
    /// Provider-specific (e.g., OpenAI, Anthropic).
    /// </summary>
    public IReadOnlyDictionary<string, string>? Metadata { get; init; }

    /// <summary>
    /// A unique trace identifier for correlating all log entries
    /// associated with this request across the system.
    /// Automatically generated if not set.
    /// </summary>
    public string? TraceId { get; init; }
}

/// <summary>
/// Describes the response format type requested from the LLM.
/// </summary>
public enum ResponseFormatType
{
    /// <summary>Plain text response (default).</summary>
    Text,

    /// <summary>JSON object mode — the model is constrained to output valid JSON.</summary>
    JsonObject,

    /// <summary>JSON Schema mode — the model outputs JSON matching a strict schema.</summary>
    JsonSchema,
}
