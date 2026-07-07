using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.ExternalTool;

/// <summary>
/// Parameters for creating a new external tool.
/// </summary>
public sealed record CreateExternalToolParams : IToolParameter
{
    /// <summary>
    /// Name for the new tool (must not contain brackets).
    /// </summary>
    [ToolParameter("Name for the new tool. Must not contain '[' or ']' characters.")]
    public string ToolName { get; init; } = string.Empty;

    /// <summary>
    /// Description of what the new tool does.
    /// </summary>
    [ToolParameter("Description of what the new tool does.")]
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// Script runtime: "node" for Node.js or "py" for Python.
    /// </summary>
    [ToolParameter("Script runtime: 'node' for Node.js or 'py' for Python.")]
    public string Runtime { get; init; } = "node";

    /// <summary>
    /// Path to the script file.
    /// </summary>
    [ToolParameter("Path to the script file.")]
    public string? ScriptPath { get; init; }

    /// <summary>
    /// Inline script content to execute.
    /// </summary>
    [ToolParameter("Inline script content to execute when useInlineScript is true.")]
    public string? ScriptContent { get; init; }

    /// <summary>
    /// Whether to use inline script content.
    /// </summary>
    [ToolParameter("If true, scriptContent is treated as inline script; otherwise scriptPath is used.")]
    public bool UseInlineScript { get; init; }
}

/// <summary>
/// Management tool for dynamically creating new <see cref="ExternalToolTool"/> instances
/// within an <see cref="ExternalToolCollection"/>. This tool is automatically registered
/// in the <c>ExternalToolCollection</c> so the LLM or user can create new tools at runtime.
/// </summary>
public sealed class CreateExternalToolTool : ToolBase<CreateExternalToolParams>
{
    private readonly ExternalToolCollection _collection;

    /// <summary>
    /// Initializes the tool with the parent collection to register new tools into.
    /// </summary>
    public CreateExternalToolTool(ExternalToolCollection collection)
    {
        _collection = collection;
    }

    /// <inheritdoc />
    public override string Name => "create_external_tool";

    /// <inheritdoc />
    public override string Description =>
        "Creates a new reusable external tool by registering a Node.js or Python script. " +
        "Once created, the tool becomes available for the agent to call by its name. " +
        "Provide a unique toolName, description, runtime ('node' or 'py'), " +
        "and either a scriptPath or inline scriptContent.";

    /// <inheritdoc />
    public override Task<ToolResult> ExecuteAsync(
        CreateExternalToolParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(parameters.ToolName))
        {
            return Task.FromResult(ToolResult.FromError("Tool name is required."));
        }

        if (string.IsNullOrWhiteSpace(parameters.Description))
        {
            return Task.FromResult(ToolResult.FromError("Tool description is required."));
        }

        if (string.IsNullOrWhiteSpace(parameters.ScriptPath) &&
            string.IsNullOrWhiteSpace(parameters.ScriptContent))
        {
            return Task.FromResult(ToolResult.FromError("Either scriptPath or scriptContent must be provided."));
        }

        var created = _collection.CreateTool(
            parameters.ToolName,
            parameters.Description,
            parameters.Runtime ?? "node",
            parameters.ScriptPath,
            parameters.ScriptContent,
            parameters.UseInlineScript);

        if (!created)
        {
            return Task.FromResult(ToolResult.FromError(
                $"A tool named '{parameters.ToolName}' is already registered in this collection. " +
                "Use a different name or unregister the existing one first."));
        }

        return Task.FromResult(ToolResult.FromSuccess(
            $"External tool '{parameters.ToolName}' created successfully. " +
            $"It is now available for the agent to call as '{parameters.ToolName}'."));
    }
}
