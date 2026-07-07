using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the memory_store tool.
/// The LLM specifies a key-value pair to store in long-term memory,
/// with optional category and overwrite behavior.
/// </summary>
public sealed record MemoryStoreParams : IToolParameter
{
    /// <summary>
    /// A unique key for the memory entry.
    /// </summary>
    [ToolParameter("A unique key for the memory entry (e.g., 'user_preference_timezone', 'user_name'). Use dot notation for namespacing.")]
    public string Key { get; init; } = string.Empty;

    /// <summary>
    /// The value or content to store.
    /// </summary>
    [ToolParameter("The value or content to store in memory. Can be any text string including JSON for structured data.")]
    public string Value { get; init; } = string.Empty;

    /// <summary>
    /// Optional category or namespace.
    /// </summary>
    [ToolParameter("Optional category or namespace for grouping related memories (e.g., 'preferences', 'facts', 'context', 'user_info'). Helps organize stored information.")]
    public string? Category { get; init; }

    /// <summary>
    /// Whether to overwrite an existing entry with the same key.
    /// </summary>
    [ToolParameter("Whether to overwrite an existing entry with the same key (default: true). Set to false to prevent accidental overwrites.")]
    public bool Overwrite { get; init; } = true;
}

/// <summary>
/// Stores or updates information in the agent's long-term memory.
/// Use this to remember user preferences, important facts, or context
/// that should persist across conversations. Stored data can later be
/// retrieved using the memory_search tool.
/// </summary>
public sealed class MemoryStoreTool : ToolBase<MemoryStoreParams>
{
    public override string Name => "memory_store";
    public override string Description =>
        "Store or update a piece of information in long-term memory. " +
        "Use this to remember user preferences, important facts, or context " +
        "across conversations. Data is persisted and can be retrieved later " +
        "using memory_search. Use descriptive keys with category namespacing " +
        "for better organization.";

    public override Task<ToolResult> ExecuteAsync(
        MemoryStoreParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual memory store write
        return Task.FromResult(ToolResult.FromSuccess(
            $"Memory store: key='{parameters.Key}', category={parameters.Category ?? "(none)"}, overwrite={parameters.Overwrite}\n" +
            $"Value: {parameters.Value}\n" +
            "[Note: Long-term memory is not configured. Implement a memory store to enable this tool.]"));
    }
}
