using System.Collections.Generic;

namespace Nexus.Core.Tools.Mcp;

/// <summary>
/// Configuration for connecting to an MCP (Model Context Protocol) server.
/// Supports two transport modes:
/// <list type="bullet">
///   <item><description><b>Stdio</b> — spawns a local process and communicates via stdin/stdout</description></item>
///   <item><description><b>SSE</b> — connects to a remote server via HTTP Server-Sent Events</description></item>
/// </list>
/// </summary>
public sealed record McpServerConfig
{
    // ── Identification ──

    /// <summary>A unique name for this MCP server connection.</summary>
    public string Name { get; init; } = string.Empty;

    // ── Stdio transport ──

    /// <summary>The command to execute (e.g., "node", "python", "dotnet").</summary>
    public string? Command { get; init; }

    /// <summary>Arguments passed to the command.</summary>
    public IReadOnlyList<string> Args { get; init; } = [];

    /// <summary>Environment variables for the child process.</summary>
    public IReadOnlyDictionary<string, string>? Env { get; init; }

    // ── SSE (HTTP) transport ──

    /// <summary>The URL of the remote MCP SSE endpoint (e.g., "https://api.example.com/mcp").</summary>
    public string? Url { get; init; }

    /// <summary>Optional HTTP headers to send with requests (e.g., Authorization).</summary>
    public IReadOnlyDictionary<string, string>? Headers { get; init; }

    // ── Common ──

    /// <summary>Maximum time in seconds to wait for responses (default: 60).</summary>
    public int TimeoutSeconds { get; init; } = 60;

    /// <summary>Whether this server connection is disabled.</summary>
    public bool Disabled { get; init; }

    /// <summary>Whether this is a stdio transport (vs SSE).</summary>
    public bool IsStdio => Command != null;

    /// <summary>Whether this is an SSE transport.</summary>
    public bool IsSse => Url != null;

    /// <summary>
    /// When <c>true</c>, tool calls to this MCP server require explicit user approval
    /// before execution. The agent will emit an interrupt with <c>tool_call</c> reason,
    /// allowing the UI to display the parameters for review/editing before the tool is
    /// actually invoked.
    /// When <c>false</c> (default), the tool executes directly without user intervention.
    /// </summary>
    public bool RequiresApproval { get; init; }
}
