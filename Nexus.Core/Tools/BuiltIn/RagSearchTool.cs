using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the rag_search tool.
/// The LLM specifies a search query against a knowledge base / vector store.
/// </summary>
public sealed record RagSearchParams : IToolParameter
{
    /// <summary>
    /// The search query to look up in the knowledge base.
    /// </summary>
    [ToolParameter("The natural language query to search for in the knowledge base. Semantic search is used, so phrasing matters.")]
    public string Query { get; init; } = string.Empty;

    /// <summary>
    /// Optional knowledge base / collection name to search.
    /// </summary>
    [ToolParameter("The knowledge base or collection name to search within (default: 'default'). Use specific collection names to scope the search.")]
    public string Collection { get; init; } = "default";

    /// <summary>
    /// Maximum number of document chunks to retrieve.
    /// </summary>
    [ToolParameter("Maximum number of relevant document chunks to retrieve (default: 3, max: 20). Higher values provide more context but increase token usage.")]
    public int MaxChunks { get; init; } = 3;

    /// <summary>
    /// Minimum similarity score threshold (0.0 to 1.0).
    /// </summary>
    [ToolParameter("Minimum relevance score threshold (0.0 to 1.0, default: 0.5). Only chunks scoring above this threshold are returned.")]
    public double MinScore { get; init; } = 0.5;
}

/// <summary>
/// Searches a vector or knowledge base for document chunks relevant to the query.
/// Uses semantic similarity to find the most pertinent information.
/// Requires a configured RAG provider (e.g., Chroma, Pinecone, Qdrant, pgvector).
/// </summary>
public sealed class RagSearchTool : ToolBase<RagSearchParams>
{
    public override string Name => "rag_search";
    public override string Description =>
        "Search the knowledge base for information relevant to the query. " +
        "Use this when you need facts, documentation, or learned information " +
        "that may not be in your training data. Returns relevant document chunks " +
        "with similarity scores. Combine with other tools for comprehensive answers.";

    public override Task<ToolResult> ExecuteAsync(
        RagSearchParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual vector DB / RAG query
        return Task.FromResult(ToolResult.FromSuccess(
            $"RAG search for '{parameters.Query}' in collection '{parameters.Collection}' " +
            $"(maxChunks={parameters.MaxChunks}, minScore={parameters.MinScore}):\n" +
            "[Note: RAG is not configured. Implement a vector store provider to enable this tool.]"));
    }
}
