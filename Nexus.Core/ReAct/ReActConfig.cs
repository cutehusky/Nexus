using System.Collections.Generic;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Context;
using Nexus.Core.LLM;
using Nexus.Core.Logger;
using Nexus.Core.Tools;

namespace Nexus.Core.ReAct;

/// <summary>
/// Configuration for the ReAct (Reasoning + Acting) loop agent.
/// Extends <see cref="AgentConfig"/> with loop-specific settings.
/// Model settings (temperature, max tokens, sampling, etc.) are delegated
/// to <see cref="ModelConfig"/>, which can be extended for provider-specific features.
/// </summary>
public record ReActConfig : AgentConfig
{
    /// <summary>
    /// The LLM provider used for generating responses.
    /// </summary>
    public ILlmProvider LlmProvider { get; init; } = null!;

    /// <summary>
    /// One or more tool collections available for the agent to use.
    /// Each collection can have its own <see cref="ToolCollection.Name"/> (used as a bracket prefix,
    /// e.g., <c>[BuiltIn]</c>) and <see cref="ToolCollection.Description"/> (injected into the system prompt).
    /// When set, this takes precedence over the single <see cref="Tools"/> property.
    /// If neither is set, an empty default collection is used.
    /// </summary>
    public IReadOnlyList<ToolCollection>? ToolCollections { get; init; }

    /// <summary>
    /// Optional conversation store for persisting and retrieving message history.
    /// When not set, an in-memory store (<see cref="InMemoryConversation"/>) is used by default.
    /// </summary>
    public IConversation? ConversationStore { get; init; }

    /// <summary>
    /// Optional state storage for persisting and retrieving agent state snapshots.
    /// Used to store interrupt context across runs so that resolved interrupts
    /// can be correlated during resume. If not set, a no-op implementation is used.
    /// </summary>
    public IStateStorage? StateStorage { get; init; }

    /// <summary>
    /// Optional diagnostic logger for LLM and agent operations.
    /// When set, all streaming events, tool calls, and lifecycle events
    /// will be logged via this interface. Defaults to a no-op logger.
    /// </summary>
    public ILogger? Logger { get; init; }

    /// <summary>
    /// Model configuration governing how the LLM generates responses.
    /// Controls temperature, max tokens, sampling parameters, response format,
    /// tool choice, and other model-level settings.
    /// Can be a <see cref="ModelConfig"/> or a provider-specific subclass
    /// like <see cref="OpenAiModelConfig"/> for provider-specific features.
    /// If null, default values are used for all settings.
    /// </summary>
    public ModelConfig? ModelConfig { get; init; }

    /// <summary>
    /// Whether to include the system prompt in every LLM request.
    /// When false, the system prompt is only included in the first request.
    /// </summary>
    public bool IncludeSystemPromptEachRequest { get; init; } = true;
}
