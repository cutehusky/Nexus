using System.Collections.Generic;

namespace Nexus.Core.LLM;

/// <summary>
/// Describes a tool/function that can be called by the LLM.
/// Maps to the JSON Schema format used in OpenAI function calling and similar APIs.
/// </summary>
public record LlmToolDefinition
{
    /// <summary>
    /// The name of the tool/function.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// A description of what the tool does, used by the LLM to decide when to call it.
    /// </summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// JSON Schema object defining the parameters the tool accepts.
    /// </summary>
    public IReadOnlyDictionary<string, object>? Parameters { get; init; }

    /// <summary>
    /// Whether strict schema adherence is enforced by the LLM provider.
    /// </summary>
    public bool Strict { get; init; }
}
