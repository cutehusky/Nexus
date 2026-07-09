using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.Logger;
using Nexus.Core.ReAct;

namespace Nexus.Core.PlanExecutor;

/// <summary>
/// A lightweight <see cref="IAgentRegistry"/> that wraps a single ReAct agent.
/// Every step is executed by the same agent — no routing, no multi-agent selection.
///
/// <para>Use this when your plan does not need specialized sub-agents;
/// a single general-purpose executor is sufficient.</para>
/// </summary>
public class SingleAgentRegistry : IAgentRegistry
{
    private readonly ReActConfig _config;
    private readonly string _agentName;
    private ILogger? _logger;

    /// <summary>
    /// Creates a new <see cref="SingleAgentRegistry"/>.
    /// </summary>
    /// <param name="config">ReAct configuration for the single executor agent.</param>
    /// <param name="agentName">Optional friendly name for the agent (default "Executor").</param>
    public SingleAgentRegistry(ReActConfig config, string agentName = "Executor")
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _logger = _config.Logger ?? NullLogger.Instance;
        _agentName = agentName;
    }

    /// <inheritdoc />
    public IAgent<string>? FindAgentById(string id)
    {
        // SingleAgentRegistry always returns the same agent regardless of ID
        return new ReActAgent<string>(_agentName, _agentName, _config);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<IEvent> ExecuteStepAsync(
        PlanStepState step,
        PlanExecutorAgentRuntimeData planExecutorAgentState,
        string threadId,
        SubAgentRestoreData? restoreData,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // ── Generate sub-agent RunId ──
        // On restore, use a new RunId with the previous RunId as ParentRunId
        // so the sub-agent loads the aggregated messages from the interrupted run.
        string subAgentRunId;
        string? parentRunId = null;

        if (restoreData != null)
        {
            // New branch run from the interrupted sub-agent's run
            subAgentRunId = $"{threadId}_step_{step.Id}_resume_{Guid.NewGuid():N}";
            parentRunId = restoreData.PreviousRunId;
            _logger?.LogInfo("SingleAgentRegistry",
                $"Restoring sub-agent for step '{step.Id}' ({step.Description}): " +
                $"new RunId='{subAgentRunId}', parent='{parentRunId}'");
        }
        else
        {
            subAgentRunId = $"{threadId}_step_{step.Id}";
        }

        var agent = new ReActAgent<string>(
            $"{threadId}_executor",
            _agentName,
            _config);

        // Build the executor input using the "global in System, local in User" pattern.
        // SystemMessage carries the structured plan context (all steps, statuses, results).
        // UserMessage carries only the current step — the immediate action trigger.
        var planContext = planExecutorAgentState.FormatPlanForPrompt();
        var input = new AgentRunInput
        {
            RunId = subAgentRunId,
            ParentRunId = parentRunId,
            SystemMessages =
            [
                new SystemMessage
                {
                    Content =
                        $"You are an executor agent assisting the main planner. " +
                        $"Your task is to complete the currently running step.\n\n" +
                        $"【Current Global Plan Progress】\n{planContext}\n\n" +
                        $"【Behavior Rules】\n" +
                        $"1. Only execute the current step (status ▶). Do NOT pre-execute pending (⏳) steps.\n" +
                        $"2. Use completed step (✅) results as your input references.\n" +
                        $"3. After completing your step, output a clear, structured conclusion for the planner.\n" +
                        $"4. You have access to tools — use them to accomplish the task."
                }
            ],
            InputMessages =
            [
                new UserTextMessage
                {
                    Content = $"Please execute the current step.\n\n" +
                              $"Step to complete: {step.Description}\n\n" +
                              $"Use the available tools and the context from previous steps to accomplish it."
                }
            ]
        };

        Task<AgentRunResult<string>> resultTask;

        await foreach (var evt in agent.StreamAsync(threadId, input, out resultTask, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return evt;
        }

        // Retrieve the final result from the result task instead of checking events
        var agentResult = await resultTask;
        var stepResult = agentResult.Result;
        var stepSucceeded = agentResult.Success;

        // ── Handle interrupt outcomes ──
        // When the sub-agent run was interrupted (e.g., waiting for human input),
        // keep the step as InProgress so it can be resumed later.
        if (agentResult.Outcome?.Type == "interrupt")
        {
            step.Status = StepStatus.InProgress;
            _logger?.LogInfo("SingleAgentRegistry",
                $"Step '{step.Id}' ({step.Description}) interrupted. Keeping step in-progress for resume.");
            yield break;
        }

        switch (stepSucceeded)
        {
            // Update step state
            case true when stepResult != null:
                step.ExecutionOutput = stepResult;
                step.Status = StepStatus.Completed;
                break;
            case true:
                step.ExecutionOutput = "(no result)";
                step.Status = StepStatus.Completed;
                break;
            default:
            {
                var stepError = agentResult.ErrorMessage;
                if (stepError == null && agentResult.Outcome?.Type != null && agentResult.Outcome.Type != "success")
                {
                    stepError = $"Agent run outcome is '{agentResult.Outcome.Type}' (not success)";
                }
                step.ErrorMessage = stepError ?? "Step execution failed with unknown error";
                step.Status = StepStatus.Failed;
                if (stepResult != null)
                {
                    step.ExecutionOutput = stepResult;
                }
                break;
            }
        }
    }
}
