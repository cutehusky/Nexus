using System;
using System.Collections.Generic;
using System.Text;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Context;
using Nexus.Core.LLM;

namespace Nexus.Core.PlanExecutor;

/// <summary>
/// Represents the status of a single plan step in the global state.
/// </summary>
public enum StepStatus
{
    /// <summary>Step has been proposed but not yet assigned for execution.</summary>
    Pending,
    /// <summary>Step is currently being executed by a sub-agent.</summary>
    InProgress,
    /// <summary>Step completed successfully.</summary>
    Completed,
    /// <summary>Step execution failed.</summary>
    Failed,
    /// <summary>Step was skipped by the planner.</summary>
    Skipped
}

/// <summary>
/// A tracked step within the global plan state.
/// Separates the plan definition from its execution status and output.
/// </summary>
public class PlanStepState
{
    /// <summary>Unique identifier for this step instance.</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>User-facing description of what this step does.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// A category tag that the <see cref="IAgentRegistry"/> uses to route
    /// this step to the appropriate specialized sub-agent (e.g., "search", "code", "read").
    /// </summary>
    public string? StepType { get; set; }

    /// <summary>Current execution status.</summary>
    public StepStatus Status { get; set; } = StepStatus.Pending;

    /// <summary>
    /// The output produced by the sub-agent after executing this step.
    /// Populated after successful execution.
    /// </summary>
    public string? ExecutionOutput { get; set; }

    /// <summary>Error message if the step failed.</summary>
    public string? ErrorMessage { get; set; }
}

/// <summary>
/// Extends <see cref="AgentRuntimeData"/> with global plan state tracking
/// for the Dual-Layer Plan-Execute architecture.
///
/// <para>Plan-specific state (steps, finish flag, final result) remains here
/// since the base class does not have these concepts.</para>
///
/// <para>This data is <b>separate</b> from the per-agent message context (the <c>Messages</c> list).
/// Planner and executor agents see different message contexts but share this global state.</para>
/// </summary>
public class PlanExecutorAgentRuntimeData : AgentRuntimeData
{ 
    // ── Global plan state ──

    /// <summary>
    /// The ordered list of all plan steps with their execution statuses.
    /// This is the single source of truth for the plan.
    /// </summary>
    public List<PlanStepState> PlanSteps { get; } = [];

    /// <summary>
    /// Whether the planner has declared the task globally finished
    /// (typically via the <c>DeclareFinished</c> tool).
    /// </summary>
    public bool IsTaskGloballyFinished { get; set; }

    /// <summary>
    /// The final aggregated result of the entire task.
    /// Populated when the planner calls <c>DeclareFinished</c>.
    /// </summary>
    public string? FinalAggregatedResult { get; set; }

    /// <summary>
    /// Usage accumulated from all sub-agent (executor) runs.
    /// Separated from the planner's own usage.
    /// </summary>
    public LlmUsage? ExecutorAccumulatedUsage { get; set; }

    /// <summary>
    /// The index of the step currently being executed by a sub-agent.
    /// Set to -1 when no step is being executed (e.g., during planner phase).
    /// Used by checkpoint restore to know where to jump back into execution.
    /// </summary>
    public int ExecutingStepIndex { get; set; } = -1;

    // ── Planner agent tracking (for checkpoint restore positioning) ──

    /// <summary>Agent ID of the planner ReAct agent (e.g., "agent_planner").</summary>
    public string? PlannerAgentId { get; set; }

    /// <summary>Run ID of the current planner agent execution.</summary>
    public string? PlannerRunId { get; set; }

    /// <summary>Thread ID used for the planner agent execution.</summary>
    public string? PlannerThreadId { get; set; }

    // ── Executor agent tracking (for checkpoint restore positioning) ──

    /// <summary>Agent ID of the current executor sub-agent (e.g., "agent_executor").</summary>
    public string? ExecutorAgentId { get; set; }

    /// <summary>Run ID of the current executor sub-agent execution.</summary>
    public string? ExecutorRunId { get; set; }

    /// <summary>Step ID of the step currently being executed.</summary>
    public string? ExecutorStepId { get; set; }

    /// <summary>Thread ID used for the current executor sub-agent execution.</summary>
    public string? ExecutorThreadId { get; set; }

    // ── Checkpoint restore tracking ──

    /// <summary>
    /// Set to true when a checkpoint was restored via <see cref="Restore"/>.
    /// Used by <see cref="PlanExecutorAgent{T}"/> to detect whether the
    /// planner has run and which step was being executed, enabling it to
    /// jump to the correct position in the outer loop.
    /// Reset to false after positioning is handled.
    /// </summary>
    public bool CheckpointRestored { get; set; }

    // ── Step management helpers ──

    /// <summary>
    /// Appends a new step to the plan.
    /// </summary>
    public PlanStepState AppendStep(string description, string? stepType = null)
    {
        var step = new PlanStepState
        {
            Description = description,
            StepType = stepType
        };
        PlanSteps.Add(step);
        return step;
    }

    /// <summary>
    /// Returns all steps that are currently <see cref="StepStatus.Pending"/>.
    /// </summary>
    public List<PlanStepState> GetPendingSteps()
    {
        var pending = new List<PlanStepState>();
        foreach (var step in PlanSteps)
        {
            if (step.Status == StepStatus.Pending)
                pending.Add(step);
        }
        return pending;
    }

