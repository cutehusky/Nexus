using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nexus.Core.LLM;

/// <summary>
/// Defines the contract for LLM (Large Language Model) providers.
/// All LLM backends (OpenAI, Anthropic, Ollama, etc.) implement this interface
/// to provide a uniform way of sending requests and receiving responses.
/// </summary>
public interface ILlmProvider
{
    /// <summary>
    /// Gets the human-readable name of this provider (e.g., "OpenAI", "Anthropic", "Ollama").
    /// </summary>
    string ProviderName { get; }

    /// <summary>
    /// Sends a completion request to the LLM and returns the full response.
    /// </summary>
    /// <param name="request">The request containing messages, configuration, and tools.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The LLM's response including content, tool calls, and usage statistics.</returns>
    Task<LlmResponse> CompleteAsync(
        LlmRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Sends a completion request to the LLM and streams the response as events.
    /// Each event represents a delta of content, a tool call, or a terminal signal.
    /// </summary>
    /// <param name="request">The request containing messages, configuration, and tools.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>An async enumerable of streaming events.</returns>
    IAsyncEnumerable<LlmStreamEvent> StreamAsync(
        LlmRequest request,
        CancellationToken cancellationToken = default
    );
}
