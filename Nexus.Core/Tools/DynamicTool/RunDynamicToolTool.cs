using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.DynamicTool;

/// <summary>
/// Parameters for running a one-off dynamic script.
/// </summary>
public sealed record RunDynamicToolParams : IToolParameter
{
    /// <summary>
    /// The runtime to use: "node" for Node.js or "py" for Python.
    /// </summary>
    [ToolParameter("The script runtime: 'node' for Node.js or 'py' for Python.")]
    public string Runtime { get; init; } = "node";

    /// <summary>
    /// Path to the script file, or inline script content when useInlineScript is true.
    /// </summary>
    [ToolParameter("Path to the script file, or inline content when useInlineScript is true.")]
    public string? ScriptPath { get; init; }

    /// <summary>
    /// Inline script content to execute when useInlineScript is true.
    /// </summary>
    [ToolParameter("Inline script content to execute when useInlineScript is true.")]
    public string? ScriptContent { get; init; }

    /// <summary>
    /// Whether to use inline script content instead of a file path.
    /// </summary>
    [ToolParameter("If true, scriptContent is treated as inline script; otherwise scriptPath is used.")]
    public bool UseInlineScript { get; init; }

    /// <summary>
    /// JSON-serialized input arguments passed to the script via stdin.
    /// </summary>
    [ToolParameter("JSON-serialized input arguments passed to the script via stdin.")]
    public string Input { get; init; } = "{}";

    /// <summary>
    /// Timeout in seconds for script execution (default: 30).
    /// </summary>
    [ToolParameter("Timeout in seconds for script execution (default: 30).")]
    public int TimeoutSeconds { get; init; } = 30;
}

/// <summary>
/// A built-in tool within <see cref="DynamicToolCollection"/> for executing one-off
/// Node.js or Python scripts without creating a permanent tool registration.
/// Useful for quick computations, data transformations, or prototyping.
/// </summary>
public sealed class RunDynamicToolTool : ToolBase<RunDynamicToolParams>
{
    /// <inheritdoc />
    public override string Name => "run_dynamic_tool";

    /// <inheritdoc />
    public override string Description =>
        "Executes a one-off Node.js or Python script and returns the result. " +
        "Supply the script as inline content (useInlineScript=true) or reference a file (scriptPath). " +
        "Input is passed via stdin as JSON; the script should output JSON to stdout. " +
        "For reusable scripts, use create_dynamic_tool to register a named tool instead.";

    /// <inheritdoc />
    public override async Task<ToolResult> ExecuteAsync(
        RunDynamicToolParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        // Delegate to DynamicToolTool for the actual execution
        var tool = new DynamicTool("_run_internal_", "_internal_");
        var extParams = new DynamicToolParams
        {
            Runtime = parameters.Runtime,
            ScriptPath = parameters.ScriptPath,
            ScriptContent = parameters.ScriptContent,
            UseInlineScript = parameters.UseInlineScript,
            Input = parameters.Input,
            TimeoutSeconds = parameters.TimeoutSeconds,
        };

        return await tool.ExecuteAsync(extParams, runtimeData, toolCallId, cancellationToken);
    }
}
