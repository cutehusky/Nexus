using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the file_delete_lines tool.
/// The LLM specifies a file path and the line range to delete.
/// </summary>
public sealed record FileDeleteLinesParams : IToolParameter
{
    /// <summary>
    /// Path to the file to modify.
    /// </summary>
    [ToolParameter("Path to the file to modify. Can be absolute or relative to the workspace root.")]
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// The 1-based starting line number to delete from.
    /// </summary>
    [ToolParameter("The 1-based starting line number of the range to delete. Must be >= 1.")]
    public int StartLine { get; init; } = 1;

    /// <summary>
    /// The 1-based ending line number to delete to (inclusive).
    /// </summary>
    [ToolParameter("The 1-based ending line number of the range to delete (inclusive). If not specified, only the StartLine is deleted. Must be >= StartLine.")]
    public int? EndLine { get; init; }
}

/// <summary>
/// Deletes one or more lines from a file by specifying a line number range.
/// Lines are specified using 1-based indexing. Use StartLine alone to delete
/// a single line, or provide both StartLine and EndLine to delete a range.
/// Useful for removing outdated code, comments, imports, or any unwanted lines.
/// </summary>
public sealed class FileDeleteLinesTool : ToolBase<FileDeleteLinesParams>
{
    public override string Name => "file_delete_lines";
    public override string Description =>
        "Delete one or more lines from a file by specifying a line number range. " +
        "Uses 1-based line numbering. Provide just StartLine to delete a single line, " +
        "or both StartLine and EndLine to delete a range of lines. " +
        "Use this to remove outdated code, comments, imports, or any unwanted lines. " +
        "The deleted content is included in the result for reference.";

    public override Task<ToolResult> ExecuteAsync(
        FileDeleteLinesParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Path))
                return Task.FromResult(ToolResult.FromError("Path is required. Please specify a file to modify."));

            var fullPath = System.IO.Path.GetFullPath(parameters.Path);

            if (!File.Exists(fullPath))
                return Task.FromResult(ToolResult.FromError($"File not found: '{fullPath}'. Please verify the path exists."));

            var lines = File.ReadAllLines(fullPath);

            if (lines.Length == 0)
                return Task.FromResult(ToolResult.FromError("File is empty. Nothing to delete."));

            var startLine = parameters.StartLine;
            var endLine = parameters.EndLine ?? startLine;

            // Validate range (1-based)
            if (startLine < 1)
                return Task.FromResult(ToolResult.FromError($"StartLine must be >= 1 (got {startLine})."));

            if (endLine < startLine)
                return Task.FromResult(ToolResult.FromError($"EndLine ({endLine}) must be >= StartLine ({startLine})."));

            if (startLine > lines.Length)
                return Task.FromResult(ToolResult.FromError($"StartLine ({startLine}) exceeds file line count ({lines.Length})."));

            // Clamp endLine to file length
            endLine = Math.Min(endLine, lines.Length);

            // Extract deleted content for reference
            var deletedLines = lines[(startLine - 1)..endLine];
            var deletedContent = string.Join("\n", deletedLines);

            // Build new content
            var newLines = lines.Take(startLine - 1)
                .Concat(lines.Skip(endLine))
                .ToArray();

            File.WriteAllLines(fullPath, newLines, Encoding.UTF8);

            var summary = new StringBuilder();
            summary.AppendLine($"Deleted lines {startLine}-{endLine} from '{parameters.Path}'.");
            summary.AppendLine($"  Deleted {endLine - startLine + 1} line(s).");
            summary.AppendLine($"  Original line count: {lines.Length}");
            summary.AppendLine($"  New line count: {newLines.Length}");
            summary.AppendLine();
            summary.AppendLine("Deleted content:");
            summary.AppendLine("─────");
            summary.AppendLine(deletedContent);
            summary.AppendLine("─────");

            return Task.FromResult(ToolResult.FromSuccess(summary.ToString()));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Task.FromResult(ToolResult.FromError($"Access denied: {ex.Message}."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Failed to delete lines: {ex.Message}"));
        }
    }
}
