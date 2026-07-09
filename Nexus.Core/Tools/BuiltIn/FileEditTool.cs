using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the file_edit tool (search & replace).
/// The LLM specifies the file path, text to find, replacement text, and how many occurrences to replace.
/// </summary>
public sealed record FileEditParams : IToolParameter
{
    /// <summary>
    /// Path to the file to edit.
    /// </summary>
    [ToolParameter("Path to the file to edit. Can be absolute or relative to the workspace root.")]
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// The exact text content to search for in the file.
    /// </summary>
    [ToolParameter("The exact text to search for in the file. Must match the file contents exactly, including all whitespace and indentation. Include at least 3 lines of surrounding context for uniqueness.")]
    public string OldString { get; init; } = string.Empty;

    /// <summary>
    /// The replacement text.
    /// </summary>
    [ToolParameter("The replacement text that will replace the oldString. Provide the complete replacement content.")]
    public string NewString { get; init; } = string.Empty;

    /// <summary>
    /// Number of replacements expected (default: 1).
    /// </summary>
    [ToolParameter("The number of replacements to perform (default: 1). Use a higher number to replace multiple occurrences of the same text. Set to 0 to replace all occurrences.")]
    public int ExpectedReplacements { get; init; } = 1;
}

/// <summary>
/// Edits a file by searching for specific text and replacing it with new content.
/// This is a targeted search-and-replace operation, useful for making precise
/// modifications to existing files without rewriting the entire file.
/// Supports replacing single or multiple occurrences of the search text.
/// </summary>
public sealed class FileEditTool : ToolBase<FileEditParams>
{
    public override string Name => "file_edit";
    public override string Description =>
        "Edit a file by searching for specific text and replacing it with new content. " +
        "Use this for targeted modifications to existing files without rewriting the entire file. " +
        "The oldString must match the file contents exactly, including all whitespace and indentation. " +
        "Include sufficient context (at least 3 lines before and after) to ensure unique matches. " +
        "Supports replacing single or multiple occurrences of the search text.";

    public override Task<ToolResult> ExecuteAsync(
        FileEditParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Path))
                return Task.FromResult(ToolResult.FromError("Path is required. Please specify a file to edit."));

            if (string.IsNullOrWhiteSpace(parameters.OldString))
                return Task.FromResult(ToolResult.FromError("OldString is required. Please provide the text to search for."));

            var fullPath = System.IO.Path.GetFullPath(parameters.Path);

            if (!File.Exists(fullPath))
                return Task.FromResult(ToolResult.FromError($"File not found: '{fullPath}'. Please verify the path exists."));

            var content = File.ReadAllText(fullPath);
            var originalContent = content;

            var oldString = NormalizeLineEndings(parameters.OldString);
            content = NormalizeLineEndings(content);

            int count;
            if (parameters.ExpectedReplacements == 0)
            {
                // Replace all occurrences
                count = CountOccurrences(content, oldString);
                if (count == 0)
                    return Task.FromResult(ToolResult.FromError($"No occurrences of the specified text found in '{parameters.Path}'. Please verify the oldString matches exactly."));

                content = content.Replace(oldString, parameters.NewString);
            }
            else
            {
                // Replace specific number of occurrences
                count = parameters.ExpectedReplacements;
                int replaced = 0;
                int index = 0;

                var sb = new StringBuilder();
                while (replaced < count && index < content.Length)
                {
                    int foundIndex = content.IndexOf(oldString, index, StringComparison.Ordinal);
                    if (foundIndex < 0)
                        break;

                    sb.Append(content, index, foundIndex - index);
                    sb.Append(parameters.NewString);
                    index = foundIndex + oldString.Length;
                    replaced++;
                }

                if (replaced == 0)
                    return Task.FromResult(ToolResult.FromError($"No occurrences of the specified text found in '{parameters.Path}'. Please verify the oldString matches exactly."));

                if (replaced < count)
                    return Task.FromResult(ToolResult.FromError($"Expected {count} replacement(s), but only found {replaced} occurrence(s) in '{parameters.Path}'. Please check the oldString."));

                sb.Append(content[index..]);
                content = sb.ToString();
            }

            // Preserve original line endings
            var originalLineEndings = DetectLineEndings(originalContent);
            if (originalLineEndings != null)
                content = RestoreLineEndings(content, originalLineEndings);

            File.WriteAllText(fullPath, content, Encoding.UTF8);

            var summary = new StringBuilder();
            summary.AppendLine($"File edited: {parameters.Path}");
            summary.AppendLine($"  Replaced {count} occurrence(s) of the specified text.");
            summary.AppendLine($"  Old length: {originalContent.Length} characters");
            summary.AppendLine($"  New length: {content.Length} characters");
            summary.AppendLine($"  Change: {content.Length - originalContent.Length} characters");

            return Task.FromResult(ToolResult.FromSuccess(summary.ToString()));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Task.FromResult(ToolResult.FromError($"Access denied: {ex.Message}."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Failed to edit file: {ex.Message}"));
        }
    }

    private static string NormalizeLineEndings(string text)
    {
        return text.Replace("\r\n", "\n").Replace("\r", "\n");
    }

    private static string? DetectLineEndings(string text)
    {
        if (text.Contains("\r\n"))
            return "\r\n";
        if (text.Contains("\r"))
            return "\r";
        return null; // Unix-style \n or no line endings
    }

    private static string RestoreLineEndings(string text, string lineEnding)
    {
        if (lineEnding == "\r\n" || lineEnding == "\r")
            return text.Replace("\n", lineEnding);
        return text;
    }

    private static int CountOccurrences(string text, string search)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(search, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += search.Length;
        }
        return count;
    }
}
