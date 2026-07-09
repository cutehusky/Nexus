using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the file_copy tool.
/// The LLM specifies a source path, destination path, and whether to overwrite.
/// </summary>
public sealed record FileCopyParams : IToolParameter
{
    [ToolParameter("The path of the file or directory to copy. Can be absolute or relative to the workspace root.")]
    public string Source { get; init; } = string.Empty;

    [ToolParameter("The destination path for the copy. Can be absolute or relative to the workspace root. Parent directories will be created automatically.")]
    public string Destination { get; init; } = string.Empty;

    [ToolParameter("Whether to overwrite the destination if it already exists (default: false).")]
    public bool Overwrite { get; init; }

    [ToolParameter("Whether to copy directories recursively (default: true). Only applies when copying a directory.")]
    public bool Recursive { get; init; } = true;
}

/// <summary>
/// Copies a file or directory to a new location.
/// Useful for duplicating files, creating backups, copying templates,
/// or replicating directory structures. Parent directories of the
/// destination are created automatically.
/// </summary>
public sealed class FileCopyTool : ToolBase<FileCopyParams>
{
    public override string Name => "file_copy";
    public override string Description =>
        "Copy a file or directory to a new location. " +
        "Use this to duplicate files, create backups, copy templates, " +
        "or replicate directory structures. " +
        "Parent directories of the destination are created automatically. " +
        "For directories, use recursive=true to copy all contents.";

    public override Task<ToolResult> ExecuteAsync(
        FileCopyParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Source))
                return Task.FromResult(ToolResult.FromError("Source path is required."));

            if (string.IsNullOrWhiteSpace(parameters.Destination))
                return Task.FromResult(ToolResult.FromError("Destination path is required."));

            var sourcePath = System.IO.Path.GetFullPath(parameters.Source);
            var destPath = System.IO.Path.GetFullPath(parameters.Destination);

            if (!File.Exists(sourcePath) && !Directory.Exists(sourcePath))
                return Task.FromResult(ToolResult.FromError($"Source not found: '{sourcePath}'."));

            if (destPath.Equals(sourcePath, StringComparison.OrdinalIgnoreCase))
                return Task.FromResult(ToolResult.FromError("Source and destination are the same path."));

            // Create parent directory of destination
            var parentDir = System.IO.Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
                Directory.CreateDirectory(parentDir);

            var result = new StringBuilder();
            bool isDirectory = Directory.Exists(sourcePath) && !File.Exists(sourcePath);

            if (isDirectory)
            {
                if (Directory.Exists(destPath) && !parameters.Overwrite)
                    return Task.FromResult(ToolResult.FromError($"Destination directory exists: '{destPath}'. Set overwrite=true to replace."));

                CopyDirectory(sourcePath, destPath, parameters.Recursive, parameters.Overwrite);

                var fileCount = Directory.GetFiles(destPath, "*", SearchOption.AllDirectories).Length;
                result.AppendLine($"Directory copied: '{sourcePath}' → '{destPath}'");
                result.AppendLine($"  Recursive: {parameters.Recursive}");
                result.AppendLine($"  Files copied: {fileCount}");
            }
            else
            {
                var fileInfo = new FileInfo(sourcePath);
                File.Copy(sourcePath, destPath, parameters.Overwrite);
                result.AppendLine($"File copied: '{sourcePath}' → '{destPath}'");
                result.AppendLine($"  Size: {FormatFileSize(fileInfo.Length)}");
            }

            return Task.FromResult(ToolResult.FromSuccess(result.ToString()));
        }
        catch (IOException ex)
        {
            return Task.FromResult(ToolResult.FromError($"IO error: {ex.Message}"));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Task.FromResult(ToolResult.FromError($"Access denied: {ex.Message}"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Failed to copy: {ex.Message}"));
        }
    }

    private static void CopyDirectory(string sourceDir, string destDir, bool recursive, bool overwrite)
    {
        Directory.CreateDirectory(destDir);

        foreach (var file in Directory.GetFiles(sourceDir))
        {
            var destFile = System.IO.Path.Combine(destDir, System.IO.Path.GetFileName(file));
            File.Copy(file, destFile, overwrite);
        }

        if (recursive)
        {
            foreach (var dir in Directory.GetDirectories(sourceDir))
            {
                var destSubDir = System.IO.Path.Combine(destDir, System.IO.Path.GetFileName(dir));
                CopyDirectory(dir, destSubDir, true, overwrite);
            }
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
