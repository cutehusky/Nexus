using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the web_fetch tool.
/// The LLM specifies a URL and optional character limit for the fetched content.
/// </summary>
public sealed record WebFetchParams : IToolParameter
{
    /// <summary>
    /// The URL to fetch content from.
    /// </summary>
    [ToolParameter("The complete URL (including protocol, e.g., https://) to fetch content from. Supports HTTP and HTTPS.")]
    public string Url { get; init; } = string.Empty;

    /// <summary>
    /// Maximum number of characters to return from the fetched content.
    /// </summary>
    [ToolParameter("Maximum number of characters to return in the response (default: 8000, max: 100000). Use lower values for faster responses.")]
    public int MaxLength { get; init; } = 8000;
}

/// <summary>
/// Fetches and returns the text content of a web page or API endpoint at the given URL.
/// Strips HTML tags and returns readable text. Useful for retrieving documentation,
/// articles, API responses, or any web-hosted content the LLM needs to read.
/// </summary>
public sealed class WebFetchTool : ToolBase<WebFetchParams>
{
    public override string Name => "web_fetch";
    public override string Description =>
        "Fetch the readable text content from a web page or API endpoint. " +
        "Returns the raw text content up to maxLength characters. " +
        "Use this when you need to read the contents of a specific URL, " +
        "such as documentation pages, articles, or API responses.";

    public override Task<ToolResult> ExecuteAsync(
        WebFetchParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual HTTP fetch
        return Task.FromResult(ToolResult.FromSuccess(
            $"Fetch URL '{parameters.Url}' (maxLength={parameters.MaxLength}):\n" +
            "[Note: Web fetch is not configured. Implement an HTTP client to enable this tool.]"));
    }
}
