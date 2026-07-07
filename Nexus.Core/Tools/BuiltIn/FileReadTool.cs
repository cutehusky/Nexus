using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the file_read tool.
/// The LLM specifies a file path and optional encoding.
/// </summary>
public sealed record FileReadParams : IToolParameter
{
    /// <summary>
    /// Path to the file to read.
    /// </summary>
    [ToolParameter("Path to the file to read. Can be absolute or relative to the workspace root. Supports forward and backward slashes.")]
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// Optional encoding for the file.
    /// </summary>
    [ToolParameter("File encoding to use when reading (default: 'utf-8'). Common alternatives: 'ascii', 'utf-16', 'latin1'.")]
    public string Encoding { get; init; } = "utf-8";
}

/// <summary>
/// Reads the content of a file from the accessible file system or file store.
/// Returns the full text content of the specified file. Useful for accessing
/// stored documents, source code, configuration files, data files, or any
/// file the agent has access to.
/// </summary>
public sealed class FileReadTool : ToolBase<FileReadParams>
{
    public override string Name => "file_read";
    public override string Description =>
        "Read the content of a file from the file system. " +
        "Use this when you need to access stored documents, source code, " +
        "configuration files, data files, or any other file content. " +
        "Returns the full text content using the specified encoding.";

    public override Task<ToolResult> ExecuteAsync(
        FileReadParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual file read (with sandboxing for security)
        return Task.FromResult(ToolResult.FromSuccess(
            $"File read: path='{parameters.Path}', encoding={parameters.Encoding}\n" +
            "[Note: File system access is not configured. Implement a file store provider to enable this tool.]"));
    }
}
