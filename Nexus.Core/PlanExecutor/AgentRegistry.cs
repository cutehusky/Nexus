using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
using Nexus.Core.Logger;
using Nexus.Core.ReAct;

namespace Nexus.Core.PlanExecutor;

/// <summary>
/// Structured output type for the router agent.
/// The LLM outputs just the selected agent's ID as structured JSON.
/// Auto-generates JSON Schema via <see cref="JsonSchemaGenerator"/>.
/// </summary>
public class AgentSelection
{
    /// <summary>
    /// The unique ID of the agent selected to execute the current step.
    /// </summary>
    [JsonPropertyName("agentId")]
    public string AgentId { get; set; } = string.Empty;
}

/// <summary>
/// Default implementation of <see cref="IAgentRegistry"/>.
///
/// Uses a lightweight ReAct agent (the <b>router</b>) with <see cref="AgentSelection"/>
/// structured output to select which registered executor agent should handle a given step.
/// The router receives the step description and agent catalog, then outputs structured JSON
/// with the selected agent ID via auto-generated JSON Schema.
///
/// <para>Each registered agent has its own <see cref="ReActConfig"/> (LLM provider,
/// tool collections, model config, etc.). The registry does NOT share state between
/// executor runs — each step gets a fresh message context.</para>
/// </summary>
public class AgentRegistry : IAgentRegistry
{
    /// <summary>
    /// Dictionary of registered agents keyed by their unique ID.
    /// Using a dictionary enforces unique agent IDs at registration time.
    /// </summary>
    private readonly Dictionary<string, AgentRegistration> _agents = new(StringComparer.OrdinalIgnoreCase);
    private readonly ReActConfig _routerConfig;
    private readonly ILogger _logger;
    private readonly AgentRegistration? _fallbackAgent;

    /// <summary>
    /// Creates a new <see cref="AgentRegistry"/>.
    /// </summary>
    /// <param name="routerConfig">
    /// Configuration for the router ReAct agent that selects which executor
    /// to use.
    /// </param>
    /// <param name="logger">Optional logger.</param>
    /// <param name="fallbackAgent"></param>
    public AgentRegistry(ReActConfig routerConfig,  AgentRegistration? fallbackAgent = null, ILogger? logger = null)
    {
        _routerConfig = routerConfig ?? throw new ArgumentNullException(nameof(routerConfig));
        _logger = logger ?? NullLogger.Instance;
        _fallbackAgent = fallbackAgent;
    }

    /// <summary>
    /// Finds a registered agent by its unique ID.
    /// Returns null if no agent with the given ID is registered.
    /// O(1) lookup via dictionary.
    /// </summary>
    public IAgent<string>? FindAgentById(string id)
    {
        return _agents.TryGetValue(id, out var reg) ? new ReActAgent<string>(reg.Name, reg.Name, reg.Config) : null;
    }

