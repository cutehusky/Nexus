using System.Collections.Generic;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Context;
using Nexus.Core.LLM;
using Nexus.Core.Logger;
using Nexus.Core.ReAct;
using Nexus.Core.Tools;

namespace Nexus.Core.PlanExecutor;

/// <summary>
/// Configuration for the Dual-Layer Plan-Execute agent architecture.
///
/// <para><b>Architecture:</b></para>
/// <list type="bullet">
///   <item><description>
///     <b>Outer Planner ReAct Agent:</b> Uses <see cref="PlannerLlmProvider"/> with
///     <b>management-only tools</b> (AppendPlanStep, UpdateStepStatus, DeclareFinished, GetPlanState).
///     The planner decides what steps to execute next and when the task is complete.
///   </description></item>
///   <item><description>
///     <b>Inner Executor Agents:</b> Specialized sub-agents (search, code, read, etc.)
///     obtained via <see cref="AgentRegistry"/>. Each has its own tool set and LLM provider.
///     Their messages are ephemeral — only the execution output is synced back to global state.
///   </description></item>
/// </list>
/// </summary>
public record PlanExecutorConfig : AgentConfig
{
    // ── Planner LLM ──

    /// <summary>
    /// The LLM provider used for the <b>outer planner ReAct loop</b>.
    /// This agent has access only to management/decision tools.
    /// Typically a more capable reasoning model.
    /// </summary>
    public ILlmProvider PlannerLlmProvider { get; init; } = null!;

    /// <summary>
    /// Optional model configuration for the planner LLM.
    /// Falls back to <see cref="ModelConfig"/> if not set.
    /// </summary>
    public ModelConfig? PlannerModelConfig { get; init; }

    /// <summary>
    /// Optional system prompt specifically for the planner phase.
    /// Falls back to <see cref="AgentConfig.SystemPrompt"/> if not set.
    /// </summary>
    public string? PlannerSystemPrompt { get; init; }

    // ── Tool collections ──

    /// <summary>
    /// Tool collections available to the planner agent.
    /// <b>Must only contain management tools</b> (AppendPlanStep, UpdateStepStatus,
    /// DeclareFinished, GetPlanState) — NOT business execution tools.
    /// </summary>
    public IReadOnlyList<ToolCollection>? PlannerToolCollections { get; init; }

    /// <summary>
    /// Tool collections available to executor sub-agents.
    /// These contain business tools (web search, code execution, file ops, etc.).
    /// Passed to executor agents created by the <see cref="AgentRegistry"/>.
    /// </summary>
    public IReadOnlyList<ToolCollection>? ExecutorToolCollections { get; init; }

    // ── Agent registry ──

    /// <summary>
    /// Registry that routes plan steps to the appropriate specialized sub-agent.
    /// Required for the executor phase.
    /// </summary>
    public IAgentRegistry AgentRegistry { get; init; } = null!;

    // ── Iteration limits (multi-layer meltdown protection) ──

    /// <summary>
    /// Maximum number of outer (planner) ReAct loop iterations.
    /// Each outer iteration = one planner thought cycle + step execution batch.
    /// Default: 5
    /// </summary>
    public int MaxOuterIterations { get; init; } = 5;

    /// <summary>
    /// Maximum number of inner (executor) ReAct loop iterations per step.
    /// Each inner step uses its own ReAct agent which must complete within this limit.
    /// Default: 3
    /// </summary>
    public int MaxInnerIterations { get; init; } = 3;

    // ── Shared infrastructure ──

    /// <summary>
    /// Optional conversation store for persisting and retrieving message history.
    /// </summary>
    public IConversation? ConversationStore { get; init; }

    /// <summary>
    /// Optional state storage for persisting and retrieving agent state snapshots.
    /// </summary>
    public IStateStorage? StateStorage { get; init; }

    /// <summary>
    /// Optional diagnostic logger.
    /// </summary>
    public ILogger? Logger { get; init; }

    /// <summary>
    /// Default model configuration, used as fallback when per-phase configs are not set.
    /// </summary>
    public ModelConfig? ModelConfig { get; init; }

    /// <summary>
    /// Whether to include the system prompt in every LLM request.
    /// </summary>
    public bool IncludeSystemPromptEachRequest { get; init; } = true;
}
