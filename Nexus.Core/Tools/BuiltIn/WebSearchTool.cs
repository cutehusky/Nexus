using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the web_search tool.
/// The LLM specifies a search query and optional result count.
/// </summary>
public sealed record WebSearchParams : IToolParameter
{
    /// <summary>
    /// The web search query string.
    /// </summary>
    [ToolParameter("The search query to look up on the web. Use concise, keyword-focused queries for best results.")]
    public string Query { get; init; } = string.Empty;

    /// <summary>
    /// Maximum number of search results to return.
    /// </summary>
    [ToolParameter("Maximum number of search result snippets to return (1-20, default: 5). Higher values increase response time.")]
    public int MaxResults { get; init; } = 5;
}

/// <summary>
/// Performs a web search and returns relevant result snippets with URLs.
/// Requires a configured search provider (e.g., Tavily, Bing, Google, Brave).
/// The LLM uses this tool to fetch up-to-date information from the internet.
/// </summary>
public sealed class WebSearchTool : ToolBase<WebSearchParams>
{
    public override string Name => "web_search";
    public override string Description =>
        "Search the web for current information relevant to the user's query. " +
        "Returns a list of result snippets with titles, summaries, and source URLs. " +
        "Use this when you need facts, news, or data outside your training knowledge, " +
        "or when the user explicitly asks you to look something up online.";

    public override Task<ToolResult> ExecuteAsync(
        WebSearchParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual search API call (e.g., Tavily, Bing, Google, Brave)
        return Task.FromResult(ToolResult.FromSuccess(
            $"Web search for '{parameters.Query}' (maxResults={parameters.MaxResults}):\n" +
            "[Note: Web search is not configured. Implement a search provider to enable this tool.]"));
    }
}
