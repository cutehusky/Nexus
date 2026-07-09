using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the file_read tool.
/// The LLM specifies a file path, optional encoding, and optional line ranges.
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

    /// <summary>
    /// Optional line ranges to read (e.g., "1-50,100-150"). If not specified, reads the entire file.
    /// </summary>
    [ToolParameter("Optional line ranges to read (e.g., '1-50,100-150'). Uses 1-based line numbering. If not specified, the entire file is returned. Use this to read specific sections of large files.")]
    public string? LineRanges { get; init; }
}

/// <summary>
/// Reads the content of a file from the file system.
/// Returns the full text content or specified line ranges of the specified file.
/// Useful for accessing source code, configuration files, data files, or any
/// file content the agent needs to examine.
/// </summary>
public sealed class FileReadTool : ToolBase<FileReadParams>
{
    public override string Name => "file_read";
    public override string Description =>
        "Read the content of a file from the file system. " +
        "Use this when you need to access source code, configuration files, " +
        "data files, or any other file content. " +
        "Supports reading specific line ranges (e.g., '1-50,100-150') for large files. " +
        "Returns the full text content using the specified encoding.";

    public override Task<ToolResult> ExecuteAsync(
        FileReadParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Path))
                return Task.FromResult(ToolResult.FromError("Path is required. Please specify a file to read."));

            var fullPath = System.IO.Path.GetFullPath(parameters.Path);

            if (!File.Exists(fullPath))
                return Task.FromResult(ToolResult.FromError($"File not found: '{fullPath}'. Please verify the path exists."));

            var encoding = GetEncoding(parameters.Encoding);
            var content = File.ReadAllText(fullPath, encoding);

            if (!string.IsNullOrWhiteSpace(parameters.LineRanges))
            {
                var lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
                var extracted = new StringBuilder();
                var ranges = parameters.LineRanges.Split(',');

                foreach (var range in ranges)
                {
                    var parts = range.Split('-');
                    if (parts.Length == 1 && int.TryParse(parts[0].Trim(), out var singleLine))
                    {
                        // Single line
                        if (singleLine >= 1 && singleLine <= lines.Length)
                            extracted.AppendLine(lines[singleLine - 1]);
                    }
                    else if (parts.Length == 2
                             && int.TryParse(parts[0].Trim(), out var start)
                             && int.TryParse(parts[1].Trim(), out var end))
                    {
                        // Line range
                        start = Math.Max(1, start);
                        end = Math.Min(end, lines.Length);
                        for (int i = start; i <= end; i++)
                            extracted.AppendLine(lines[i - 1]);
                    }
                }

                content = extracted.ToString();
            }

            var fileInfo = new FileInfo(fullPath);
            var result = $"File: {fullPath}\n" +
                         $"Size: {FormatFileSize(fileInfo.Length)}\n" +
                         $"Lines: {(content.Length > 0 ? content.Split('\n').Length.ToString() : "0")}\n" +
                         $"Encoding: {parameters.Encoding}\n" +
                         $"─── File Content ───\n" +
                         content;

            return Task.FromResult(ToolResult.FromSuccess(result));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Task.FromResult(ToolResult.FromError($"Access denied: {ex.Message}. You may not have permission to read this file."));
        }
        catch (IOException ex)
        {
            return Task.FromResult(ToolResult.FromError($"IO error reading file: {ex.Message}"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Failed to read file: {ex.Message}"));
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
