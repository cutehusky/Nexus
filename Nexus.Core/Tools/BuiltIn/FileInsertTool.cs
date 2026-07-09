using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the file_insert tool.
/// The LLM specifies a file path, line number, and content to insert.
/// </summary>
public sealed record FileInsertParams : IToolParameter
{
    /// <summary>
    /// Path to the file to modify.
    /// </summary>
    [ToolParameter("Path to the file to modify. Can be absolute or relative to the workspace root.")]
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// The 1-based line number to insert the content at.
    /// </summary>
    [ToolParameter("The 1-based line number to insert the content at. The new content will be placed BEFORE this line. Use 1 to insert at the beginning of the file, or specify a line number greater than the total line count to append at the end.")]
    public int Line { get; init; } = 1;

    /// <summary>
    /// The content to insert.
    /// </summary>
    [ToolParameter("The content to insert at the specified line. Can include multiple lines. The content will be added before the specified line number.")]
    public string Content { get; init; } = string.Empty;
}

/// <summary>
/// Inserts new content at a specific line number within a file.
/// Content is inserted before the specified line. Useful for adding
/// imports, new methods, configuration entries, or any text at a
/// precise location in a file without affecting other content.
/// </summary>
public sealed class FileInsertTool : ToolBase<FileInsertParams>
{
    public override string Name => "file_insert";
    public override string Description =>
        "Insert new content at a specific line number in a file. " +
        "The new content is placed BEFORE the specified line. " +
        "Use this to add imports, new methods, configuration entries, " +
        "or any text at a precise location in a file. " +
        "Line numbers are 1-based. Use 1 to insert at the beginning, " +
        "or specify a line number past the end to append.";

    public override Task<ToolResult> ExecuteAsync(
        FileInsertParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Path))
                return Task.FromResult(ToolResult.FromError("Path is required. Please specify a file to modify."));

            if (string.IsNullOrWhiteSpace(parameters.Content))
                return Task.FromResult(ToolResult.FromError("Content is required. Please provide the text to insert."));

            var fullPath = System.IO.Path.GetFullPath(parameters.Path);

            if (!File.Exists(fullPath))
                return Task.FromResult(ToolResult.FromError($"File not found: '{fullPath}'. Please verify the path exists."));

            var lines = File.ReadAllLines(fullPath);
            var originalLength = string.Join("\n", lines).Length;

            var insertLine = Math.Max(1, parameters.Line);

            // If line is past the end, append
            if (insertLine > lines.Length)
            {
                var appendContent = lines.Length > 0 ? parameters.Content : parameters.Content.TrimStart();
                var newContent = string.Join("\n", lines) + "\n" + appendContent;
                File.WriteAllText(fullPath, newContent, Encoding.UTF8);

                return Task.FromResult(ToolResult.FromSuccess(
                    $"Content appended to '{parameters.Path}' at line {lines.Length + 1} " +
                    $"({parameters.Content.Split('\n').Length} line(s) added)."));
            }

            // Insert at the specified line (before it)
            var insertIndex = insertLine - 1; // Convert to 0-based index
            var newLines = lines.Take(insertIndex)
                .Concat(new[] { parameters.Content })
                .Concat(lines.Skip(insertIndex))
                .ToArray();

            File.WriteAllLines(fullPath, newLines, Encoding.UTF8);

            var summary = new StringBuilder();
            summary.AppendLine($"Content inserted into '{parameters.Path}' at line {insertLine}.");
            summary.AppendLine($"  Inserted {parameters.Content.Split('\n').Length} line(s).");
            summary.AppendLine($"  Original line count: {lines.Length}");
            summary.AppendLine($"  New line count: {newLines.Length}");

            return Task.FromResult(ToolResult.FromSuccess(summary.ToString()));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Task.FromResult(ToolResult.FromError($"Access denied: {ex.Message}."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Failed to insert content: {ex.Message}"));
        }
    }
}
