using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools;

// ════════════════════════════════════════════════════════════════════
// Built-in Tools for the Nexus Agent Framework
//
// Each tool follows the ToolBase<T> pattern with:
//   - A parameter record class implementing IToolParameter
//   - A tool class overriding Name, Description, and ExecuteAsync
//
// These are "built-in" stubs — actual implementations (e.g., HTTP calls,
// DB queries, file I/O) should be injected or overridden in production.
// ════════════════════════════════════════════════════════════════════

// ════════════════════════════════════════════════════════════════════
// 1. Web Search
// ════════════════════════════════════════════════════════════════════

public sealed record WebSearchParams : IToolParameter
{
    [ToolParameter("The search query to look up on the web")]
    public string Query { get; init; } = string.Empty;

    [ToolParameter("Maximum number of search results to return (default: 5)")]
    public int MaxResults { get; init; } = 5;
}

/// <summary>Performs a web search and returns relevant results. Requires a configured search provider.</summary>
public sealed class WebSearchTool : ToolBase<WebSearchParams>
{
    public override string Name => "web_search";
    public override string Description => "Search the web for information relevant to the user's query. Returns a list of result snippets with URLs.";

    public override Task<ToolResult> ExecuteAsync(WebSearchParams parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual search API call (e.g., Bing, Google, Tavily, Brave)
        return Task.FromResult(ToolResult.FromSuccess(
            $"Web search for '{parameters.Query}' (maxResults={parameters.MaxResults}):\n" +
            "[Note: Web search is not configured. Implement a search provider to enable this tool.]"));
    }
}

// ════════════════════════════════════════════════════════════════════
// 2. Web Fetch (URL content retrieval)
// ════════════════════════════════════════════════════════════════════

public sealed record WebFetchParams : IToolParameter
{
    [ToolParameter("The URL to fetch content from")]
    public string Url { get; init; } = string.Empty;

    [ToolParameter("Maximum number of characters to return (default: 8000)")]
    public int MaxLength { get; init; } = 8000;
}

/// <summary>Fetches and returns the text content of a web page at the given URL.</summary>
public sealed class WebFetchTool : ToolBase<WebFetchParams>
{
    public override string Name => "web_fetch";
    public override string Description => "Fetch the content of a web page or API endpoint. Returns the raw text content up to maxLength characters.";

    public override Task<ToolResult> ExecuteAsync(WebFetchParams parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual HTTP fetch
        return Task.FromResult(ToolResult.FromSuccess(
            $"Fetch URL '{parameters.Url}' (maxLength={parameters.MaxLength}):\n" +
            "[Note: Web fetch is not configured. Implement an HTTP client to enable this tool.]"));
    }
}

// ════════════════════════════════════════════════════════════════════
// 3. RAG (Retrieval-Augmented Generation) — knowledge base search
// ════════════════════════════════════════════════════════════════════

public sealed record RagSearchParams : IToolParameter
{
    [ToolParameter("The search query to look up in the knowledge base")]
    public string Query { get; init; } = string.Empty;

    [ToolParameter("Optional knowledge base / collection name to search (default: 'default')")]
    public string Collection { get; init; } = "default";

    [ToolParameter("Maximum number of document chunks to retrieve (default: 3)")]
    public int MaxChunks { get; init; } = 3;

    [ToolParameter("Minimum similarity score threshold (0.0 to 1.0, default: 0.5)")]
    public double MinScore { get; init; } = 0.5;
}

/// <summary>Searches a vector/knowledge base for documents relevant to the query. Requires a configured RAG provider (e.g., Chroma, Pinecone, Qdrant).</summary>
public sealed class RagSearchTool : ToolBase<RagSearchParams>
{
    public override string Name => "rag_search";
    public override string Description => "Search the knowledge base for information relevant to the query. Use this when you need facts, documentation, or learned information that may not be in your training data.";

    public override Task<ToolResult> ExecuteAsync(RagSearchParams parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual vector DB / RAG query
        return Task.FromResult(ToolResult.FromSuccess(
            $"RAG search for '{parameters.Query}' in collection '{parameters.Collection}' (maxChunks={parameters.MaxChunks}, minScore={parameters.MinScore}):\n" +
            "[Note: RAG is not configured. Implement a vector store provider to enable this tool.]"));
    }
}

