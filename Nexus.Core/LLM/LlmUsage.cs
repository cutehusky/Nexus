using System;
using System.Collections.Generic;

namespace Nexus.Core.LLM;

/// <summary>
/// Comprehensive token usage statistics for an LLM request/response or an entire agent run.
/// Modeled after Pydantic AI's RunUsage/RequestUsage for consistency.
///
/// For per-request usage, only <see cref="InputTokens"/>, <see cref="OutputTokens"/>,
/// cache/audio fields, and <see cref="Details"/> are populated by the provider.
/// For run-level usage, <see cref="Requests"/> and <see cref="ToolCalls"/> are also tracked.
/// </summary>
public record LlmUsage
{
    /// <summary>
    /// Number of LLM API requests made.
    /// Used when aggregating usage across an agent run.
    /// </summary>
    public int Requests { get; init; }

    /// <summary>
    /// Total number of input/prompt tokens.
    /// </summary>
    public int InputTokens { get; init; }

    /// <summary>
    /// Total number of input cache miss tokens
    /// </summary>
    public int InputCacheMissTokens { get; init; }

    /// <summary>
    /// Total number of input caching hits tokens
    /// </summary>
    public int InputCacheHitTokens { get; init; }

    /// <summary>
    /// Total number of output tokens.
    /// </summary>
    public int OutputTokens { get; init; }
    
    
    /// <summary>
    /// Total number of audio input tokens.
    /// </summary>
    public int InputAudioTokens { get; init; }

    /// <summary>
    /// Total number of cache miss audio tokens
    /// </summary>
    public int InputAudioCacheMissToken { get; init; }
    
    /// <summary>
    /// Total number of cache hit audio tokens
    /// </summary>
    public int InputAudioCacheHitToken { get; init; }
    
    /// <summary>
    /// Total number of audio output tokens.
    /// </summary>
    public int OutputAudioTokens { get; init; }
    
    public int ReasoningTokens { get; init; }

    /// <summary>
    /// Any extra details returned by the model provider.
    /// For example, OpenAI may include "reasoning_tokens" for o1/o3 models,
    /// or provider-specific fields that don't have dedicated properties.
    /// </summary>
    public IReadOnlyDictionary<string, int>? Details { get; init; }

    /// <summary>
    /// Increments this usage record in place with values from another usage record.
    /// This is the equivalent of Pydantic AI's <c>incr()</c> method.
    /// </summary>
    /// <param name="other">The usage to add to this one.</param>
    /// <returns>A new <see cref="LlmUsage"/> with the summed values.</returns>
    public LlmUsage Add(LlmUsage other)
    {
        if (other == null) throw new ArgumentNullException(nameof(other));

        var mergedDetails = new Dictionary<string, int>();

        if (Details != null)
        {
            foreach (var kvp in Details)
            {
                mergedDetails[kvp.Key] = kvp.Value;
            }
        }

        if (other.Details != null)
        {
            foreach (var kvp in other.Details)
            {
                if (mergedDetails.TryGetValue(kvp.Key, out var existing))
                {
                    mergedDetails[kvp.Key] = existing + kvp.Value;
                }
                else
                {
                    mergedDetails[kvp.Key] = kvp.Value;
                }
            }
        }

        return new LlmUsage
        {
            Requests = Requests + (other.Requests > 0 ? other.Requests : 1),
            InputTokens = InputTokens + other.InputTokens,
            InputCacheMissTokens = InputCacheMissTokens + other.InputCacheMissTokens,
            InputCacheHitTokens = InputCacheHitTokens + other.InputCacheHitTokens,
            OutputTokens = OutputTokens + other.OutputTokens,
            InputAudioTokens = InputAudioTokens + other.InputAudioTokens,
            InputAudioCacheHitToken = InputAudioCacheHitToken + other.InputAudioCacheHitToken,
            InputAudioCacheMissToken = InputAudioCacheMissToken + other.InputAudioCacheMissToken,
            OutputAudioTokens = OutputAudioTokens + other.OutputAudioTokens,
            ReasoningTokens = ReasoningTokens + other.ReasoningTokens,
            Details = mergedDetails.Count > 0 ? mergedDetails : null
        };
    }

    /// <summary>
    /// Combines two usage records by summing all fields.
    /// Equivalent to Pydantic AI's <c>__add__</c> method.
    /// </summary>
    public static LlmUsage operator +(LlmUsage left, LlmUsage right)
    {
        if (left == null) throw new ArgumentNullException(nameof(left));
        if (right == null) throw new ArgumentNullException(nameof(right));

        return left.Add(right);
    }

    public override string ToString()
    {
        return $"LlmUsage(Requests={Requests}, InputTokens={InputTokens}, " +
               $"InputCacheMissTokens={InputCacheMissTokens}, InputCacheHitTokens={InputCacheHitTokens}, " +
               $"InputAudioTokens={InputAudioTokens}, " +
               $"InputAudioCacheMissToken={InputAudioCacheMissToken}, InputAudioCacheHitToken={InputAudioCacheHitToken}, " +
               $"OutputTokens={OutputTokens}, OutputAudioTokens={OutputAudioTokens}, " + 
               $"ReasoningTokens={ReasoningTokens})";
    }
}
