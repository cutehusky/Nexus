using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the memory_search tool.
/// The LLM specifies a query to search the agent's long-term memory.
/// </summary>
public sealed record MemorySearchParams : IToolParameter
{
    /// <summary>
    /// The query to search memory for.
    /// </summary>
    [ToolParameter("The natural language query to search long-term memory for. Describes the information you're trying to recall.")]
    public string Query { get; init; } = string.Empty;

    /// <summary>
    /// Optional category or namespace to narrow the search.
    /// </summary>
    [ToolParameter("Optional category or namespace to narrow the search (e.g., 'preferences', 'facts', 'context', 'user_info'). Leave empty to search all categories.")]
    public string? Category { get; init; }

    /// <summary>
    /// Maximum number of memory entries to return.
    /// </summary>
    [ToolParameter("Maximum number of memory entries to return (default: 5, max: 50). Higher values retrieve more context but may include less relevant results.")]
    public int MaxResults { get; init; } = 5;
}

/// <summary>
/// Searches the agent's long-term memory for past information, user preferences,
/// or learned facts. Memory is persisted across conversations, making this tool
/// useful for recalling user-specific details, historical context, and previously
/// stored information.
/// </summary>
public sealed class MemorySearchTool : ToolBase<MemorySearchParams>
{
    public override string Name => "memory_search";
    public override string Description =>
        "Search long-term memory for stored information about the user, " +
        "past conversations, preferences, or learned facts. " +
        "Use this to recall user-specific details like names, preferences, " +
        "settings, or any information that was previously stored with memory_store. " +
        "Memory persists across conversations.";

    public override Task<ToolResult> ExecuteAsync(
        MemorySearchParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual memory store query
        return Task.FromResult(ToolResult.FromSuccess(
            $"Memory search for '{parameters.Query}' (category={parameters.Category ?? "(any)"}, maxResults={parameters.MaxResults}):\n" +
            "[Note: Long-term memory is not configured. Implement a memory store to enable this tool.]"));
    }
}
