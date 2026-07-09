using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the file_list tool.
/// The LLM specifies a directory path and whether to list recursively.
/// </summary>
public sealed record FileListParams : IToolParameter
{
    /// <summary>
    /// Path to the directory to list.
    /// </summary>
    [ToolParameter("Path to the directory to list. Can be absolute or relative to the workspace root.")]
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// Whether to list files recursively.
    /// </summary>
    [ToolParameter("Whether to list files recursively (default: false). When true, shows all nested files and directories. When false, only shows top-level contents.")]
    public bool Recursive { get; init; }
}

/// <summary>
/// Lists files and directories within the specified directory.
/// Useful for exploring project structure, discovering file locations,
/// and understanding directory layouts before performing other file operations.
/// Supports both flat (top-level only) and recursive listing.
/// </summary>
public sealed class FileListTool : ToolBase<FileListParams>
{
    public override string Name => "file_list";
    public override string Description =>
        "List files and directories in a specified path. " +
        "Use this when you need to explore project structure, discover file locations, " +
        "or understand directory layouts. Supports flat (top-level only) and recursive listing. " +
        "Results show file paths and a summary of total files/directories found.";

    public override Task<ToolResult> ExecuteAsync(
        FileListParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Path))
                return Task.FromResult(ToolResult.FromError("Path is required. Please specify a directory to list."));

            var fullPath = System.IO.Path.GetFullPath(parameters.Path);

            if (!Directory.Exists(fullPath))
                return Task.FromResult(ToolResult.FromError($"Directory not found: '{fullPath}'. Please verify the path exists."));

            var option = parameters.Recursive
                ? SearchOption.AllDirectories
                : SearchOption.TopDirectoryOnly;

            var directories = Directory.GetDirectories(fullPath, "*", option)
                .OrderBy(d => d)
                .ToList();

            var files = Directory.GetFiles(fullPath, "*", option)
                .OrderBy(f => f)
                .ToList();

            var result = new System.Text.StringBuilder();
            result.AppendLine($"Directory listing for: {fullPath}");
            result.AppendLine($"  (recursive: {parameters.Recursive})");
            result.AppendLine();

            if (directories.Count == 0 && files.Count == 0)
            {
                result.AppendLine("  (empty directory)");
            }
            else
            {
                foreach (var dir in directories)
                    result.AppendLine($"  📁 {dir}");

                foreach (var file in files)
                    result.AppendLine($"  📄 {file}");
            }

            result.AppendLine();
            result.AppendLine($"Summary: {directories.Count} director{(directories.Count == 1 ? "y" : "ies")}, {files.Count} file{(files.Count == 1 ? "" : "s")}");

            return Task.FromResult(ToolResult.FromSuccess(result.ToString()));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Task.FromResult(ToolResult.FromError($"Access denied: {ex.Message}. You may not have permission to list this directory."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Failed to list directory: {ex.Message}"));
        }
    }
}
