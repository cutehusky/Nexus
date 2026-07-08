using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.Tools;

namespace Nexus.Core.PlanExecutor.PlannerTools;

/// <summary>
/// Planner tool to view the current state of the execution plan.
/// Returns a formatted summary of all steps, their statuses, and outputs.
/// </summary>
public class GetPlanStateTool : ToolBase<GetPlanStateTool.Parameters>
{
    /// <inheritdoc />
    public override string Name => "GetPlanState";

    /// <inheritdoc />
    public override string Description => "View the current state of the execution plan, including all steps, their statuses, and any outputs or errors.";

    /// <inheritdoc />
    public override Task<ToolResult> ExecuteAsync(Parameters parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken)
    {
        if (runtimeData is PlanExecutorAgentRuntimeData advanced)
        {
            var planSummary = advanced.FormatPlanForPrompt();
            return Task.FromResult(ToolResult.FromSuccess(planSummary));
        }

        return Task.FromResult(ToolResult.FromError("Runtime data is not AdvancedPlanRuntimeData."));
    }

    public class Parameters : IToolParameter
    {
        // No parameters needed — just returns current state
    }
}
