using System.Collections.Generic;

namespace Nexus.Core.Tools.ExternalTool;

/// <summary>
/// A managed <see cref="ToolCollection"/> for user-created external tools (Node.js / Python).
/// Includes a <c>create_external_tool</c> built-in management tool for dynamically registering
/// new external tools, plus a <c>run_external_tool</c> tool for executing one-off scripts.
///
/// Example usage:
/// <code>
/// var externalTools = new ExternalToolCollection();
/// // Tools registered here can be used by the agent.
/// </code>
/// </summary>
public class ExternalToolCollection : ToolCollection
{
    /// <summary>
    /// Initializes a new <see cref="ExternalToolCollection"/> pre-populated with
    /// the <c>create_external_tool</c> and <c>run_external_tool</c> built-in tools.
    /// </summary>
    public ExternalToolCollection()
    {
        // Register built-in management tools
        Register(new CreateExternalToolTool(this));
        Register(new RunExternalToolTool());
    }

    /// <summary>
    /// Creates and registers a new <see cref="ExternalToolTool"/> in this collection.
    /// </summary>
    /// <param name="toolName">The name of the tool (must match pattern <c>^[a-zA-Z0-9_-]{1,64}$</c>).</param>
    /// <param name="description">Description of what the tool does.</param>
    /// <param name="runtime">Script runtime: <c>"node"</c> or <c>"py"</c>.</param>
    /// <param name="scriptPath">Path to the script file, or null to use inline content.</param>
    /// <param name="scriptContent">Inline script content, or null to use a file path.</param>
    /// <param name="useInlineScript">Whether <paramref name="scriptContent"/> should be treated as inline script.</param>
    /// <returns>true if the tool was successfully registered; false if a tool with the same name already exists.</returns>
    public bool CreateTool(
        string toolName,
        string description,
        string runtime = "node",
        string? scriptPath = null,
        string? scriptContent = null,
        bool useInlineScript = false)
    {
        var tool = new ExternalToolTool(toolName, description)
        {
            RequiresApproval = false
        };

        return Register(tool);
    }
}