// ════════════════════════════════════════════════════════════════════
// 4. Long-Term Memory — search
// ════════════════════════════════════════════════════════════════════

public sealed record MemorySearchParams : IToolParameter
{
    [ToolParameter("The query to search memory for")]
    public string Query { get; init; } = string.Empty;

    [ToolParameter("Optional category/namespace to narrow the search")]
    public string? Category { get; init; }

    [ToolParameter("Maximum number of memory entries to return (default: 5)")]
    public int MaxResults { get; init; } = 5;
}

/// <summary>Searches the agent's long-term memory for past information, user preferences, or learned facts.</summary>
public sealed class MemorySearchTool : ToolBase<MemorySearchParams>
{
    public override string Name => "memory_search";
    public override string Description => "Search long-term memory for stored information about the user, past conversations, preferences, or learned facts.";

    public override Task<ToolResult> ExecuteAsync(MemorySearchParams parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual memory store query
        return Task.FromResult(ToolResult.FromSuccess(
            $"Memory search for '{parameters.Query}' (category={parameters.Category ?? "(any)"}, maxResults={parameters.MaxResults}):\n" +
            "[Note: Long-term memory is not configured. Implement a memory store to enable this tool.]"));
    }
}

// ════════════════════════════════════════════════════════════════════
// 5. Long-Term Memory — store/update
// ════════════════════════════════════════════════════════════════════

public sealed record MemoryStoreParams : IToolParameter
{
    [ToolParameter("A unique key for the memory entry (e.g., 'user_preference_timezone')")]
    public string Key { get; init; } = string.Empty;

    [ToolParameter("The value/content to store")]
    public string Value { get; init; } = string.Empty;

    [ToolParameter("Optional category/namespace (e.g., 'preferences', 'facts', 'context')")]
    public string? Category { get; init; }

    [ToolParameter("Whether to overwrite an existing entry with the same key (default: true)")]
    public bool Overwrite { get; init; } = true;
}

/// <summary>Stores or updates information in the agent's long-term memory. Use this to remember user preferences, facts, or context for future conversations.</summary>
public sealed class MemoryStoreTool : ToolBase<MemoryStoreParams>
{
    public override string Name => "memory_store";
    public override string Description => "Store or update a piece of information in long-term memory. Use this to remember user preferences, important facts, or context across conversations.";

    public override Task<ToolResult> ExecuteAsync(MemoryStoreParams parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual memory store write
        return Task.FromResult(ToolResult.FromSuccess(
            $"Memory store: key='{parameters.Key}', category={parameters.Category ?? "(none)"}, overwrite={parameters.Overwrite}\n" +
            $"Value: {parameters.Value}\n" +
            "[Note: Long-term memory is not configured. Implement a memory store to enable this tool.]"));
    }
}

// ════════════════════════════════════════════════════════════════════
// 6. File Storage — read
// ════════════════════════════════════════════════════════════════════

public sealed record FileReadParams : IToolParameter
{
    [ToolParameter("Path to the file to read")]
    public string Path { get; init; } = string.Empty;

    [ToolParameter("Optional encoding (default: 'utf-8')")]
    public string Encoding { get; init; } = "utf-8";
}

/// <summary>Reads the content of a file from the accessible file system or file store.</summary>
public sealed class FileReadTool : ToolBase<FileReadParams>
{
    public override string Name => "file_read";
    public override string Description => "Read the content of a file. Use this when you need to access stored documents, data files, or configuration.";

    public override Task<ToolResult> ExecuteAsync(FileReadParams parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual file read (with sandboxing for security)
        return Task.FromResult(ToolResult.FromSuccess(
            $"File read: path='{parameters.Path}', encoding={parameters.Encoding}\n" +
            "[Note: File system access is not configured. Implement a file store provider to enable this tool.]"));
    }
}

// ════════════════════════════════════════════════════════════════════
// 7. File Storage — write
// ════════════════════════════════════════════════════════════════════

