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
    /// Number of successful tool calls executed during the run.
    /// Used when aggregating usage across an agent run.
    /// </summary>
    public int ToolCalls { get; init; }

    /// <summary>
    /// Total number of input/prompt tokens.
    /// </summary>
    public int InputTokens { get; init; }

    /// <summary>
    /// Total number of tokens written to the cache (prompt caching writes).
    /// </summary>
    public int CacheWriteTokens { get; init; }

    /// <summary>
    /// Total number of tokens read from the cache (prompt caching hits).
    /// </summary>
    public int CacheReadTokens { get; init; }

    /// <summary>
    /// Total number of audio input tokens.
    /// </summary>
    public int InputAudioTokens { get; init; }

    /// <summary>
    /// Total number of audio tokens read from the cache.
    /// </summary>
    public int CacheAudioReadTokens { get; init; }

    /// <summary>
    /// Total number of output/completion tokens.
    /// </summary>
    public int OutputTokens { get; init; }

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
            ToolCalls = ToolCalls + other.ToolCalls,
            InputTokens = InputTokens + other.InputTokens,
            CacheWriteTokens = CacheWriteTokens + other.CacheWriteTokens,
            CacheReadTokens = CacheReadTokens + other.CacheReadTokens,
            InputAudioTokens = InputAudioTokens + other.InputAudioTokens,
            CacheAudioReadTokens = CacheAudioReadTokens + other.CacheAudioReadTokens,
            OutputTokens = OutputTokens + other.OutputTokens,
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
        return $"LlmUsage(Requests={Requests}, ToolCalls={ToolCalls}, InputTokens={InputTokens}, " +
               $"CacheWriteTokens={CacheWriteTokens}, CacheReadTokens={CacheReadTokens}, " +
               $"InputAudioTokens={InputAudioTokens}, CacheAudioReadTokens={CacheAudioReadTokens}, " +
               $"OutputTokens={OutputTokens}, Details={Details?.Count ?? 0} entries)";
    }
}
