using System;
using System.IO;
using System.Text;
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
/// Writes content to a file in the file system.
/// Useful for saving generated documents, source code, data exports,
/// configuration files, or notes. Automatically creates parent directories.
/// Supports optional overwrite control to prevent accidental data loss.
/// </summary>
public sealed class FileWriteTool : ToolBase<FileWriteParams>
{
    public override string Name => "file_write";
    public override string Description =>
        "Write content to a file in the file system. " +
        "Use this to save generated documents, source code, data exports, " +
        "configuration files, or notes. Supports creating new files and " +
        "optionally overwriting existing ones. " +
        "Parent directories are created automatically. " +
        "Content is written using the specified encoding.";

    public override Task<ToolResult> ExecuteAsync(
        FileWriteParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Path))
                return Task.FromResult(ToolResult.FromError("Path is required. Please specify where to write the file."));

            if (parameters.Content == null) // Empty string is valid for blank files
                return Task.FromResult(ToolResult.FromError("Content is required. Please provide the content to write."));

            var fullPath = System.IO.Path.GetFullPath(parameters.Path);

            // Check if file exists and overwrite is not allowed
            if (File.Exists(fullPath) && !parameters.Overwrite)
                return Task.FromResult(ToolResult.FromError(
                    $"File already exists: '{fullPath}'. Set overwrite=true to replace it."));

            var wasCreated = !File.Exists(fullPath);
            var originalSize = wasCreated ? 0 : new FileInfo(fullPath).Length;

            // Create parent directories if they don't exist
            var parentDir = System.IO.Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
                Directory.CreateDirectory(parentDir);

            var encoding = GetEncoding(parameters.Encoding);
            File.WriteAllText(fullPath, parameters.Content, encoding);

            var newSize = new FileInfo(fullPath).Length;

            var summary = new StringBuilder();
            summary.AppendLine(wasCreated ? $"File created: {fullPath}" : $"File written: {fullPath}");
            summary.AppendLine($"  Size: {FormatFileSize(newSize)}");
            summary.AppendLine($"  Encoding: {parameters.Encoding}");
            summary.AppendLine($"  Characters: {parameters.Content.Length}");

            if (!wasCreated)
            {
                var sizeDiff = newSize - originalSize;
                var sign = sizeDiff >= 0 ? "+" : "";
                summary.AppendLine($"  Size change: {sign}{FormatFileSize(sizeDiff)}");
            }

            return Task.FromResult(ToolResult.FromSuccess(summary.ToString()));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Task.FromResult(ToolResult.FromError($"Access denied: {ex.Message}. You may not have permission to write to this location."));
        }
        catch (IOException ex)
        {
            return Task.FromResult(ToolResult.FromError($"IO error writing file: {ex.Message}"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Failed to write file: {ex.Message}"));
        }
    }

    private static Encoding GetEncoding(string encodingName)
    {
        return encodingName?.ToLowerInvariant() switch
        {
            "utf-8" or "utf8" => Encoding.UTF8,
            "utf-16" or "utf16" or "unicode" => Encoding.Unicode,
            "ascii" => Encoding.ASCII,
            "latin1" or "iso-8859-1" => Encoding.GetEncoding(28591),
            "utf-32" or "utf32" => Encoding.UTF32,
            _ => Encoding.UTF8
        };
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