public sealed record FileWriteParams : IToolParameter
{
    [ToolParameter("Path where to write the file")]
    public string Path { get; init; } = string.Empty;

    [ToolParameter("The content to write to the file")]
    public string Content { get; init; } = string.Empty;

    [ToolParameter("Optional encoding (default: 'utf-8')")]
    public string Encoding { get; init; } = "utf-8";

    [ToolParameter("Whether to overwrite if the file exists (default: false)")]
    public bool Overwrite { get; init; }
}

/// <summary>Writes content to a file in the accessible file system or file store.</summary>
public sealed class FileWriteTool : ToolBase<FileWriteParams>
{
    public override string Name => "file_write";
    public override string Description => "Write content to a file. Use this to save generated documents, code, data exports, or notes.";

    public override Task<ToolResult> ExecuteAsync(FileWriteParams parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual file write (with sandboxing for security)
        return Task.FromResult(ToolResult.FromSuccess(
            $"File write: path='{parameters.Path}', encoding={parameters.Encoding}, overwrite={parameters.Overwrite}\n" +
            $"Content length: {parameters.Content.Length} characters\n" +
            "[Note: File system access is not configured. Implement a file store provider to enable this tool.]"));
    }
}

// ════════════════════════════════════════════════════════════════════
// 8. Skill/Plugin execution
// ════════════════════════════════════════════════════════════════════

public sealed record SkillExecuteParams : IToolParameter
{
    [ToolParameter("The name of the skill or plugin to execute")]
    public string SkillName { get; init; } = string.Empty;

    [ToolParameter("JSON-serialized input parameters for the skill")]
    public string Input { get; init; } = "{}";
}

/// <summary>Executes a named skill, plugin, or extension. Skills are registered capabilities that extend the agent's functionality.</summary>
public sealed class SkillExecuteTool : ToolBase<SkillExecuteParams>
{
    public override string Name => "skill_execute";
    public override string Description => "Execute a named skill or plugin. Skills extend the agent's capabilities — use this when you need to perform specialized operations not covered by other tools.";

    public override Task<ToolResult> ExecuteAsync(SkillExecuteParams parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual skill registry lookup + execution
        return Task.FromResult(ToolResult.FromSuccess(
            $"Skill execute: name='{parameters.SkillName}', input={parameters.Input}\n" +
            "[Note: Skill registry is not configured. Register skills to enable this tool.]"));
    }
}

// ════════════════════════════════════════════════════════════════════
// 9. Calculator (evaluate math expressions)
// ════════════════════════════════════════════════════════════════════

public sealed record CalculateParams : IToolParameter
{
    [ToolParameter("The arithmetic expression to evaluate (e.g., '2 + 2', '(150 * 3.14) / 100', 'sqrt(144)')")]
    public string Expression { get; init; } = string.Empty;
}

/// <summary>Evaluates mathematical expressions safely using a data table computation engine.</summary>
public sealed class CalculateTool : ToolBase<CalculateParams>
{
    public override string Name => "calculate";
    public override string Description => "Evaluate a mathematical expression. Supports basic arithmetic (+, -, *, /), parentheses, and common functions like sqrt().";

    public override Task<ToolResult> ExecuteAsync(CalculateParams parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Expression))
                return Task.FromResult(ToolResult.FromError("No expression provided."));

            var table = new System.Data.DataTable();
            var result = table.Compute(parameters.Expression, null);
            return Task.FromResult(ToolResult.FromSuccess($"{parameters.Expression} = {result}"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Calculation error: {ex.Message}"));
        }
    }
}

// ════════════════════════════════════════════════════════════════════
// 10. Date/Time (get current date, time, or timestamp)
// ════════════════════════════════════════════════════════════════════

public sealed record DateTimeParams : IToolParameter
{
    [ToolParameter("The format to return: 'utc' (default), 'local', 'unix', 'iso', 'date', 'time'")]
    public string Format { get; init; } = "utc";

    [ToolParameter("Optional timezone identifier (e.g., 'America/New_York', 'Asia/Tokyo'). Only used with 'local' or 'iso' format.")]
    public string? Timezone { get; init; }
}

