using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
using Nexus.Core.Logger;
using Nexus.Core.ReAct;
using Nexus.Core.Tools;

namespace Nexus.Core.PlanExecutor;

/// <summary>
/// Dual-Layer Plan-Execute agent.
///
/// <para><b>Outer Loop (Planner ReAct):</b></para>
/// <para>
/// A <see cref="ReActAgent{T}"/> with <b>management-only tools</b>
/// (AppendPlanStep, UpdateStepStatus, DeclareFinished, GetPlanState).
/// It thinks, proposes steps, reviews results, and decides when the task is complete.
/// The planner has NO access to business execution tools.
/// </para>
///
/// <para>
/// Uses <see cref="ExecutionPlan"/> as the structured output type, which triggers
/// automatic JSON Schema generation via <see cref="JsonSchemaGenerator"/> and
/// automatic response parsing via <see cref="AgentBase{T}.BuildLlmRequest"/>.
/// No manual schema or parsing code is needed.
/// </para>
///
/// <para><b>Inner Loop (Executor Agents):</b></para>
/// <para>
/// Specialized <see cref="ReActAgent{T}"/> instances (search, code, read, etc.)
/// obtained via <see cref="IAgentRegistry"/>. Each has its own tool collection
/// and LLM provider. Their message context is ephemeral — only the execution
/// output is persisted to the global plan state (<see cref="AdvancedPlanRuntimeData"/>).
/// </para>
///
/// <para><b>Multi-Layer Meltdown Protection:</b></para>
/// <list type="bullet">
///   <item><see cref="PlanExecutorConfig.MaxOuterIterations"/> — planner loop ceiling (default: 5)</item>
///   <item><see cref="PlanExecutorConfig.MaxInnerIterations"/> — per-step executor ceiling (default: 3)</item>
///   <item>Usage tracked separately for planner vs executor phases</item>
/// </list>
/// </summary>
/// <typeparam name="T">The output type (typically <see cref="string"/>).</typeparam>
public class PlanExecutorAgent<T> : AgentBase<T>
{
    private readonly PlanExecutorConfig _config;

