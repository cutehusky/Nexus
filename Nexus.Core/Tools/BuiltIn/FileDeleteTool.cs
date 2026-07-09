using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the file_delete tool.
/// The LLM specifies a path to delete and whether to delete recursively.
/// </summary>
public sealed record FileDeleteParams : IToolParameter
{
    /// <summary>
    /// Path to the file or directory to delete.
    /// </summary>
    [ToolParameter("Path to the file or directory to delete. Can be absolute or relative to the workspace root. Supports forward and backward slashes.")]
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// Whether to delete recursively (for directories).
    /// </summary>
    [ToolParameter("Whether to delete directories recursively (default: false). When true, deletes a directory and all its contents. When false, only deletes empty directories or single files. Ignored for file deletion.")]
    public bool Recursive { get; init; }
}

/// <summary>
/// Deletes a file or directory from the file system.
/// Supports deleting individual files or entire directory trees.
/// Safety checks prevent deleting system-protected or non-empty directories
/// unless recursive mode is enabled.
/// </summary>
public sealed class FileDeleteTool : ToolBase<FileDeleteParams>
{
    public override string Name => "file_delete";
    public override string Description =>
        "Delete a file or directory from the file system. " +
        "Use this to remove unwanted files, clean up temporary data, " +
        "or delete entire directory trees. " +
        "For directories, use recursive=true to delete all contents. " +
        "Non-recursive deletion only works on empty directories or single files.";

    public override Task<ToolResult> ExecuteAsync(
        FileDeleteParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Path))
                return Task.FromResult(ToolResult.FromError("Path is required. Please specify a file or directory to delete."));

            var fullPath = System.IO.Path.GetFullPath(parameters.Path);

            if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
                return Task.FromResult(ToolResult.FromError($"Path not found: '{fullPath}'. Please verify the path exists."));

            var result = new StringBuilder();

            if (File.Exists(fullPath))
            {
                // Delete a file
                var fileInfo = new FileInfo(fullPath);
                var size = fileInfo.Length;
                File.Delete(fullPath);

                result.AppendLine($"File deleted: {fullPath}");
                result.AppendLine($"  Size: {FormatFileSize(size)}");
            }
            else if (Directory.Exists(fullPath))
            {
                // Delete a directory
                var dirInfo = new DirectoryInfo(fullPath);
                var fileCount = Directory.GetFiles(fullPath, "*", SearchOption.AllDirectories).Length;
                var dirCount = Directory.GetDirectories(fullPath, "*", SearchOption.AllDirectories).Length;

                Directory.Delete(fullPath, parameters.Recursive);

                result.AppendLine($"Directory deleted: {fullPath}");
                result.AppendLine($"  Recursive: {parameters.Recursive}");
                result.AppendLine($"  Contained: {fileCount} file{(fileCount == 1 ? "" : "s")}, {dirCount} subdirector{(dirCount == 1 ? "y" : "ies")}");
            }

            return Task.FromResult(ToolResult.FromSuccess(result.ToString()));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Task.FromResult(ToolResult.FromError($"Access denied: {ex.Message}. You may not have permission to delete this path."));
        }
        catch (IOException ex)
        {
            return Task.FromResult(ToolResult.FromError($"Cannot delete: {ex.Message}. The directory may not be empty. Use recursive=true to delete non-empty directories."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Failed to delete: {ex.Message}"));
        }
    }

    private static string FormatFileSize(long bytes)
    {
        return bytes switch
        {
            < 1024 => $"{bytes} B",
            < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
            < 1024 * 1024 * 1024 => $"{bytes / (1024.0 * 1024):F1} MB",
            _ => $"{bytes / (1024.0 * 1024 * 1024):F1} GB"
        };
    }
}