    /// <summary>
    /// Registers an executor agent that the router can select for step execution.
    /// The agent ID must be unique (case-insensitive).
    /// </summary>
    /// <param name="id">Unique identifier for this agent (used by the router to select it).</param>
    /// <param name="name">Friendly name for this agent (displayed to the router).</param>
    /// <param name="description">Description of what this agent does (shown to the router).</param>
    /// <param name="config">ReAct configuration for this agent (LLM provider, tools, etc.).</param>
    public bool RegisterAgent(string id, string name, string description, ReActConfig config)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Agent ID is required.", nameof(id));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Agent name is required.", nameof(name));
        
        return _agents.TryAdd(id, new AgentRegistration
        {
            Id = id,
            Name = name,
            Description = description,
            Config = config
        });
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<IEvent> ExecuteStepAsync(
        PlanStepState step,
        PlanExecutorAgentRuntimeData planExecutorAgentState,
        string threadId,
        SubAgentRestoreData? restoreData,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (_agents.Count == 0)
        {
            step.Status = StepStatus.Failed;
            step.ErrorMessage = "No executor agents registered.";
            yield break;
        }

        // ── Build the agent catalog for the router ──
        var agentList = _agents.Values.ToList();
        var agentCatalog = string.Join("\n", agentList.Select((a, i) =>
            $"  [{i + 1}] ID: {a.Id}, Name: {a.Name}: {a.Description}"));

        // ── Step 1: Use the router agent to select the best executor ──
        AgentRegistration agentRegistration;
        if (_agents.Count == 1)
        {
            // Only one agent — skip routing
            agentRegistration = agentList[0];
            _logger.LogInfo("AgentRegistry", $"Only one agent registered, auto-selecting '{agentList[0].Name}' ('{agentList[0].Id}') for step: {step.Description}");
        }
        else
        {
            // Use the router ReAct agent to select
            var selectedAgentId = await SelectAgentAsync(step, agentCatalog, threadId, cancellationToken);
            if (string.IsNullOrWhiteSpace(selectedAgentId) || !_agents.TryGetValue(selectedAgentId, out var selectedAgent))
            {
                if (_fallbackAgent != null)
                {
                    agentRegistration = _fallbackAgent;
                    _logger.LogWarning("AgentRegistry", $"Router failed to select a valid agent for step '{step.Id}' ({step.Description}). Using fallback agent '{_fallbackAgent.Name}' ({_fallbackAgent.Id}).");
                }
                else
                {
                    step.Status = StepStatus.Failed;
                    step.ErrorMessage = $"Router failed to select a valid agent for step '{step.Id}' ({step.Description}), and no fallback agent is configured.";
                    _logger.LogError("AgentRegistry", step.ErrorMessage);
                    yield break;
                }
            }
            else
            {
                agentRegistration = selectedAgent;
                _logger.LogInfo("AgentRegistry", $"Router selected agent '{selectedAgent.Name}' ('{selectedAgent.Id}') for step '{step.Id}' ({step.Description}).");
            }
        }
        
        // ── Generate sub-agent RunId ──
        // On restore, use a new RunId with the previous RunId as ParentRunId
        // so the sub-agent loads the aggregated messages from the interrupted run.
        string subAgentRunId;
        string? parentRunId = null;

        if (restoreData != null)
        {
            subAgentRunId = $"{threadId}_step_{step.Id}_resume_{Guid.NewGuid():N}";
            parentRunId = restoreData.PreviousRunId;
            _logger.LogInfo("AgentRegistry",
                $"Restoring sub-agent for step '{step.Id}' ({step.Description}): " +
                $"new RunId='{subAgentRunId}', parent='{parentRunId}', " +
                $"agent='{agentRegistration.Name}'");
        }
        else
        {
            subAgentRunId = $"{threadId}_step_{step.Id}";
        }

        // ── Step 2: Execute the selected agent ──
        var executorAgent = new ReActAgent<string>(agentRegistration.Name, agentRegistration.Name, agentRegistration.Config);

        // Build the executor input using the "global in System, local in User" pattern.
        // SystemMessage carries the structured plan context (all steps, statuses, results).
        // UserMessage carries only the current step — the immediate action trigger.
        var planContext = planExecutorAgentState.FormatPlanForPrompt();
        var stepInput = new AgentRunInput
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

        Task<AgentRunResult<string>> executorResultTask;
        await foreach (var evt in executorAgent.StreamAsync(threadId, stepInput, out executorResultTask, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return evt;
        }

        // Retrieve the final result from the result task instead of checking events
        var executorResult = await executorResultTask;
        var stepResult = executorResult.Result;
        var stepSucceeded = executorResult.Success;

        // ── Step 3a: Handle interrupt outcomes ──
        // When the sub-agent run was interrupted (e.g., waiting for human input),
        // keep the step as InProgress so it can be resumed later.
        // The outer PlanExecutorAgent will detect the RunFinished<string> with
        // "interrupt" outcome in the event stream and propagate it.
        if (executorResult.Outcome?.Type == "interrupt")
        {
            step.Status = StepStatus.InProgress;
            _logger.LogInfo("AgentRegistry",
                $"Step '{step.Id}' ({step.Description}) interrupted. Keeping step in-progress for resume.");
            yield break;
        }

        // ── Step 4: Update step state ──
        switch (stepSucceeded)
        {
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
                var stepError = executorResult.ErrorMessage;
                if (stepError == null && executorResult.Outcome?.Type != null && executorResult.Outcome.Type != "success")
                {
                    stepError = $"Agent run outcome is '{executorResult.Outcome.Type}' (not success)";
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

    /// <summary>
    /// Uses a lightweight ReAct agent with <see cref="AgentSelection"/> structured output
    /// to select the best executor from the catalog.
    /// The router receives the step description and agent catalog, then outputs structured JSON
    /// with the selected agent ID via auto-generated JSON Schema.
    /// </summary>
    private async Task<string?> SelectAgentAsync(
        PlanStepState step,
        string agentCatalog,
        string threadId,
        CancellationToken cancellationToken)
    {
        var routerReActConfig = new ReActConfig
        {
            LlmProvider = _routerConfig.LlmProvider,
            ToolCollections = _routerConfig.ToolCollections,
            ModelConfig = _routerConfig.ModelConfig ?? new ModelConfig
            {
                Temperature = 0.1 // Low temperature for deterministic selection
            },
            SystemPrompt = _routerConfig.SystemPrompt ?? 
                "You are an agent router. Your only job is to select the best agent for a given task. " +
                "Review the step description and the available agents below, then output the selected agent's ID.",
            Logger = _logger,
            RunStore = _routerConfig.RunStore,
            MaxIterations = 3,
            IncludeSystemPromptEachRequest = true,
        };

        // ReActAgent<AgentSelection> uses auto-generated JSON Schema from
        // AgentBase<AgentSelection>.BuildLlmRequest() to tell the LLM to output
        // structured JSON with the "agentId" field.
        var routerAgent = new ReActAgent<AgentSelection>(
            $"{threadId}_router",
            "AgentRouter",
            routerReActConfig);

        var routerInput = new AgentRunInput
        {
            RunId = $"{threadId}_router_{step.Id}",
            InputMessages =
            [
                new UserTextMessage
                {
                    Content = $"Step to execute: {step.Description}\n\nAvailable agents:\n{agentCatalog}\n\nOutput the agentId of the best agent for this step."
                }
            ]
        };

        Task<AgentRunResult<AgentSelection>> routerResultTask;

        await foreach (var _ in routerAgent.StreamAsync(threadId, routerInput, out routerResultTask, cancellationToken))
        {
        }

        var routerResult = await routerResultTask;
        return routerResult.Success ? routerResult.Result?.AgentId : null;
    }

    /// <summary>
    /// Internal registration record for an executor agent.
    /// </summary>
    public class AgentRegistration
    {
        public string Id { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public ReActConfig Config { get; init; } = null!;
    }
}