    /// <inheritdoc />
    public override AgentConfig Config => _config;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlanExecutorAgent{T}"/>.
    /// </summary>
    public PlanExecutorAgent(string id, string name, PlanExecutorConfig config)
        : base(
            id,
            name,
            config.Logger,
            config.ConversationStore,
            config.StateStorage,
            config.PlannerToolCollections,
            config.ModelConfig,
            config.IncludeSystemPromptEachRequest)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        if (_config.PlannerLlmProvider == null)
            throw new ArgumentNullException(nameof(config), $"{nameof(PlanExecutorConfig)}.{nameof(PlanExecutorConfig.PlannerLlmProvider)} is required.");
    }

    /// <inheritdoc />
    protected override async IAsyncEnumerable<IEvent> StreamAsyncCore(
        string threadId,
        AgentRunInput input,
        AgentRuntimeData runtime,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var globalState = (AdvancedPlanRuntimeData)runtime;
        globalState.MaxOuterIterations = _config.MaxOuterIterations;

        Logger.LogAgentInfo("PlanExecutorAgent", $"Dual-Layer PlanExecutor starting (maxOuterIterations={globalState.MaxOuterIterations})", globalState);
        await LoadContextAsync(threadId, input, globalState, cancellationToken);

        yield return CreateRunStarted(threadId, input);
        globalState.AddNewMessages(input.InputMessages);
        await PersistContextAsync(threadId, globalState, cancellationToken);

        // ═══════════════════════════════════════════════════
        // OUTER LOOP: Planner ReAct Agent
        // Uses ReActAgent<ExecutionPlan> — AgentBase auto-generates
        // JSON Schema from ExecutionPlan type and auto-parses the response.
        // ═══════════════════════════════════════════════════
        while (globalState.TryAdvanceOuterIteration())
        {
            cancellationToken.ThrowIfCancellationRequested();

            Logger.LogAgentInfo("PlanExecutorAgent", $"Outer iteration {globalState.OuterIteration}/{globalState.MaxOuterIterations}", globalState);
            yield return CreateStepStarted(globalState.OuterIteration);

            // ── Step 1: Planner ReAct agent thinks and manages the plan ──
            // Planner has management-only tools (AppendPlanStep, DeclareFinished, etc.)
            // AgentBase<ExecutionPlan>.BuildLlmRequest() auto-generates JSON schema
            // from ExecutionPlan type for structured output parsing.

            var plannerReActConfig = BuildPlannerReActConfig();
            var plannerAgent = new ReActAgent<ExecutionPlan>(
                $"{Id}_planner",
                $"{Name}_Planner",
                plannerReActConfig);

            var planContext = globalState.FormatPlanForPrompt();
            var planContextMessage = new SystemMessage
            {
                Content = $"[Current Plan State]\n{planContext}"
            };

            var plannerInput = new AgentRunInput
            {
                RunId = $"{input.RunId}_outer_{globalState.OuterIteration}",
                InputMessages = globalState.OuterIteration == 1
                    ? input.InputMessages
                    : new[] { new UserTextMessage { Content = "Review the step results below and decide what to do next." } }
            };

            // Stream the planner's ReAct loop
            Logger.LogAgentInfo("PlanExecutorAgent", "Invoking planner ReAct agent...", globalState);
            ExecutionPlan? planResult = null;
            var plannerError = false;

            await foreach (var plannerEvent in plannerAgent.StreamAsync(threadId, plannerInput, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Pass planner events through (reasoning, text, tool calls)
                yield return plannerEvent;

                switch (plannerEvent)
                {
                    case RunFinished<ExecutionPlan> finished:
                        planResult = finished.Result;
                        break;
                    case RunError:
                        plannerError = true;
                        break;
                }
            }

            if (plannerError || planResult == null)
            {
                Logger.LogAgentError("PlanExecutorAgent", "Planner ReAct agent did not produce a valid result.", globalState);
                yield return CreateRunError("Planner did not complete its reasoning cycle.", code: "planner_error");
                yield break;
            }

            // ── Step 2: Check if planner declared task finished ──
            if (globalState.IsTaskGloballyFinished)
            {
                Logger.LogAgentInfo("PlanExecutorAgent", "Planner declared task globally finished.", globalState);
                yield return CreateStepFinished(globalState.OuterIteration, globalState.IterationUsage);

                if (TryGetOutput(globalState.FinalAggregatedResult, out var result))
                {
                    yield return CreateRunFinished("success", result, globalState.TotalUsage);
                }
                else
                {
                    yield return CreateRunError("Cannot parse final aggregated result.", code: "parse_error", usage: globalState.TotalUsage);
                }
                yield break;
            }

            // ── Step 3: Execute pending steps via sub-agents ──
            var pendingSteps = globalState.GetPendingSteps();
            if (pendingSteps.Count == 0)
            {
                Logger.LogAgentInfo("PlanExecutorAgent", "No pending steps to execute. Planner may add more in next iteration.", globalState);
                yield return CreateStepFinished(globalState.OuterIteration, globalState.IterationUsage);
                continue;
            }

            Logger.LogAgentInfo("PlanExecutorAgent", $"Executing {pendingSteps.Count} pending step(s)...", globalState);

            foreach (var step in pendingSteps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                step.Status = StepStatus.InProgress;

                if (_config.AgentRegistry == null)
                {
                    await foreach (var execEvent in ExecuteStepDirectlyAsync(step, threadId, globalState, cancellationToken))
                    {
                        yield return execEvent;
                    }
                }
                else
                {
                    await foreach (var execEvent in _config.AgentRegistry.ExecuteStepAsync(step, threadId, cancellationToken))
                    {
                        yield return execEvent;
                    }
                }

                await PersistContextAsync(threadId, globalState, cancellationToken);
            }

            yield return CreateStepFinished(globalState.OuterIteration, globalState.IterationUsage);
            await PersistContextAsync(threadId, globalState, cancellationToken);
        }

        // ── Max outer iterations reached ──
        Logger.LogAgentError("PlanExecutorAgent", $"Max outer iterations ({_config.MaxOuterIterations}) reached. Producing fallback.", globalState);
        var fallbackOutput = globalState.FormatPlanForPrompt();
        if (TryGetOutput(fallbackOutput, out var fallbackResult))
        {
            yield return CreateRunFinished("success", fallbackResult, globalState.TotalUsage);
        }
        else
        {
            yield return CreateRunError("Maximum iterations reached without a final answer.", code: "max_iterations", usage: globalState.TotalUsage);
        }
    }

    // ── Direct step execution (fallback when no IAgentRegistry is configured) ──

    private async IAsyncEnumerable<IEvent> ExecuteStepDirectlyAsync(
        PlanStepState step,
        string threadId,
        AdvancedPlanRuntimeData globalState,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Logger.LogAgentInfo("PlanExecutorAgent", $"Executing step directly: {step.Description}", globalState);

        var executorRuntime = new AgentRuntimeData
        {
            ThreadId = threadId,
            RunId = $"{globalState.RunId}_step_{step.Id}"
        };

        executorRuntime.AddNewMessage(new UserTextMessage
        {
            Content = step.Description
        });

        var executorModelConfig = _config.ModelConfig ?? new ModelConfig();
        var llmRequest = executorModelConfig.ToLlmRequest(
            executorRuntime.Messages,
            tools: BuildExecutorToolDefinitions(),
            systemPrompt: "Execute the given step using the available tools. Provide a clear result.",
            traceId: globalState.TraceId);

        cancellationToken.ThrowIfCancellationRequested();

        var loggedStream = Logger.LogLlmStream("PlanExecutorAgent-Step", _config.PlannerLlmProvider.StreamAsync(llmRequest, cancellationToken), cancellationToken);
        await foreach (var streamEvent in loggedStream)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var e in LlmEventDispatcher.Dispatch(streamEvent, executorRuntime))
                yield return e;
        }

        if (!executorRuntime.HasToolCallsInThisIteration)
        {
            foreach (var msg in executorRuntime.Messages)
            {
                if (msg is AssistantTextMessage textMsg)
                {
                    step.ExecutionOutput = textMsg.Content;
                    step.Status = StepStatus.Completed;
                    yield break;
                }
            }
            step.ExecutionOutput = "(no output)";
            step.Status = StepStatus.Completed;
            yield break;
        }

        step.ExecutionOutput = "(tools executed - full tool execution not implemented in fallback)";
        step.Status = StepStatus.Completed;
    }

    // ── Build planner ReAct config ──

    private ReActConfig BuildPlannerReActConfig()
    {
        var plannerModelConfig = _config.PlannerModelConfig ?? _config.ModelConfig ?? new ModelConfig();
        var plannerSystemPrompt = _config.PlannerSystemPrompt ?? _config.SystemPrompt;

        // Build the planner's tool collection from config + built-in management tools
        var plannerTools = new List<ToolCollection>();
        if (_config.PlannerToolCollections != null)
        {
            plannerTools.AddRange(_config.PlannerToolCollections);
        }

        // Add built-in planner management tools
        var planningTools = new ToolCollection();
        planningTools.Register(new PlannerTools.DeclareFinishedTool());
        planningTools.Register(new PlannerTools.AppendPlanStepTool());
        planningTools.Register(new PlannerTools.UpdateStepStatusTool());
        planningTools.Register(new PlannerTools.GetPlanStateTool());
        plannerTools.Add(planningTools);

        return new ReActConfig
        {
            LlmProvider = _config.PlannerLlmProvider,
            ToolCollections = plannerTools,
            ModelConfig = plannerModelConfig,
            SystemPrompt = plannerSystemPrompt,
            Logger = Logger,
            ConversationStore = ConversationStore,
            StateStorage = StateStorage,
            MaxIterations = _config.MaxOuterIterations,
            IncludeSystemPromptEachRequest = _config.IncludeSystemPromptEachRequest,
        };
    }

    private IReadOnlyList<LlmToolDefinition>? BuildExecutorToolDefinitions()
    {
        if (_config.ExecutorToolCollections == null || _config.ExecutorToolCollections.Count == 0)
            return null;

        var seen = new HashSet<string>();
        var defs = (from collection in _config.ExecutorToolCollections from def in collection.ToToolDefinitions() where seen.Add(def.Name) select def).ToList();
        return defs.Count > 0 ? defs : null;
    }

    /// <inheritdoc />
    public override string ToString() => $"{GetType().Name}(Id={Id}, Name={Name})";
}
