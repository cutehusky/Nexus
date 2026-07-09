using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the file_find tool.
/// The LLM specifies a directory path, file name pattern, and whether to search recursively.
/// </summary>
public sealed record FileFindParams : IToolParameter
{
    /// <summary>
    /// Directory to search in.
    /// </summary>
    [ToolParameter("The directory path to search in. Can be absolute or relative to the workspace root.")]
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// File name pattern to search for (supports wildcards like *.cs, *Test*, etc.).
    /// </summary>
    [ToolParameter("The file name pattern to search for. Supports wildcards: *.cs, *Test*, MyFile.*, etc. Also supports regex patterns when wrapped in forward slashes (e.g., '/.*Test.*\\.cs$/').")]
    public string Pattern { get; init; } = string.Empty;

    /// <summary>
    /// Whether to search recursively.
    /// </summary>
    [ToolParameter("Whether to search recursively through subdirectories (default: true). Set to false to only search the top-level directory.")]
    public bool Recursive { get; init; } = true;

    /// <summary>
    /// Maximum number of results to return.
    /// </summary>
    [ToolParameter("Maximum number of file paths to return (default: 50, max: 200). Limits the result set to avoid overwhelming responses.")]
    public int MaxResults { get; init; } = 50;
}

/// <summary>
/// Searches for files by name pattern in the specified directory.
/// Supports wildcard patterns (e.g., *.cs, *Test*) and regex patterns.
/// Useful for locating specific files, exploring project structure,
/// or finding files matching certain naming conventions.
/// </summary>
public sealed class FileFindTool : ToolBase<FileFindParams>
{
    public override string Name => "file_find";
    public override string Description =>
        "Search for files by name pattern in a directory. " +
        "Supports wildcard patterns like '*.cs', '*Test*', 'MyFile.*' and " +
        "regex patterns when wrapped in forward slashes. " +
        "Use this when you need to locate specific files, explore project structure, " +
        "or find files matching naming conventions. " +
        "Results include full file paths and a summary count.";

    public override Task<ToolResult> ExecuteAsync(
        FileFindParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Path))
                return Task.FromResult(ToolResult.FromError("Path is required. Please specify a directory to search in."));

            if (string.IsNullOrWhiteSpace(parameters.Pattern))
                return Task.FromResult(ToolResult.FromError("Pattern is required. Please provide a file name pattern to search for."));

            var fullPath = System.IO.Path.GetFullPath(parameters.Path);

            if (!Directory.Exists(fullPath))
                return Task.FromResult(ToolResult.FromError($"Directory not found: '{fullPath}'. Please verify the path exists."));

            var option = parameters.Recursive
                ? SearchOption.AllDirectories
                : SearchOption.TopDirectoryOnly;

            var maxResults = Math.Clamp(parameters.MaxResults, 1, 200);

            string[] matchingFiles;

            // Detect if pattern is a regex (wrapped in forward slashes)
            if (parameters.Pattern.StartsWith('/') && parameters.Pattern.EndsWith('/') && parameters.Pattern.Length > 2)
            {
                var regexPattern = parameters.Pattern[1..^1];
                var regex = new Regex(regexPattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);
                matchingFiles = Directory.GetFiles(fullPath, "*", option)
                    .Where(f => regex.IsMatch(System.IO.Path.GetFileName(f)))
                    .Take(maxResults)
                    .ToArray();
            }
            else
            {
                // Use wildcard/glob matching
                matchingFiles = Directory.GetFiles(fullPath, parameters.Pattern, option)
                    .Take(maxResults)
                    .ToArray();
            }

            var result = new System.Text.StringBuilder();
            result.AppendLine($"File search results for pattern '{parameters.Pattern}' in: {fullPath}");
            result.AppendLine($"  (recursive: {parameters.Recursive})");
            result.AppendLine();

            if (matchingFiles.Length == 0)
            {
                result.AppendLine("  No files found matching the pattern.");
            }
            else
            {
                foreach (var file in matchingFiles)
                    result.AppendLine($"  📄 {file}");
            }

            result.AppendLine();
            var totalCount = matchingFiles.Length;
            var truncated = totalCount >= maxResults ? $" (truncated to {maxResults})" : "";
            result.AppendLine($"Found {totalCount} matching file{((totalCount == 1 ? "" : "s"))}{truncated}.");

            return Task.FromResult(ToolResult.FromSuccess(result.ToString()));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Task.FromResult(ToolResult.FromError($"Access denied: {ex.Message}."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Failed to search files: {ex.Message}"));
        }
    }
}
