using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.Tools;

namespace Nexus.Core.PlanExecutor.PlannerTools;

/// <summary>
/// Planner tool to update the status of a specific step.
/// Allows the planner to mark steps as failed, skipped, or provide execution output.
/// </summary>
public class UpdateStepStatusTool : ToolBase<UpdateStepStatusTool.Parameters>
{
    /// <inheritdoc />
    public override string Name => "UpdateStepStatus";

    /// <inheritdoc />
    public override string Description => "Update the status or output of a specific step in the plan. " +
        "Use this to mark steps as completed, failed, or skipped, and to record execution results.";

    /// <inheritdoc />
    public override Task<ToolResult> ExecuteAsync(Parameters parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken)
    {
        if (runtimeData is not PlanExecutorAgentRuntimeData advanced)
        {
            return Task.FromResult(ToolResult.FromError("Runtime data is not AdvancedPlanRuntimeData."));
        }

        if (parameters.StepNumber < 1 || parameters.StepNumber > advanced.PlanSteps.Count)
        {
            return Task.FromResult(ToolResult.FromError($"Invalid step number {parameters.StepNumber}. Plan has {advanced.PlanSteps.Count} steps."));
        }

        var step = advanced.PlanSteps[parameters.StepNumber - 1];

        if (!string.IsNullOrEmpty(parameters.NewStatus))
        {
            switch (parameters.NewStatus.ToLowerInvariant())
            {
                case "completed":
                    step.Status = StepStatus.Completed;
                    break;
                case "failed":
                    step.Status = StepStatus.Failed;
                    break;
                case "skipped":
                    step.Status = StepStatus.Skipped;
                    break;
                case "pending":
                    step.Status = StepStatus.Pending;
                    break;
                case "in_progress" or "inprogress":
                    step.Status = StepStatus.InProgress;
                    break;
                default:
                    return Task.FromResult(ToolResult.FromError($"Invalid status '{parameters.NewStatus}'. Valid statuses: completed, failed, skipped, pending, in_progress."));
            }
        }

        if (!string.IsNullOrEmpty(parameters.ExecutionOutput))
        {
            step.ExecutionOutput = parameters.ExecutionOutput;
        }

        if (!string.IsNullOrEmpty(parameters.ErrorMessage))
        {
            step.ErrorMessage = parameters.ErrorMessage;
        }

        return Task.FromResult(ToolResult.FromSuccess($"Step #{parameters.StepNumber} updated: status={step.Status}, output={step.ExecutionOutput}"));
    }

    public class Parameters : IToolParameter
    {
        [ToolParameter("The 1-based step number to update.")]
        public int StepNumber { get; set; }

        [ToolParameter("The new status: 'completed', 'failed', 'skipped', 'pending', or 'in_progress'.")]
        public string? NewStatus { get; set; }

        [ToolParameter("Optional execution output/result to record for this step.")]
        public string? ExecutionOutput { get; set; }

        [ToolParameter("Optional error message if the step failed.")]
        public string? ErrorMessage { get; set; }
    }
}
