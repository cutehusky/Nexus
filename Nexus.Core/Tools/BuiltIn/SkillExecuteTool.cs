using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the skill_execute tool.
/// The LLM specifies the skill name and JSON input parameters.
/// </summary>
public sealed record SkillExecuteParams : IToolParameter
{
    /// <summary>
    /// The name of the skill or plugin to execute.
    /// </summary>
    [ToolParameter("The name of the skill or plugin to execute. Must match a registered skill name exactly.")]
    public string SkillName { get; init; } = string.Empty;

    /// <summary>
    /// JSON-serialized input parameters for the skill.
    /// </summary>
    [ToolParameter("JSON-serialized input parameters for the skill. The structure depends on the specific skill's requirements. Use an empty object '{}' if no parameters are needed.")]
    public string Input { get; init; } = "{}";
}

/// <summary>
/// Executes a named skill, plugin, or extension.
/// Skills are registered capabilities that extend the agent's functionality
/// beyond the built-in tools. Use this when you need to perform specialized
/// operations such as data processing, external API integrations, or
/// domain-specific tasks.
/// </summary>
public sealed class SkillExecuteTool : ToolBase<SkillExecuteParams>
{
    public override string Name => "skill_execute";
    public override string Description =>
        "Execute a named skill or plugin to perform specialized operations. " +
        "Skills extend the agent's capabilities beyond built-in tools — " +
        "use this when you need to perform domain-specific tasks, " +
        "data processing, or external API integrations " +
        "that are not covered by other available tools.";

    public override Task<ToolResult> ExecuteAsync(
        SkillExecuteParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        // Stub — replace with actual skill registry lookup + execution
        return Task.FromResult(ToolResult.FromSuccess(
            $"Skill execute: name='{parameters.SkillName}', input={parameters.Input}\n" +
            "[Note: Skill registry is not configured. Register skills to enable this tool.]"));
    }
}
