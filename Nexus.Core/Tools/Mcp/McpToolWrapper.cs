using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.LLM;

namespace Nexus.Core.Tools.Mcp;

/// <summary>
/// Wraps a tool exposed by an MCP server as an <see cref="ITool"/> that the Nexus agent
/// can invoke. Each MCP tool becomes a separate <see cref="McpToolWrapper"/> instance,
/// registered in the agent's <see cref="ToolCollection"/>.
///
/// When invoked, the wrapper sends a JSON-RPC <c>tools/call</c> request to the MCP server
/// and maps the response to a <see cref="ToolResult"/>.
/// </summary>
public sealed class McpToolWrapper : ITool
{
    private readonly McpTransport _transport;
    private readonly string _mcpToolName;
    private readonly string _mcpToolDescription;
    private readonly Dictionary<string, object>? _mcpInputSchema;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>
    /// Initializes a new <see cref="McpToolWrapper"/>.
    /// </summary>
    /// <param name="transport">The connected MCP transport.</param>
    /// <param name="toolName">The name of the tool on the MCP server.</param>
    /// <param name="description">The tool's description.</param>
    /// <param name="inputSchema">Optional JSON Schema for the tool's input parameters.</param>
    public McpToolWrapper(
        McpTransport transport,
        string toolName,
        string description,
        Dictionary<string, object>? inputSchema = null)
    {
        _transport = transport;
        _mcpToolName = toolName;
        _mcpToolDescription = description;
        _mcpInputSchema = inputSchema;
    }

    /// <summary>
    /// The tool name, prefixed with "mcp_" to distinguish it from local tools and
    /// avoid naming collisions.
    /// </summary>
    public string Name => $"mcp_{_mcpToolName}";

    /// <summary>
    /// The tool description, annotated with the MCP server source.
    /// </summary>
    public string Description => _mcpToolDescription;

    /// <inheritdoc />
    public async Task<ToolResult> ExecuteAsync(
        string parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // Parse the JSON parameters
            JsonElement argsElement;
            if (string.IsNullOrWhiteSpace(parameters) || parameters == "{}")
            {
                argsElement = JsonSerializer.SerializeToDocument(new { }).RootElement;
            }
            else
            {
                using var doc = JsonDocument.Parse(parameters);
                argsElement = doc.RootElement.Clone();
            }

            // Build the tools/call request params
            var callParams = JsonSerializer.SerializeToDocument(new
            {
                name = _mcpToolName,
                arguments = argsElement
            }).RootElement;

            // Send tools/call request
            var result = await _transport.SendRequestAsync("tools/call", callParams, cancellationToken);

            // Parse the result
            if (result.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
            {
                var textParts = new List<string>();
                var isError = false;

                // Check for isError
                if (result.TryGetProperty("isError", out var isErrProp) && isErrProp.ValueKind == JsonValueKind.True)
                    isError = true;

                foreach (var item in content.EnumerateArray())
                {
                    if (item.TryGetProperty("type", out var typeProp))
                    {
                        var type = typeProp.GetString();
                        if (type == "text" && item.TryGetProperty("text", out var textProp))
                        {
                            textParts.Add(textProp.GetString() ?? "");
                        }
                        else if (type == "resource" && item.TryGetProperty("resource", out var resourceProp))
                        {
                            textParts.Add(resourceProp.GetRawText());
                        }
                    }
                }

                var combined = string.Join("\n", textParts);

                return isError
                    ? ToolResult.FromError(combined)
                    : ToolResult.FromSuccess(combined);
            }

            return ToolResult.FromSuccess(result.GetRawText());
        }
        catch (McpException ex)
        {
            return ToolResult.FromError($"MCP tool '{_mcpToolName}' error: {ex.Message}");
        }
        catch (JsonException ex)
        {
            return ToolResult.FromError($"Failed to parse parameters for MCP tool '{_mcpToolName}': {ex.Message}");
        }
        catch (OperationCanceledException)
        {
            return ToolResult.FromError($"MCP tool '{_mcpToolName}' was cancelled.");
        }
        catch (Exception ex)
        {
            return ToolResult.FromError($"Unexpected error in MCP tool '{_mcpToolName}': {ex.Message}");
        }
    }

    /// <inheritdoc />
    public LlmToolDefinition ToToolDefinition()
    {
        return new LlmToolDefinition
        {
            Name = Name,
            Description = Description,
            Parameters = _mcpInputSchema ?? new Dictionary<string, object>
            {
                ["type"] = "object",
                ["properties"] = new Dictionary<string, object>()
            }
        };
    }
}
