using System;
using System.Collections.Generic;
using Nexus.Core.Agent;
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
/// <para><b>Global State (Source of Truth):</b></para>
/// <list type="bullet">
///   <item><description><see cref="PlanSteps"/> — the ordered list of all plan steps with their statuses</description></item>
///   <item><description><see cref="OuterIteration"/> — tracks the planner's outer loop iteration</description></item>
///   <item><description><see cref="MaxOuterIterations"/> — hard ceiling for the planner loop</description></item>
///   <item><description><see cref="IsTaskGloballyFinished"/> — set by <c>DeclareFinished</c> tool</description></item>
///   <item><description><see cref="FinalAggregatedResult"/> — the final result string when finished</description></item>
/// </list>
///
/// <para>This data is <b>separate</b> from the per-agent message context (the <c>Messages</c> list).
/// Planner and executor agents see different message contexts but share this global state.</para>
/// </summary>
public class AdvancedPlanRuntimeData : AgentRuntimeData
{
    // ── Outer loop iteration ──

    private int _outerIteration;

    /// <summary>
    /// The current iteration of the outer (planner) loop.
    /// Each iteration represents one planner ReAct cycle followed by step execution.
    /// </summary>
    public int OuterIteration => _outerIteration;

    /// <summary>
    /// Maximum number of outer loop iterations before forced termination.
    /// Default: 5
    /// </summary>
    public int MaxOuterIterations { get; set; } = 5;

    /// <summary>
    /// Advances the outer loop iteration counter.
    /// Returns false if the maximum has been reached.
    /// </summary>
    public bool TryAdvanceOuterIteration()
    {
        if (_outerIteration >= MaxOuterIterations)
            return false;
        _outerIteration++;
        return true;
    }

    // ── Global plan state ──

    /// <summary>
    /// The ordered list of all plan steps with their execution statuses.
    /// This is the single source of truth for the plan.
    /// </summary>
    public List<PlanStepState> PlanSteps { get; } = new();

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
    /// </summary>
    public string FormatPlanForPrompt()
    {
        if (PlanSteps.Count == 0)
            return "(No steps yet)";

        var lines = new List<string>();
        foreach (var step in PlanSteps)
        {
            var statusChar = step.Status switch
            {
                StepStatus.Pending => "⏳",
                StepStatus.InProgress => "▶",
                StepStatus.Completed => "✅",
                StepStatus.Failed => "❌",
                StepStatus.Skipped => "⏭",
                _ => "❓"
            };
            lines.Add($"  [{statusChar}] #{PlanSteps.IndexOf(step) + 1}: {step.Description}");
            if (step.Status == StepStatus.Completed && !string.IsNullOrEmpty(step.ExecutionOutput))
            {
                var preview = step.ExecutionOutput.Length > 80
                    ? step.ExecutionOutput[..80] + "..."
                    : step.ExecutionOutput;
                lines.Add($"       Output: {preview}");
            }
            if (step.Status == StepStatus.Failed && !string.IsNullOrEmpty(step.ErrorMessage))
            {
                lines.Add($"       Error: {step.ErrorMessage}");
            }
        }
        return string.Join("\n", lines);
    }
}