    /// <summary>
    /// Returns the current plan as a formatted string for inclusion
    /// in the planner or executor system prompt.
    /// Includes global key-value data from <see cref="AgentRuntimeData.StateSnapshot"/>.
    /// </summary>
    public string FormatPlanForPrompt()
    {
        var sb = new StringBuilder();

        if (PlanSteps.Count == 0)
        {
            sb.AppendLine("(No steps yet)");
        }
        else
        {
            for (int i = 0; i < PlanSteps.Count; i++)
            {
                var step = PlanSteps[i];
                var statusChar = step.Status switch
                {
                    StepStatus.Pending => "⏳",
                    StepStatus.InProgress => "▶",
                    StepStatus.Completed => "✅",
                    StepStatus.Failed => "❌",
                    StepStatus.Skipped => "⏭",
                    _ => "❓"
                };
                sb.AppendLine($"  [{statusChar}] #{i + 1}: {step.Description}");
                if (step.Status == StepStatus.Completed && !string.IsNullOrEmpty(step.ExecutionOutput))
                {
                    var preview = step.ExecutionOutput.Length > 80
                        ? step.ExecutionOutput[..80] + "..."
                        : step.ExecutionOutput;
                    sb.AppendLine($"       Output: {preview}");
                }
                if (step.Status == StepStatus.Failed && !string.IsNullOrEmpty(step.ErrorMessage))
                {
                    sb.AppendLine($"       Error: {step.ErrorMessage}");
                }
            }
        }

        // Append global key-value data from base StateSnapshot
        var globalData = StateSnapshot.GetAll();
        if (globalData.Count > 0)
        {
            sb.AppendLine("  ── Global Context ──");
            foreach (var kvp in globalData)
            {
                var valueStr = kvp.Value?.ToString() ?? "";
                var preview = valueStr.Length > 80 ? valueStr[..80] + "..." : valueStr;
                sb.AppendLine($"    {kvp.Key}: {preview}");
            }
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Restores base checkpoint data (iteration, usage) and additionally
    /// restores plan-specific state (steps, finished flag, final result,
    /// executor usage) by casting the checkpoint to <see cref="PlanExecutorCheckpoint"/>.
    ///
    /// <para>The checkpoint is a <see cref="PlanExecutorCheckpoint"/> because
    /// <see cref="BuildCheckpoint"/> creates one via the override.</para>
    /// </summary>
    /// <inheritdoc />
    public override void Restore(AgentCheckpoint checkpoint)
    {
        // Restore plan-specific state by casting to PlanExecutorCheckpoint
        if (checkpoint is PlanExecutorCheckpoint planCheckpoint)
        {
            PlanSteps.Clear();
            if (planCheckpoint.PlanSteps != null)
                PlanSteps.AddRange(planCheckpoint.PlanSteps);

            IsTaskGloballyFinished = planCheckpoint.IsTaskGloballyFinished;
            FinalAggregatedResult = planCheckpoint.FinalAggregatedResult;
            ExecutorAccumulatedUsage = planCheckpoint.ExecutorAccumulatedUsage;
            ExecutingStepIndex = planCheckpoint.ExecutingStepIndex;
            PlannerAgentId = planCheckpoint.PlannerAgentId;
            PlannerRunId = planCheckpoint.PlannerRunId;
            PlannerThreadId = planCheckpoint.PlannerThreadId;
            ExecutorAgentId = planCheckpoint.ExecutorAgentId;
            ExecutorRunId = planCheckpoint.ExecutorRunId;
            ExecutorStepId = planCheckpoint.ExecutorStepId;
            ExecutorThreadId = planCheckpoint.ExecutorThreadId;
        }
        else
        {
            ExecutingStepIndex = -1;
            PlannerAgentId = null;
            PlannerRunId = null;
            PlannerThreadId = null;
            ExecutorAgentId = null;
            ExecutorRunId = null;
            ExecutorStepId = null;
            ExecutorThreadId = null;
        }

        CheckpointRestored = true;
        base.Restore(checkpoint);
    }

    /// <inheritdoc />
    public override AgentCheckpoint BuildCheckpoint()
    {
        return new PlanExecutorCheckpoint
        {
            Iteration = Iteration,
            TotalUsage = TotalUsage,
            PlanSteps = PlanSteps,
            IsTaskGloballyFinished = IsTaskGloballyFinished,
            FinalAggregatedResult = FinalAggregatedResult,
            ExecutorAccumulatedUsage = ExecutorAccumulatedUsage,
            ExecutingStepIndex = ExecutingStepIndex,
            PlannerAgentId = PlannerAgentId,
            PlannerRunId = PlannerRunId,
            PlannerThreadId = PlannerThreadId,
            ExecutorAgentId = ExecutorAgentId,
            ExecutorRunId = ExecutorRunId,
            ExecutorStepId = ExecutorStepId,
            ExecutorThreadId = ExecutorThreadId,
        };
    }

    /// <summary>
    /// DTO for serializing plan execution state to/from JSON.
    /// Extends <see cref="AgentCheckpoint"/> to inherit iteration and usage tracking.
    /// </summary>
    private sealed class PlanExecutorCheckpoint : AgentCheckpoint
    {
        public List<PlanStepState>? PlanSteps { get; init; }
        public bool IsTaskGloballyFinished { get; init; }
        public string? FinalAggregatedResult { get; init; }
        public LlmUsage? ExecutorAccumulatedUsage { get; init; }
        public int ExecutingStepIndex { get; init; }
        public string? PlannerAgentId { get; init; }
        public string? PlannerRunId { get; init; }
        public string? PlannerThreadId { get; init; }
        public string? ExecutorAgentId { get; init; }
        public string? ExecutorRunId { get; init; }
        public string? ExecutorStepId { get; init; }
        public string? ExecutorThreadId { get; init; }
    }
}
