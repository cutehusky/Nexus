using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.Tools;

namespace Nexus.Core.PlanExecutor.PlannerTools;

/// <summary>
/// Planner tool to declare the task globally finished.
/// When called, the outer loop will stop and emit the final result.
/// </summary>
public class DeclareFinishedTool : ToolBase<DeclareFinishedTool.Parameters>
{
    /// <inheritdoc />
    public override string Name => "DeclareFinished";

    /// <inheritdoc />
    public override string Description => "Declare the entire task as finished and provide the final aggregated result. " +
        "Call this when all steps are complete and no further planning or execution is needed.";

    /// <inheritdoc />
    public override Task<ToolResult> ExecuteAsync(Parameters parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken)
    {
        if (runtimeData is PlanExecutorAgentRuntimeData advanced)
        {
            advanced.IsTaskGloballyFinished = true;
            advanced.FinalAggregatedResult = parameters.FinalResult;
        }

        var result = ToolResult.FromSuccess($"Task declared finished. Final result: {parameters.FinalResult}");
        return Task.FromResult(result);
    }

    public class Parameters : IToolParameter
    {
        [ToolParameter("A concise summary of the final result or answer for the entire task.")]
        public string FinalResult { get; set; } = string.Empty;
    }
}
