using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.Tools;

namespace Nexus.Core.PlanExecutor.PlannerTools;

/// <summary>
/// Planner tool to append a new step to the global execution plan.
/// </summary>
public class AppendPlanStepTool : ToolBase<AppendPlanStepTool.Parameters>
{
    /// <inheritdoc />
    public override string Name => "AppendPlanStep";

    /// <inheritdoc />
    public override string Description => "Append a new step to the execution plan. " +
        "Provide a clear description of what needs to be done and an optional step type tag " +
        "(e.g., 'search', 'code', 'read', 'write') for routing to the appropriate sub-agent.";

    /// <inheritdoc />
    public override Task<ToolResult> ExecuteAsync(Parameters parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken)
    {
        if (runtimeData is PlanExecutorAgentRuntimeData advanced)
        {
            var step = advanced.AppendStep(parameters.Description, parameters.StepType);
            var result = ToolResult.FromSuccess($"Step #{advanced.PlanSteps.Count} added: {parameters.Description}");
            return Task.FromResult(result);
        }

        return Task.FromResult(ToolResult.FromError("Runtime data is not AdvancedPlanRuntimeData."));
    }

    public class Parameters : IToolParameter
    {
        [ToolParameter("A clear, actionable description of what needs to be done in this step.")]
        public string Description { get; set; } = string.Empty;

        [ToolParameter("Optional step type tag for routing to the appropriate sub-agent (e.g., 'search', 'code', 'read', 'write').")]
        public string? StepType { get; set; }
    }
}
