using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.DynamicTool;

/// <summary>
/// Parameters for listing available dynamic tools.
/// </summary>
public sealed record ListDynamicToolsParams : IToolParameter
{
}

/// <summary>
/// Lists all available dynamic tools discovered from the configured folder.
/// Returns the tool name and description (from the matching .md file) for each tool.
/// </summary>
public sealed class ListDynamicToolsTool : ToolBase<ListDynamicToolsParams>
{
    private readonly DynamicToolCollection _collection;

    /// <summary>
    /// Initializes the tool with the parent collection.
    /// </summary>
    public ListDynamicToolsTool(DynamicToolCollection collection)
    {
        _collection = collection;
    }

    /// <inheritdoc />
    public override string Name => "list_dynamic_tools";

    /// <inheritdoc />
    public override string Description =>
        "Lists all available dynamic tools that can be executed. " +
        "Each tool is defined by a script file (.js or .py) and a .md description file in the configured folder. " +
        "Returns the tool name and description for each tool.";

    /// <inheritdoc />
    public override Task<ToolResult> ExecuteAsync(
        ListDynamicToolsParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        var discovery = _collection.DiscoverTools();

        if (discovery.Error != null)
        {
            return Task.FromResult(ToolResult.FromError(discovery.Error));
        }

        if (discovery.Tools.Count == 0)
        {
            return Task.FromResult(ToolResult.FromSuccess(
                "No dynamic tools found in the configured folder."));
        }

        var sb = new StringBuilder();
        sb.AppendLine($"Available dynamic tools ({discovery.Tools.Count} found):");
        sb.AppendLine();

        foreach (var tool in discovery.Tools)
        {
            var runtimeLabel = tool.Runtime == "node" ? "Node.js" : "Python";
            var agentLabel = tool.IsAgentCreated ? " (agent-created)" : "";
            sb.AppendLine($"## {tool.Name} ({runtimeLabel}{agentLabel})");
            sb.AppendLine();
            sb.AppendLine(tool.Description);
            sb.AppendLine();
            sb.AppendLine("---");
            sb.AppendLine();
        }

        return Task.FromResult(ToolResult.FromSuccess(sb.ToString().TrimEnd()));
    }
}
