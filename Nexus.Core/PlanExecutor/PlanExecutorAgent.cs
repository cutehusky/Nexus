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
        SubAgentRestoreData? restoreData;

        while (globalState.TryAdvanceIteration())
        {
            cancellationToken.ThrowIfCancellationRequested();

            Logger.LogAgentInfo("PlanExecutorAgent", $"Outer iteration {globalState.Iteration}/{globalState.MaxIterations}", globalState);
            yield return CreateStepStarted(globalState.Iteration);

            // ── Step 0: Handle checkpoint restore detection ──
            (shouldSkipPlanner, restoreData) = HandleCheckpointRestore(globalState, shouldSkipPlanner);

            // ── Step 1: Planner ReAct agent thinks and manages the plan ──
            if (!shouldSkipPlanner)
            {
                var plannerResult = await RunPlannerPhase(threadId, input, globalState, cancellationToken);
                if (plannerResult != null)
                {
                    // Planner emitted terminal event (interrupt/success/error)
                    foreach (var e in plannerResult)
                        yield return e;
                    yield break;
                }
            }

            // ── Step 2: Execute pending steps via sub-agents ──
            await foreach (var stepEvent in ExecutePendingSteps(threadId, globalState, restoreData, cancellationToken))
            {
                yield return stepEvent;
                if (stepEvent is RunFinished<string> or RunError)
                    yield break;
            }
        }

        // ── Max outer iterations reached ──
        Logger.LogAgentError("PlanExecutorAgent", $"Max outer iterations ({_config.MaxOuterIterations}) reached. Producing fallback.", globalState);
        await PersistContextAsync(threadId, globalState, cancellationToken);
        var fallbackOutput = globalState.FormatPlanForPrompt();
        if (TryGetOutput(fallbackOutput, out var fallbackResult))
        {
            globalState.CurrentRun.Result = fallbackResult;
            yield return CreateRunFinished("success", fallbackResult, globalState.TotalUsage);
        }
        else
        {
            yield return CreateRunError("Maximum iterations reached without a final answer.", code: "max_iterations", usage: globalState.TotalUsage);
        }
    }

    // ═══════════════════════════════════════════════════════════════
    // Step 0: Checkpoint restore detection
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Detects whether a checkpoint was restored and determines if the planner
    /// phase should be skipped (resuming step execution directly).
    /// Also builds <see cref="SubAgentRestoreData"/> if sub-agent checkpoint
    /// data is available from the restored state.
    /// </summary>
    private (bool ShouldSkipPlanner, SubAgentRestoreData? RestoreData) HandleCheckpointRestore(
        PlanExecutorAgentRuntimeData globalState,
        bool currentShouldSkipPlanner)
    {
        SubAgentRestoreData? restoreData = null;
        var shouldSkipPlanner = currentShouldSkipPlanner;
        
        if (!globalState.CheckpointRestored)
            return (shouldSkipPlanner, restoreData);

        shouldSkipPlanner = globalState.ExecutingStepIndex >= 0;
        globalState.CheckpointRestored = false;

        // Build restore data if we have sub-agent state from a previous
        // interrupted sub-agent run. This enables the registry to create
        // a new sub-agent branch with the full conversation history.
        if (globalState.SubAgentCheckpoint != null &&
            !string.IsNullOrEmpty(globalState.ExecutorRunId))
        {
            restoreData = new SubAgentRestoreData
            {
                PreviousRunId = globalState.ExecutorRunId!,
                Checkpoint = globalState.SubAgentCheckpoint,
                PendingInterrupts = globalState.SubAgentPendingInterrupts,
                PendingToolCalls = globalState.SubAgentPendingToolCalls,
            };

            Logger.LogAgentInfo("PlanExecutorAgent",
                $"Built SubAgentRestoreData for step index {globalState.ExecutingStepIndex}: " +
                $"PreviousRunId='{restoreData.PreviousRunId}', " +
                $"Checkpoint iteration={globalState.SubAgentCheckpoint.Iteration}, " +
                $"PendingInterrupts={(globalState.SubAgentPendingInterrupts?.Count.ToString() ?? "null")}, " +
                $"PendingToolCalls={(globalState.SubAgentPendingToolCalls?.Count.ToString() ?? "null")}",
                globalState);
        }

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

        return (shouldSkipPlanner, restoreData);
    }

    // ═══════════════════════════════════════════════════════════════
    // Step 1: Planner ReAct phase
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Runs the planner ReAct agent to think, propose steps, review results,
    /// and decide when the task is complete.
    /// Returns null if the planner completed normally (caller continues loop),
    /// or a sequence of terminal events if the planner emitted an interrupt,
    /// finished, or error.
    /// </summary>
    private async Task<IReadOnlyList<IEvent>?> RunPlannerPhase(
        string threadId,
        AgentRunInput input,
        PlanExecutorAgentRuntimeData globalState,
        CancellationToken cancellationToken)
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

        var terminalEvents = new List<IEvent>();
        Task<AgentRunResult<ExecutionPlan>> plannerResultTask;
        await foreach (var plannerEvent in plannerAgent.StreamAsync(threadId, plannerInput, out plannerResultTask, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // ── Detect interrupt from planner agent (via event stream) ──
            if (plannerEvent is RunFinished<ExecutionPlan> plannerRunFinished &&
                plannerRunFinished.Outcome?.Type == "interrupt")
            {
                Logger.LogAgentInfo("PlanExecutorAgent", "Planner agent interrupted. Persisting context and propagating interrupt.", globalState);

                await PersistContextAsync(threadId, globalState, cancellationToken);

                terminalEvents.Add(plannerEvent); // forward the interrupt RunFinished
                terminalEvents.Add(CreateStepFinished(globalState.Iteration, globalState.IterationUsage));
                terminalEvents.Add(CreateRunFinished(
                    "interrupt",
                    default,
                    globalState.TotalUsage,
                    plannerRunFinished.Outcome.Interrupts!));
                return terminalEvents;
            }

            // Forward non-terminal events upstream
            // (terminal events from sub-planner are handled above)
        }

        // Retrieve the final result from the result task
        var plannerAgentResult = await plannerResultTask;
        var planResult = plannerAgentResult.Result;

        // ── Handle planner interrupt (via result) ──
        if (plannerAgentResult.Outcome?.Type == "interrupt")
        {
            Logger.LogAgentInfo("PlanExecutorAgent", "Planner agent interrupted (via result). Persisting context and propagating interrupt.", globalState);
            await PersistContextAsync(threadId, globalState, cancellationToken);

            terminalEvents.Add(CreateStepFinished(globalState.Iteration, globalState.IterationUsage));
            terminalEvents.Add(CreateRunFinished(
                "interrupt",
                default,
                globalState.TotalUsage,
                plannerAgentResult.Outcome.Interrupts!));
            return terminalEvents;
        }

        // ── Handle planner error ──
        if (!plannerAgentResult.Success || planResult == null)
        {
            Logger.LogAgentError("PlanExecutorAgent", "Planner ReAct agent did not produce a valid result.", globalState);
            await PersistContextAsync(threadId, globalState, cancellationToken);
            terminalEvents.Add(CreateRunError("Planner did not complete its reasoning cycle.", code: "planner_error"));
            return terminalEvents;
        }

        // ── Check if planner declared task finished ──
        if (globalState.IsTaskGloballyFinished)
        {
            Logger.LogAgentInfo("PlanExecutorAgent", "Planner declared task globally finished.", globalState);
            terminalEvents.Add(CreateStepFinished(globalState.Iteration, globalState.IterationUsage));

            if (TryGetOutput(globalState.FinalAggregatedResult, out var result))
            {
                globalState.CurrentRun.Result = result;
                terminalEvents.Add(CreateRunFinished("success", result, globalState.TotalUsage));
            }
            else
            {
                await PersistContextAsync(threadId, globalState, cancellationToken);
                terminalEvents.Add(CreateRunError("Cannot parse final aggregated result.", code: "parse_error", usage: globalState.TotalUsage));
            }
            return terminalEvents;
        }

        // Planner completed normally — no terminal event
        return null;
    }

    // ═══════════════════════════════════════════════════════════════
    // Step 2: Execute pending steps via sub-agents
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Executes all pending plan steps via the configured <see cref="IAgentRegistry"/>.
    /// Handles sub-agent interrupts by capturing the sub-agent's state into the
    /// plan checkpoint for self-contained restore.
    /// Yields events from sub-agent execution, or terminal events if an interrupt occurred.
    /// </summary>
    private async IAsyncEnumerable<IEvent> ExecutePendingSteps(
        string threadId,
        PlanExecutorAgentRuntimeData globalState,
        SubAgentRestoreData? restoreData,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var pendingSteps = globalState.GetPendingSteps();
        if (pendingSteps.Count == 0)
        {
            Logger.LogAgentInfo("PlanExecutorAgent", "No pending steps to execute. Planner may add more in next iteration.", globalState);
            yield return CreateStepFinished(globalState.Iteration, globalState.IterationUsage);
            yield break;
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
            await foreach (var execEvent in _config.AgentRegistry.ExecuteStepAsync(step, globalState, threadId, restoreData, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                // ── Detect interrupt from sub-agent execution ──
                if (execEvent is RunFinished<string> subAgentRunFinished &&
                    subAgentRunFinished.Outcome?.Type == "interrupt")
                {
                    stepInterrupted = true;

                    // Capture sub-agent state and emit terminal events
                    var terminalEvents = await CaptureSubAgentInterrupt(
                        threadId, globalState, step, subAgentRunFinished, cancellationToken);
                    foreach (var e in terminalEvents)
                        yield return e;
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
            yield break;
        }

        yield return CreateStepFinished(globalState.Iteration, globalState.IterationUsage);
        await PersistContextAsync(threadId, globalState, cancellationToken);
    }

    // ═══════════════════════════════════════════════════════════════
    // Sub-agent interrupt handling
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Captures the interrupted sub-agent's state into the plan checkpoint
    /// and emits the terminal events (interrupt RunFinished, StepFinished).
    /// </summary>
    private async Task<IReadOnlyList<IEvent>> CaptureSubAgentInterrupt(
        string threadId,
        PlanExecutorAgentRuntimeData globalState,
        PlanStepState step,
        RunFinished<string> subAgentRunFinished,
        CancellationToken cancellationToken)
    {
        Logger.LogAgentInfo("PlanExecutorAgent",
            $"Sub-agent interrupted during step '{step.Id}' ({step.Description}). " +
            "Saving checkpoint and propagating interrupt.", globalState);

        // ── Capture sub-agent state into the plan checkpoint ──
        // This ensures the sub-agent's full state (checkpoint, pending interrupts,
        // pending tool calls) is preserved in the PlanExecutorCheckpoint
        // for a self-contained restore.
        try
        {
            var subAgentRunId = globalState.ExecutorRunId;
            if (!string.IsNullOrEmpty(subAgentRunId))
            {
                var subAgentRun = await RunStore.GetRunAsync(threadId, subAgentRunId);
                if (subAgentRun != null)
                {
                    globalState.CaptureSubAgentState(
                        subAgentRun.Checkpoint,
                        subAgentRunFinished.Outcome!.Interrupts,
                        subAgentRun.PendingToolCalls);

                    Logger.LogAgentInfo("PlanExecutorAgent",
                        $"Captured sub-agent state: Checkpoint iteration={subAgentRun.Checkpoint?.Iteration}, " +
                        $"Messages count={subAgentRun.Messages.Count}, " +
                        $"PendingToolCalls={subAgentRun.PendingToolCalls?.Count ?? 0}",
                        globalState);
                }
            }
        }
        catch (Exception ex)
        {
            Logger.LogAgentWarning("PlanExecutorAgent",
                $"Failed to capture sub-agent state: {ex.Message}. " +
                "Sub-agent will start fresh on restore.", globalState);
        }

        // Persist current plan state (with captured sub-agent state) before propagating
        await PersistContextAsync(threadId, globalState, cancellationToken);

        var terminalEvents = new List<IEvent>
        {
            subAgentRunFinished,
            CreateStepFinished(globalState.Iteration, globalState.IterationUsage),
            CreateRunFinished(
                "interrupt",
                default,
                globalState.TotalUsage,
                subAgentRunFinished.Outcome!.Interrupts!)
        };
        return terminalEvents;
    }

    // ═══════════════════════════════════════════════════════════════
    // Build planner ReAct config
    // ═══════════════════════════════════════════════════════════════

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
