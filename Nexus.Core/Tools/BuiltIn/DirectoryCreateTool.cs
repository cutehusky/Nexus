using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the directory_create tool.
/// The LLM specifies a directory path to create.
/// </summary>
public sealed record DirectoryCreateParams : IToolParameter
{
    [ToolParameter("Path of the directory to create. Can be absolute or relative to the workspace root. All parent directories will be created automatically (mkdir -p behavior).")]
    public string Path { get; init; } = string.Empty;
}

/// <summary>
/// Creates one or more directories at the specified path.
/// Behaves like `mkdir -p`: creates all parent directories if they don't exist,
/// and does not error if the directory already exists.
/// Useful for setting up project structures, output directories,
/// or ensuring paths exist before writing files.
/// </summary>
public sealed class DirectoryCreateTool : ToolBase<DirectoryCreateParams>
{
    public override string Name => "directory_create";
    public override string Description =>
        "Create a directory and all parent directories if they don't exist (mkdir -p behavior). " +
        "Use this to set up project structures, create output directories, " +
        "or ensure paths exist before writing files. " +
        "Does not error if the directory already exists.";

    public override Task<ToolResult> ExecuteAsync(
        DirectoryCreateParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Path))
                return Task.FromResult(ToolResult.FromError("Path is required. Please specify a directory to create."));

            var fullPath = System.IO.Path.GetFullPath(parameters.Path);

            var alreadyExists = Directory.Exists(fullPath);

            if (!alreadyExists)
                Directory.CreateDirectory(fullPath);

            var result = new StringBuilder();
            if (alreadyExists)
                result.AppendLine($"Directory already exists: '{fullPath}'");
            else
                result.AppendLine($"Directory created: '{fullPath}'");

            // Count how many directories were actually created
            var parentDir = System.IO.Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(parentDir) && !alreadyExists)
            {
                // Check if parent was also created
                var parts = fullPath.Substring(parentDir.Length).TrimStart('\\', '/').Split('\\', '/');
                result.AppendLine($"  Depth: {parts.Length} director{(parts.Length == 1 ? "y" : "ies")} created");

                // Count total directories in the tree
                var totalDirs = Directory.GetDirectories(fullPath, "*", SearchOption.AllDirectories).Length + 1;
                result.AppendLine($"  Total directories in tree: {totalDirs}");
            }

            return Task.FromResult(ToolResult.FromSuccess(result.ToString()));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Task.FromResult(ToolResult.FromError($"Access denied: {ex.Message}"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Failed to create directory: {ex.Message}"));
        }
    }
}
