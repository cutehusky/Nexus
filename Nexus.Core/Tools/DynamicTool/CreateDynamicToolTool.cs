using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.DynamicTool;

/// <summary>
/// Parameters for creating a new dynamic tool script in the configured folder.
/// </summary>
public sealed record CreateDynamicToolParams : IToolParameter
{
    /// <summary>
    /// Name for the new tool (used as the base filename, without extension).
    /// </summary>
    [ToolParameter("Name for the new tool. This will be used as the filename (without extension). Must only contain valid filename characters.")]
    public string ToolName { get; init; } = string.Empty;

    /// <summary>
    /// Script runtime: "node" for Node.js or "py" for Python.
    /// </summary>
    [ToolParameter("Script runtime: 'node' for Node.js (.js) or 'py' for Python (.py).")]
    public string Runtime { get; init; } = "node";

    /// <summary>
    /// Full script content to write to the file.
    /// </summary>
    [ToolParameter("Full script content to write to the file.")]
    public string ScriptContent { get; init; } = string.Empty;

    /// <summary>
    /// Optional description for the tool (written to a .md file with the same base name).
    /// </summary>
    [ToolParameter("Optional description of what the tool does. Will be written to a .md file with the same name.")]
    public string? Description { get; init; }
}

/// <summary>
/// Creates a new dynamic tool by writing a script file (.js or .py) and an optional
/// description (.md) into the configured tools folder.
/// The tool becomes immediately available for execution via <c>run_dynamic_tool</c>.
/// Only registered when <see cref="DynamicToolCollection.AllowAgentCreateTool"/> is true.
/// </summary>
public sealed class CreateDynamicToolTool : ToolBase<CreateDynamicToolParams>
{
    private readonly DynamicToolCollection _collection;

    /// <summary>
    /// Initializes the tool with the parent collection.
    /// </summary>
    public CreateDynamicToolTool(DynamicToolCollection collection)
    {
        _collection = collection;
    }

    /// <inheritdoc />
    public override string Name => "create_dynamic_tool";

    /// <inheritdoc />
    public override string Description =>
        "Creates a new dynamic tool by writing a script file (.js or .py) and an optional " +
        "description (.md) into the dynamic tools folder. " +
        "The tool immediately becomes available for execution via run_dynamic_tool. " +
        "Provide a unique toolName, runtime ('node' or 'py'), scriptContent, and optionally a description.";

    /// <inheritdoc />
    public override async Task<ToolResult> ExecuteAsync(
        CreateDynamicToolParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        // ── Validate tool name ──
        if (string.IsNullOrWhiteSpace(parameters.ToolName))
        {
            return ToolResult.FromError("Tool name is required.");
        }

        var toolName = parameters.ToolName.Trim();

        var invalidChars = Path.GetInvalidFileNameChars();
        if (toolName.IndexOfAny(invalidChars) >= 0)
        {
            return ToolResult.FromError(
                $"Tool name contains invalid characters. Valid filename characters are: letters, numbers, underscore, hyphen, and period.");
        }

        // ── Validate runtime ──
        var runtime = parameters.Runtime?.Trim().ToLowerInvariant() ?? "node";
        if (runtime != "node" && runtime != "py")
        {
            return ToolResult.FromError(
                $"Unsupported runtime '{parameters.Runtime}'. Supported runtimes: 'node' for Node.js, 'py' for Python.");
        }

        // ── Validate script content ──
        if (string.IsNullOrWhiteSpace(parameters.ScriptContent))
        {
            return ToolResult.FromError("Script content is required.");
        }

        // ── Determine target folder (agent folder is required when allowAgentCreateTool is true) ──
        var folderPath = _collection.AgentToolsFolderPath
            ?? throw new InvalidOperationException(
                "AgentToolsFolderPath must be set when AllowAgentCreateTool is true.");
        try
        {
            Directory.CreateDirectory(folderPath);
        }
        catch (Exception ex)
        {
            return ToolResult.FromError($"Failed to create tools folder '{folderPath}': {ex.Message}");
        }

        // ── Write the script file (overwrite if exists) ──
        var extension = runtime == "node" ? ".js" : ".py";
        var scriptPath = Path.Combine(folderPath, toolName + extension);

        try
        {
            await File.WriteAllTextAsync(scriptPath, parameters.ScriptContent, cancellationToken);
        }
        catch (Exception ex)
        {
            return ToolResult.FromError($"Failed to write script file: {ex.Message}");
        }

        // ── Write the description file (optional, overwrite if exists) ──
        var descriptionWritten = false;
        if (!string.IsNullOrWhiteSpace(parameters.Description))
        {
            var mdPath = Path.Combine(folderPath, toolName + ".md");
            try
            {
                await File.WriteAllTextAsync(mdPath, parameters.Description, cancellationToken);
                descriptionWritten = true;
            }
            catch (Exception ex)
            {
                _collection.Refresh();
                return ToolResult.FromSuccess(
                    $"Dynamic tool '{toolName}' created successfully (script written). " +
                    $"However, the description file could not be written: {ex.Message}");
            }
        }

        // ── Refresh discovery cache ──
        _collection.Refresh();

        var wasOverwritten = descriptionWritten
            ? $"script ({extension}) and description (.md)"
            : $"script ({extension})";

        var resultMessage = descriptionWritten
            ? $"Dynamic tool '{toolName}' created successfully with {wasOverwritten}. " +
              $"It is now available via run_dynamic_tool."
            : $"Dynamic tool '{toolName}' created successfully with {wasOverwritten}. " +
              $"Use create_dynamic_tool with a description to add documentation. " +
              $"It is now available via run_dynamic_tool.";

        return ToolResult.FromSuccess(resultMessage);
    }
}
