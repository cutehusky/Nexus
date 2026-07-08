using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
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
/// output is persisted to the global plan state (<see cref="PlanExecutorAgentRuntimeData"/>).
/// </para>
///
/// <para><b>Interrupt & Checkpoint Support:</b></para>
/// <para>
/// Both the planner phase and the executor (sub-agent) phase can emit interrupts
/// (e.g., tool-call confirmation, user input required). When an interrupt is
/// detected, the full <see cref="PlanExecutorAgentRuntimeData"/> state is serialized
/// into a checkpoint keyed by run ID via <see cref="Context.IStateStorage"/>.
/// On resume, the checkpoint is restored, allowing the plan to continue from
/// where it left off without losing progress.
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
            config.PlannerToolCollections,
            config.ModelConfig,
            config.IncludeSystemPromptEachRequest,
            config.RunStore)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        if (_config.AgentRegistry == null)
            throw new ArgumentNullException(nameof(config), $"{nameof(PlanExecutorConfig)}.{nameof(PlanExecutorConfig.AgentRegistry)} is required.");
        if (_config.PlannerLlmProvider == null)
            throw new ArgumentNullException(nameof(config), $"{nameof(PlanExecutorConfig)}.{nameof(PlanExecutorConfig.PlannerLlmProvider)} is required.");
    }

    /// <inheritdoc />
    protected override AgentRuntimeData CreateRuntimeData(string threadId, string runId, string traceId)
    {
        return new PlanExecutorAgentRuntimeData
        {
            ThreadId = threadId,
            RunId = runId,
            TraceId = traceId,
        };
    }

    /// <inheritdoc />
    protected override async IAsyncEnumerable<IEvent> StreamAsyncCore(
        string threadId,
        AgentRunInput input,
        AgentRuntimeData runtime,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var globalState = (PlanExecutorAgentRuntimeData)runtime;
        globalState.MaxIterations = _config.MaxOuterIterations;

        Logger.LogAgentInfo("PlanExecutorAgent", $"Dual-Layer PlanExecutor starting (maxOuterIterations={globalState.Iteration})", globalState);
        await BuildContextAsync(threadId, input, globalState, cancellationToken);

        yield return CreateRunStarted(threadId, input);
        await PersistContextAsync(threadId, globalState, cancellationToken);

        // ═══════════════════════════════════════════════════
        // OUTER LOOP: Planner ReAct Agent
        // Uses ReActAgent<ExecutionPlan> — AgentBase auto-generates
        // JSON Schema from ExecutionPlan type and auto-parses the response.
        // ═══════════════════════════════════════════════════
        bool shouldSkipPlanner = false;
        while (globalState.TryAdvanceIteration())
        {
            cancellationToken.ThrowIfCancellationRequested();

            Logger.LogAgentInfo("PlanExecutorAgent", $"Outer iteration {globalState.Iteration}/{globalState.MaxIterations}", globalState);
            yield return CreateStepStarted(globalState.Iteration);

            // ── Checkpoint restore detection ──
            // If a checkpoint was restored and ExecutingStepIndex >= 0,
            // it means we were in the middle of step execution.
            // Skip the planner phase and jump directly to step execution.
            // If ExecutingStepIndex < 0, the planner was interrupted,
            // so run the planner normally.
            if (globalState.CheckpointRestored)
            {
                shouldSkipPlanner = globalState.ExecutingStepIndex >= 0;
                globalState.CheckpointRestored = false;

                if (shouldSkipPlanner)
                {
                    Logger.LogAgentInfo("PlanExecutorAgent",
                        $"Checkpoint restored at iteration {globalState.Iteration}, " +
                        $"resuming step execution from index {globalState.ExecutingStepIndex}.",
                        globalState);
                }
                else
                {
                    Logger.LogAgentInfo("PlanExecutorAgent",
                        $"Checkpoint restored at iteration {globalState.Iteration}, " +
                        "restarting planner phase.",
                        globalState);
                }
            }

            // ── Step 1: Planner ReAct agent thinks and manages the plan ──
            // Planner has management-only tools (AppendPlanStep, DeclareFinished, etc.)
            // AgentBase<ExecutionPlan>.BuildLlmRequest() auto-generates JSON schema
            // from ExecutionPlan type for structured output parsing.
            if (!shouldSkipPlanner)
            {
            var plannerReActConfig = BuildPlannerReActConfig();
            var plannerAgent = new ReActAgent<ExecutionPlan>(
                $"{Id}_planner",
                $"{Name}_Planner",
                plannerReActConfig);

            var planContext = globalState.FormatPlanForPrompt();
            var plannerInput = new AgentRunInput
            {
                RunId = $"{input.RunId}_outer_{globalState.Iteration}",
                SystemMessages = [
                    new SystemMessage { Content = $"[Current plan state]:\n{planContext}" }
                ],
                InputMessages = globalState.Iteration == 1
                    ? input.InputMessages
                    : [
                        new UserTextMessage { Content = "Review the step results below and decide what to do next." }
                    ],
            };

            // Stream the planner's ReAct loop
            Logger.LogAgentInfo("PlanExecutorAgent", "Invoking planner ReAct agent...", globalState);
            
            Task<AgentResult<ExecutionPlan>> plannerResultTask;
            await foreach (var plannerEvent in plannerAgent.StreamAsync(threadId, plannerInput, out plannerResultTask, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                    // ── Detect interrupt from planner agent ──
                    if (plannerEvent is RunFinished<ExecutionPlan> plannerRunFinished &&
                        plannerRunFinished.Outcome?.Type == "interrupt")
                    {
                        Logger.LogAgentInfo("PlanExecutorAgent", "Planner agent interrupted. Persisting context and propagating interrupt.", globalState);

                        await PersistContextAsync(threadId, globalState, cancellationToken);

                    yield return plannerEvent; // forward the interrupt RunFinished
                    yield return CreateStepFinished(globalState.Iteration, globalState.IterationUsage);
                    yield return CreateRunFinished(
                        "interrupt",
                        default,
                        globalState.TotalUsage,
                        plannerRunFinished.Outcome.Interrupts!);
                    yield break;
                }

                yield return plannerEvent;
            }

            // Retrieve the final result from the result task instead of checking events
            var plannerAgentResult = await plannerResultTask;
            var planResult = plannerAgentResult.Result;

            // ── Handle planner interrupt / error ──
            // Check if planner was interrupted (not the same as error)
            if (plannerAgentResult.Outcome?.Type == "interrupt")
            {
                Logger.LogAgentInfo("PlanExecutorAgent", "Planner agent interrupted (via result). Persisting context and propagating interrupt.", globalState);
                await PersistContextAsync(threadId, globalState, cancellationToken);

                yield return CreateStepFinished(globalState.Iteration, globalState.IterationUsage);
                yield return CreateRunFinished(
                    "interrupt",
                    default,
                    globalState.TotalUsage,
                    plannerAgentResult.Outcome.Interrupts!);
                yield break;
            }

            if (!plannerAgentResult.Success || planResult == null)
            {
                Logger.LogAgentError("PlanExecutorAgent", "Planner ReAct agent did not produce a valid result.", globalState);
                await PersistContextAsync(threadId, globalState, cancellationToken);
                yield return CreateRunError("Planner did not complete its reasoning cycle.", code: "planner_error");
                yield break;
            }

            // ── Step 2: Check if planner declared task finished ──
            if (globalState.IsTaskGloballyFinished)
            {
                Logger.LogAgentInfo("PlanExecutorAgent", "Planner declared task globally finished.", globalState);
                yield return CreateStepFinished(globalState.Iteration, globalState.IterationUsage);

                if (TryGetOutput(globalState.FinalAggregatedResult, out var result))
                {
                    globalState.StateSnapshot.OutputResult = result;
                    yield return CreateRunFinished("success", result, globalState.TotalUsage);
                }
                else
                {
                    await PersistContextAsync(threadId, globalState, cancellationToken);
                    yield return CreateRunError("Cannot parse final aggregated result.", code: "parse_error", usage: globalState.TotalUsage);
                }
                yield break;
            }
            } // end of if (!shouldSkipPlanner)

            // ── Step 3: Execute pending steps via sub-agents ──
            var pendingSteps = globalState.GetPendingSteps();
            if (pendingSteps.Count == 0)
            {
                Logger.LogAgentInfo("PlanExecutorAgent", "No pending steps to execute. Planner may add more in next iteration.", globalState);
                yield return CreateStepFinished(globalState.Iteration, globalState.IterationUsage);
                continue;
            }

            Logger.LogAgentInfo("PlanExecutorAgent", $"Executing {pendingSteps.Count} pending step(s)...", globalState);

            // Persist before executing sub-agents, so the full plan state is saved
            // in case an interrupt occurs.
            await PersistContextAsync(threadId, globalState, cancellationToken);

            // On restore, skip steps that were already completed or in-progress
            // to jump to the correct position.
            int startIndex = globalState.ExecutingStepIndex >= 0
                ? globalState.ExecutingStepIndex
                : 0;

            for (int i = startIndex; i < pendingSteps.Count; i++)
            {
                var step = pendingSteps[i];
                cancellationToken.ThrowIfCancellationRequested();

                // Skip steps that are already completed/failed/skipped on restore
                if (step.Status != StepStatus.Pending)
                    continue;

                step.Status = StepStatus.InProgress;
                globalState.ExecutingStepIndex = i;

                bool stepInterrupted = false;
                await foreach (var execEvent in _config.AgentRegistry.ExecuteStepAsync(step, globalState, threadId, cancellationToken))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    // ── Detect interrupt from sub-agent execution ──
                    if (execEvent is RunFinished<string> subAgentRunFinished &&
                        subAgentRunFinished.Outcome?.Type == "interrupt")
                    {
                        Logger.LogAgentInfo("PlanExecutorAgent",
                            $"Sub-agent interrupted during step '{step.Id}' ({step.Description}). " +
                            "Saving checkpoint and propagating interrupt.", globalState);

                        stepInterrupted = true;

                        // Persist current plan state before propagating
                        await PersistContextAsync(threadId, globalState, cancellationToken);

                        // Forward the sub-agent's interrupt RunFinished
                        yield return execEvent;
                        yield return CreateStepFinished(globalState.Iteration, globalState.IterationUsage);
                        yield return CreateRunFinished(
                            "interrupt",
                            default,
                            globalState.TotalUsage,
                            subAgentRunFinished.Outcome.Interrupts!);
                        yield break;
                    }

                    yield return execEvent;
                }

                // If we broke out due to interrupt, stop processing remaining steps
                if (stepInterrupted || step.Status == StepStatus.InProgress)
                    break;

                await PersistContextAsync(threadId, globalState, cancellationToken);
            }

            // Check if we exited the loop early due to an interrupt
            if (pendingSteps.Any(s => s.Status == StepStatus.InProgress))
            {
                // Interrupt already handled above with yield break
                // This guard prevents double-emission of StepFinished below
                continue;
            }

            yield return CreateStepFinished(globalState.Iteration, globalState.IterationUsage);
            await PersistContextAsync(threadId, globalState, cancellationToken);
        }

        // ── Max outer iterations reached ──
        Logger.LogAgentError("PlanExecutorAgent", $"Max outer iterations ({_config.MaxOuterIterations}) reached. Producing fallback.", globalState);
        await PersistContextAsync(threadId, globalState, cancellationToken);
        var fallbackOutput = globalState.FormatPlanForPrompt();
        if (TryGetOutput(fallbackOutput, out var fallbackResult))
        {
            globalState.StateSnapshot.OutputResult = fallbackResult;
            yield return CreateRunFinished("success", fallbackResult, globalState.TotalUsage);
        }
        else
        {
            yield return CreateRunError("Maximum iterations reached without a final answer.", code: "max_iterations", usage: globalState.TotalUsage);
        }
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
            RunStore = RunStore,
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
