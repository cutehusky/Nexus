using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the file_write tool.
/// The LLM specifies the path, content, encoding, and overwrite behavior.
/// </summary>
public sealed record FileWriteParams : IToolParameter
{
    /// <summary>
    /// Path where to write the file.
    /// </summary>
    [ToolParameter("Path where to write the file. Can be absolute or relative to the workspace root. Parent directories will be created automatically.")]
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// The content to write to the file.
    /// </summary>
    [ToolParameter("The full content to write to the file. Provide the complete file content, not just changes.")]
    public string Content { get; init; } = string.Empty;

    /// <summary>
    /// Optional encoding for the file.
    /// </summary>
    [ToolParameter("File encoding to use when writing (default: 'utf-8'). Common alternatives: 'ascii', 'utf-16'.")]
    public string Encoding { get; init; } = "utf-8";

    /// <summary>
    /// Whether to overwrite if the file exists.
    /// </summary>
    [ToolParameter("Whether to overwrite the file if it already exists (default: false). Set to true to replace existing files.")]
    public bool Overwrite { get; init; }
}

/// <summary>
/// Writes content to a file in the accessible file system or file store.
/// Useful for saving generated documents, source code, data exports,
/// configuration files, or notes. Supports optional overwrite control.
/// </summary>
public sealed class FileWriteTool : ToolBase<FileWriteParams>
{
    public override string Name => "file_write";
    public override string Description =>
        "Write content to a file in the file system. " +
        "Use this to save generated documents, source code, data exports, " +
        "configuration files, or notes. Supports creating new files and " +
        "optionally overwriting existing ones. Content is written using " +
        "the specified encoding.";

    public override Task<ToolResult> ExecuteAsync(
        FileWriteParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual file write (with sandboxing for security)
        return Task.FromResult(ToolResult.FromSuccess(
            $"File write: path='{parameters.Path}', encoding={parameters.Encoding}, overwrite={parameters.Overwrite}\n" +
            $"Content length: {parameters.Content.Length} characters\n" +
            "[Note: File system access is not configured. Implement a file store provider to enable this tool.]"));
    }
}
