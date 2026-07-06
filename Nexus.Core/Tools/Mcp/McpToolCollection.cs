using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nexus.Core.Tools.Mcp;

/// <summary>
/// Creates a <see cref="ToolCollection"/> populated with tools discovered from one or more
/// MCP servers. Each MCP server is configured via <see cref="McpServerConfig"/> and exposes
/// its tools as <see cref="McpToolWrapper"/> instances.
///
/// Usage:
/// <code>
/// // Stdio transport (local process)
/// var mcpTools = await McpToolCollection.FromConfigAsync(new McpServerConfig
/// {
///     Name = "weather",
///     Command = "node",
///     Args = ["/path/to/weather-server/build/index.js"],
///     Env = new Dictionary<string, string> { ["API_KEY"] = "..." }
/// });
///
/// // SSE transport (remote server)
/// var mcpTools2 = await McpToolCollection.FromConfigAsync(new McpServerConfig
/// {
///     Name = "remote-tools",
///     Url = "https://api.example.com/mcp",
///     Headers = new Dictionary<string, string> { ["Authorization"] = "Bearer ..." }
/// });
///
/// // Merge into an existing ToolCollection
/// foreach (var tool in mcpTools)
///     myCollection.Register(tool);
/// </code>
/// </summary>
public static class McpToolCollection
{
    /// <summary>
    /// Connects to an MCP server and returns a <see cref="ToolCollection"/> containing
    /// all tools exposed by that server.
    /// </summary>
    /// <param name="config">The MCP server configuration.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="ToolCollection"/> with the discovered MCP tools.</returns>
    public static async Task<ToolCollection> FromConfigAsync(
        McpServerConfig config,
        CancellationToken cancellationToken = default)
    {
        if (config.Disabled)
            return new ToolCollection();

        var transport = await McpTransport.ConnectAsync(config, cancellationToken);
        var collection = new ToolCollection();

        try
        {
            // Discover tools via tools/list
            var listResult = await transport.SendRequestAsync("tools/list", null, cancellationToken);
            var tools = ParseToolList(listResult);

            foreach (var (name, description, inputSchema) in tools)
            {
                var wrapper = new McpToolWrapper(
                    transport, name, description, inputSchema,
                    requiresApproval: config.RequiresApproval);
                collection.Register(wrapper);
            }
        }
        catch (Exception ex)
        {
            throw new McpException(
                $"Failed to discover tools from MCP server '{config.Name}': {ex.Message}",
                "discovery_failed");
        }

        return collection;
    }

    /// <summary>
    /// Connects to multiple MCP servers and merges all their tools into a single
    /// <see cref="ToolCollection"/>.
    /// </summary>
    /// <param name="configs">The MCP server configurations.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A merged <see cref="ToolCollection"/> with tools from all servers.</returns>
    public static async Task<ToolCollection> FromConfigsAsync(
        IEnumerable<McpServerConfig> configs,
        CancellationToken cancellationToken = default)
    {
        var merged = new ToolCollection();

        foreach (var config in configs)
        {
            if (config.Disabled)
                continue;

            var serverTools = await FromConfigAsync(config, cancellationToken);
            foreach (var tool in serverTools)
            {
                merged.Register(tool);
            }
        }

        return merged;
    }

    /// <summary>
    /// Parses the result of a <c>tools/list</c> request and extracts tool definitions.
    /// </summary>
    private static List<(string Name, string Description, Dictionary<string, object>? InputSchema)> ParseToolList(
        JsonElement result)
    {
        var tools = new List<(string, string, Dictionary<string, object>?)>();

        if (!result.TryGetProperty("tools", out var toolsArray) || toolsArray.ValueKind != JsonValueKind.Array)
            return tools;

        foreach (var tool in toolsArray.EnumerateArray())
        {
            var name = tool.TryGetProperty("name", out var n) ? n.GetString() ?? "unknown" : "unknown";
            var description = tool.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "";

            Dictionary<string, object>? inputSchema = null;
            if (tool.TryGetProperty("inputSchema", out var schema))
            {
                inputSchema = JsonSerializer.Deserialize<Dictionary<string, object>>(schema.GetRawText());
            }

            tools.Add((name, description, inputSchema));
        }

        return tools;
    }
}
