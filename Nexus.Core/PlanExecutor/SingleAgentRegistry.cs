using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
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

    /// <summary>
    /// Creates a new <see cref="SingleAgentRegistry"/>.
    /// </summary>
    /// <param name="config">ReAct configuration for the single executor agent.</param>
    /// <param name="agentName">Optional friendly name for the agent (default "Executor").</param>
    public SingleAgentRegistry(ReActConfig config, string agentName = "Executor")
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _agentName = agentName;
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<IEvent> ExecuteStepAsync(
        PlanStepState step,
        AdvancedPlanRuntimeData planState,
        string threadId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var agent = new ReActAgent<string>(
            $"{threadId}_executor",
            _agentName,
            _config);

        // Build the executor input using the "global in System, local in User" pattern.
        // SystemMessage carries the structured plan context (all steps, statuses, results).
        // UserMessage carries only the current step — the immediate action trigger.
        var planContext = planState.FormatPlanForPrompt();
        var input = new AgentRunInput
        {
            RunId = $"{threadId}_step_{step.Id}",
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

        string? stepResult = null;
        string? stepError = null;
        var stepSucceeded = true;

        await foreach (var evt in agent.StreamAsync(threadId, input, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();

            switch (evt)
            {
                case RunFinished<string> finished:
                    stepResult = finished.Result;
                    if (finished.Outcome != null && finished.Outcome.Type != "success")
                    {
                        stepSucceeded = false;
                        stepError = $"Agent run outcome is '{finished.Outcome.Type}' (not success)";
                    }
                    break;

                case RunError error:
                    stepSucceeded = false;
                    stepError = error.Message;
                    break;
            }

            yield return evt;
        }

        // Update step state
        if (stepSucceeded && stepResult != null)
        {
            step.ExecutionOutput = stepResult;
            step.Status = StepStatus.Completed;
        }
        else if (stepSucceeded)
        {
            step.ExecutionOutput = "(no result)";
            step.Status = StepStatus.Completed;
        }
        else
        {
            step.ErrorMessage = stepError ?? "Step execution failed with unknown error";
            step.Status = StepStatus.Failed;
        }
    }
}
