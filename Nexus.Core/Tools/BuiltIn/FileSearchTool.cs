using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the file_search tool.
/// The LLM specifies a directory path, regex pattern, and optional file pattern filter.
/// </summary>
public sealed record FileSearchParams : IToolParameter
{
    /// <summary>
    /// Directory to search in.
    /// </summary>
    [ToolParameter("The directory path to search recursively. Can be absolute or relative to the workspace root.")]
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// The regex pattern to search for within file contents.
    /// </summary>
    [ToolParameter("The regular expression pattern to search for within file contents. Uses Rust-compatible regex syntax. Example: 'function\\s+\\w+' to find function definitions.")]
    public string Regex { get; init; } = string.Empty;

    /// <summary>
    /// Optional file pattern (glob) to filter which files are searched.
    /// </summary>
    [ToolParameter("Optional file pattern (glob) to filter which files are searched (e.g., '*.cs', '*.ts', '*.py'). If not provided, all files (*) are searched.")]
    public string? FilePattern { get; init; }

    /// <summary>
    /// Maximum number of matching lines to return.
    /// </summary>
    [ToolParameter("Maximum number of matching lines to return (default: 50, max: 200). Higher values provide more results but increase response size.")]
    public int MaxResults { get; init; } = 50;
}

/// <summary>
/// Searches file contents using a regular expression pattern across all files
/// in the specified directory. Returns matching lines with file paths and line numbers.
/// Useful for finding function definitions, variable references, TODO comments,
/// error patterns, or any text across the codebase.
/// </summary>
public sealed class FileSearchTool : ToolBase<FileSearchParams>
{
    public override string Name => "file_search";
    public override string Description =>
        "Search file contents using a regular expression across all files in a directory. " +
        "Returns matching lines prefixed with file path and line number. " +
        "Use this to find function definitions, variable references, TODO comments, " +
        "error patterns, configuration values, or any text across the codebase. " +
        "Optionally filter by file extension using the filePattern parameter. " +
        "Results include surrounding context for each match.";

    public override Task<ToolResult> ExecuteAsync(
        FileSearchParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Path))
                return Task.FromResult(ToolResult.FromError("Path is required. Please specify a directory to search in."));

            if (string.IsNullOrWhiteSpace(parameters.Regex))
                return Task.FromResult(ToolResult.FromError("Regex pattern is required. Please provide a regular expression to search for."));

            var fullPath = System.IO.Path.GetFullPath(parameters.Path);

            if (!Directory.Exists(fullPath))
                return Task.FromResult(ToolResult.FromError($"Directory not found: '{fullPath}'. Please verify the path exists."));

            var maxResults = Math.Clamp(parameters.MaxResults, 1, 200);
            var regex = new Regex(parameters.Regex, RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Multiline);
            var filePattern = parameters.FilePattern ?? "*";
            var files = Directory.GetFiles(fullPath, filePattern, SearchOption.AllDirectories);
            var matchCount = 0;
            var result = new System.Text.StringBuilder();

            result.AppendLine($"Searching for pattern '{parameters.Regex}' in: {fullPath}");
            if (parameters.FilePattern != null)
                result.AppendLine($"  (file pattern: {parameters.FilePattern})");
            result.AppendLine();

            foreach (var file in files.Take(500)) // Limit file scan to 500 files
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                if (matchCount >= maxResults)
                    break;

                try
                {
                    var lines = File.ReadAllLines(file);
                    for (int lineNum = 0; lineNum < lines.Length; lineNum++)
                    {
                        if (matchCount >= maxResults)
                            break;

                        if (regex.IsMatch(lines[lineNum]))
                        {
                            matchCount++;
                            var relativePath = file.StartsWith(fullPath, StringComparison.OrdinalIgnoreCase)
                                ? file[(fullPath.Length + 1)..]
                                : file;
                            result.AppendLine($"{relativePath}:{lineNum + 1}:{lines[lineNum].Trim()}");
                        }
                    }
                }
                catch (IOException)
                {
                    // Skip files that can't be read
                }
                catch (UnauthorizedAccessException)
                {
                    // Skip files without access
                }
            }

            if (matchCount == 0)
            {
                result.AppendLine("  No matches found.");
            }

            result.AppendLine();
            var totalScanned = Math.Min(files.Length, 500);
            result.AppendLine($"Searched {totalScanned} file{(totalScanned == 1 ? "" : "s")}, found {matchCount} match{(matchCount == 1 ? "" : "es")}.");

            return Task.FromResult(ToolResult.FromSuccess(result.ToString()));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Failed to search files: {ex.Message}"));
        }
    }
}
