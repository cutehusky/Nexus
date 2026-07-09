using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the file_apply_diff tool.
/// The LLM specifies a file path and one or more SEARCH/REPLACE blocks.
/// </summary>
public sealed record FileApplyDiffParams : IToolParameter
{
    /// <summary>
    /// Path to the file to modify.
    /// </summary>
    [ToolParameter("Path to the file to modify. Can be absolute or relative to the workspace root.")]
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// One or more SEARCH/REPLACE blocks defining the changes.
    /// </summary>
    [ToolParameter("One or more SEARCH/REPLACE blocks defining the changes. Each block must follow this format:\n" +
        "<<<<<<< SEARCH\n" +
        ":start_line:[line_number]\n" +
        "-------\n" +
        "[exact content to find]\n" +
        "=======\n" +
        "[new content to replace with]\n" +
        ">>>>>>> REPLACE\n\n" +
        "The ':start_line:' is optional but recommended. It indicates the starting line number of the original content (1-based).\n" +
        "The SEARCH content must match the file exactly, including all whitespace and indentation.")]
    public string Diff { get; init; } = string.Empty;
}

/// <summary>
/// Applies one or more SEARCH/REPLACE block diffs to a file.
/// Each block specifies the exact content to find and the replacement content.
/// This is a surgical editing tool for making precise, targeted changes.
/// Supports multiple SEARCH/REPLACE blocks in a single call for efficiency.
/// </summary>
public sealed class FileApplyDiffTool : ToolBase<FileApplyDiffParams>
{
    public override string Name => "file_apply_diff";
    public override string Description =>
        "Apply one or more SEARCH/REPLACE block diffs to a file. " +
        "Each block specifies exact content to find and the replacement content. " +
        "Use this for precise, targeted modifications to existing files. " +
        "Supports multiple SEARCH/REPLACE blocks in a single call for efficiency. " +
        "The SEARCH content must match the file exactly, including all whitespace. " +
        "Include sufficient surrounding context to ensure unique matches.";

    public override Task<ToolResult> ExecuteAsync(
        FileApplyDiffParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Path))
                return Task.FromResult(ToolResult.FromError("Path is required. Please specify a file to modify."));

            if (string.IsNullOrWhiteSpace(parameters.Diff))
                return Task.FromResult(ToolResult.FromError("Diff is required. Please provide at least one SEARCH/REPLACE block."));

            var fullPath = System.IO.Path.GetFullPath(parameters.Path);

            if (!File.Exists(fullPath))
                return Task.FromResult(ToolResult.FromError($"File not found: '{fullPath}'. Please verify the path exists."));

            // Parse SEARCH/REPLACE blocks from the diff string
            var blocks = ParseDiffBlocks(parameters.Diff);
            if (blocks.Count == 0)
                return Task.FromResult(ToolResult.FromError("No valid SEARCH/REPLACE blocks found in the diff. Each block must follow the format:\n" +
                    "<<<<<<< SEARCH\n:start_line:[line_number]\n-------\n[content]\n=======\n[replacement]\n>>>>>>> REPLACE"));

            var content = File.ReadAllText(fullPath);
            var originalContent = content;
            var appliedBlocks = 0;
            var errors = new StringBuilder();

            foreach (var (search, replace, startLine) in blocks)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                var normalizedContent = NormalizeLineEndings(content);
                var normalizedSearch = NormalizeLineEndings(search);

                int index;
                if (startLine.HasValue)
                {
                    // Attempt to find match near the specified line
                    index = FindNearLine(normalizedContent, normalizedSearch, startLine.Value);
                }
                else
                {
                    index = normalizedContent.IndexOf(normalizedSearch, StringComparison.Ordinal);
                }

                if (index < 0)
                {
                    errors.AppendLine($"  - Search block #{appliedBlocks + 1}: Content not found. The SEARCH text must match the file contents exactly.");
                    continue;
                }

                content = content[..index] + replace + content[(index + search.Length)..];
                appliedBlocks++;
            }

            if (appliedBlocks == 0)
            {
                return Task.FromResult(ToolResult.FromError(
                    $"None of the {blocks.Count} SEARCH/REPLACE block(s) could be applied.\n{errors}"));
            }

            // Preserve original line endings
            var originalLineEndings = DetectLineEndings(originalContent);
            if (originalLineEndings != null)
                content = RestoreLineEndings(content, originalLineEndings);

            File.WriteAllText(fullPath, content, Encoding.UTF8);

            var summary = new StringBuilder();
            summary.AppendLine($"File modified: {parameters.Path}");
            summary.AppendLine($"  Applied {appliedBlocks} of {blocks.Count} SEARCH/REPLACE block(s).");
            if (errors.Length > 0)
                summary.AppendLine($"  Errors:\n{errors}");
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
            return Task.FromResult(ToolResult.FromError($"Failed to apply diff: {ex.Message}"));
        }
    }

    private static List<(string Search, string Replace, int? StartLine)> ParseDiffBlocks(string diff)
    {
        var blocks = new List<(string Search, string Replace, int? StartLine)>();

        // Pattern to match SEARCH/REPLACE blocks
        var blockPattern = new Regex(
            @"<<<<<<<\s*SEARCH\s*\n" +
            @"(:start_line:\s*(\d+)\s*\n)?" +
            @"-+\s*\n" +
            @"(.*?)" +
            @"=======\s*\n" +
            @"(.*?)" +
            @">>>>>>>\s*REPLACE",
            RegexOptions.Singleline | RegexOptions.Compiled);

        var matches = blockPattern.Matches(diff);
        foreach (Match match in matches)
        {
            var hasStartLine = match.Groups[1].Success;
            int? startLine = hasStartLine ? int.Parse(match.Groups[2].Value) : null;
            var searchContent = match.Groups[3].Value.TrimEnd('\n', '\r');
            var replaceContent = match.Groups[4].Value.TrimEnd('\n', '\r');
            blocks.Add((searchContent, replaceContent, startLine));
        }

        return blocks;
    }

    private static int FindNearLine(string content, string search, int targetLine)
    {
        // First try exact match
        int index = content.IndexOf(search, StringComparison.Ordinal);
        if (index >= 0)
            return index;

        // Try near the specified line
        var lines = content.Split('\n');
        var searchLines = search.Split('\n');
        var searchStartLine = searchLines.Length > 0 ? searchLines[0] : "";

        // Search within a window around the target line
        int startCheck = Math.Max(0, targetLine - 10);
        int endCheck = Math.Min(lines.Length, targetLine + 10);

        for (int i = startCheck; i < endCheck && i < lines.Length; i++)
        {
            if (lines[i].Trim() == searchStartLine.Trim())
            {
                // Found a potential match line, try to match the full search block
                var combinedLines = string.Join("\n", lines.Skip(i).Take(searchLines.Length));
                if (NormalizeLineEndings(combinedLines) == NormalizeLineEndings(search))
                {
                    // Calculate the character index of this line
                    int charIndex = 0;
                    for (int j = 0; j < i; j++)
                        charIndex += lines[j].Length + 1; // +1 for newline
                    return charIndex;
                }
            }
        }

        return -1;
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
        return null;
    }

    private static string RestoreLineEndings(string text, string lineEnding)
    {
        if (lineEnding == "\r\n" || lineEnding == "\r")
            return text.Replace("\n", lineEnding);
        return text;
    }
}
