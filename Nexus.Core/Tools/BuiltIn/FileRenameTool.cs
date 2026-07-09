using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the file_rename tool.
/// The LLM specifies a source path and a destination path.
/// </summary>
public sealed record FileRenameParams : IToolParameter
{
    [ToolParameter("The current path of the file or directory to rename/move. Can be absolute or relative to the workspace root.")]
    public string Source { get; init; } = string.Empty;

    [ToolParameter("The new path for the file or directory. Can be absolute or relative to the workspace root. Parent directories will be created automatically.")]
    public string Destination { get; init; } = string.Empty;

    [ToolParameter("Whether to overwrite the destination if it already exists (default: false).")]
    public bool Overwrite { get; init; }
}

/// <summary>
/// Renames or moves a file or directory to a new location.
/// Useful for reorganizing project structure, renaming classes/files,
/// or moving resources between directories. Parent directories of the
/// destination are created automatically.
/// </summary>
public sealed class FileRenameTool : ToolBase<FileRenameParams>
{
    public override string Name => "file_rename";
    public override string Description =>
        "Rename or move a file or directory to a new location. " +
        "Use this to reorganize project structure, rename classes or files, " +
        "or move resources between directories. " +
        "Parent directories of the destination are created automatically. " +
        "Supports both file and directory moves.";

    public override Task<ToolResult> ExecuteAsync(
        FileRenameParams parameters,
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

            if ((File.Exists(destPath) || Directory.Exists(destPath)) && !parameters.Overwrite)
                return Task.FromResult(ToolResult.FromError($"Destination already exists: '{destPath}'. Set overwrite=true to replace."));

            // Create parent directory of destination
            var parentDir = System.IO.Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
                Directory.CreateDirectory(parentDir);

            var result = new StringBuilder();
            bool isDirectory = Directory.Exists(sourcePath) && !File.Exists(sourcePath);

            if (isDirectory)
            {
                Directory.Move(sourcePath, destPath);
                result.AppendLine($"Directory moved: '{sourcePath}' → '{destPath}'");
            }
            else
            {
                var fileInfo = new FileInfo(sourcePath);
                if (parameters.Overwrite && File.Exists(destPath))
                    File.Delete(destPath);
                File.Move(sourcePath, destPath);
                result.AppendLine($"File moved: '{sourcePath}' → '{destPath}'");
                result.AppendLine($"  Size: {fileInfo.Length} bytes");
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
            return Task.FromResult(ToolResult.FromError($"Failed to rename/move: {ex.Message}"));
        }
    }
}