/// <summary>Returns the current date and time in various formats. Useful when the agent needs to know the current time, date, or timestamp.</summary>
public sealed class DateTimeTool : ToolBase<DateTimeParams>
{
    public override string Name => "datetime";
    public override string Description => "Get the current date and time. Supports UTC, local, Unix timestamp, ISO 8601, date-only, and time-only formats.";

    public override Task<ToolResult> ExecuteAsync(DateTimeParams parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var result = parameters.Format?.ToLowerInvariant() switch
        {
            "local" => parameters.Timezone != null
                ? $"Current time ({parameters.Timezone}): {TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, parameters.Timezone):yyyy-MM-dd HH:mm:ss}"
                : $"Current local time: {now.ToLocalTime():yyyy-MM-dd HH:mm:ss}",
            "unix" => $"Unix timestamp: {new DateTimeOffset(now).ToUnixTimeSeconds()}",
            "iso" => parameters.Timezone != null
                ? $"ISO 8601: {TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, parameters.Timezone):O}"
                : $"ISO 8601: {now:O}",
            "date" => $"Current date: {now:yyyy-MM-dd}",
            "time" => $"Current time (UTC): {now:HH:mm:ss}",
            _ => $"Current UTC time: {now:yyyy-MM-dd HH:mm:ss} UTC"
        };

        return Task.FromResult(ToolResult.FromSuccess(result));
    }
}

// ════════════════════════════════════════════════════════════════════
// 11. Confirmation (interrupt-based user confirmation)
// ════════════════════════════════════════════════════════════════════

public sealed record ConfirmParams : IToolParameter
{
    [ToolParameter("The action or decision that needs user confirmation")]
    public string Prompt { get; init; } = string.Empty;

    [ToolParameter("Optional details or context to show the user")]
    public string? Details { get; init; }
}

/// <summary>
/// Pauses the agent to request user confirmation before proceeding with an action.
/// Returns a <see cref="ToolResult.FromInterrupt"/> that the agent runtime will
/// surface to the client for human resolution.
/// </summary>
public sealed class ConfirmTool : ToolBase<ConfirmParams>
{
    public override string Name => "confirm";
    public override string Description => "Request user confirmation before proceeding with an action. Use this when you need human approval for sensitive operations like sending messages, modifying data, or making irreversible changes.";

    public override Task<ToolResult> ExecuteAsync(ConfirmParams parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        var interrupt = new Interrupt
        {
            Id = Guid.NewGuid().ToString("N"),
            Reason = InterruptReasons.Confirmation,
            Message = $"{parameters.Prompt}\n{(parameters.Details != null ? $"\nDetails: {parameters.Details}" : "")}",
            ToolCallId = toolCallId,
        };

        return Task.FromResult(ToolResult.FromInterrupt(
            interrupt,
            $"Awaiting confirmation: {parameters.Prompt}"));
    }
}

// ════════════════════════════════════════════════════════════════════
// Helper: Register all built-in tools at once
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// Provides a convenient way to register all built-in tools into a <see cref="ToolCollection"/>.
/// </summary>
public static class BuiltInTools
{
    /// <summary>
    /// Registers all built-in tools into the given <paramref name="collection"/>.
    /// Skips tools that are already registered (no duplicates).
    /// </summary>
    /// <param name="collection">The tool collection to register into.</param>
    /// <returns>The same collection for chaining.</returns>
    public static ToolCollection RegisterAll(ToolCollection collection)
    {
        collection.Register(new WebSearchTool());
        collection.Register(new WebFetchTool());
        collection.Register(new RagSearchTool());
        collection.Register(new MemorySearchTool());
        collection.Register(new MemoryStoreTool());
        collection.Register(new FileReadTool());
        collection.Register(new FileWriteTool());
        collection.Register(new SkillExecuteTool());
        collection.Register(new CalculateTool());
        collection.Register(new DateTimeTool());
        collection.Register(new ConfirmTool());
        return collection;
    }

    /// <summary>
    /// Creates a new <see cref="ToolCollection"/> pre-populated with all built-in tools.
    /// </summary>
    public static ToolCollection CreateCollection()
    {
        var collection = new ToolCollection();
        RegisterAll(collection);
        return collection;
    }
}
