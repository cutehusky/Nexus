using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.Tools;

namespace Nexus.Core.PlanExecutor.PlannerTools;

/// <summary>
/// Planner tool to set a global key-value pair in the plan's shared context.
/// This data is included in the executor's System Message so the executor can
/// access extra context (e.g., user preferences, constraints, intermediate
/// references) without being part of the step list.
///
/// <para>Keys are case-insensitive. Setting the same key again overwrites the
/// previous value. Use <see cref="GetPlanStateTool"/> to view all global data.</para>
/// </summary>
public class SetGlobalDataTool : ToolBase<SetGlobalDataTool.Parameters>
{
    /// <inheritdoc />
    public override string Name => "SetGlobalData";

    /// <inheritdoc />
    public override string Description =>
        "Set a global key-value pair that will be passed to all executor agents " +
        "as shared context. Use this to communicate cross-step information, " +
        "preferences, or constraints to the executors.";

    /// <inheritdoc />
    public override Task<ToolResult> ExecuteAsync(Parameters parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken)
    {
        if (runtimeData is not PlanExecutorAgentRuntimeData advanced)
            return Task.FromResult(ToolResult.FromError("Runtime data is not AdvancedPlanRuntimeData."));

        if (string.IsNullOrWhiteSpace(parameters.Key))
            return Task.FromResult(ToolResult.FromError("Key is required."));

        advanced.CurrentRun.State.Set(parameters.Key, parameters.Value ?? string.Empty);

        return Task.FromResult(ToolResult.FromSuccess(
            $"Global data set: '{parameters.Key}' = '{parameters.Value}'"));
    }

    public class Parameters : IToolParameter
    {
        [ToolParameter("The key (case-insensitive) for the global data entry.")]
        public string Key { get; set; } = string.Empty;

        [ToolParameter("The value to store for the given key.")]
        public string? Value { get; set; }
    }
}
