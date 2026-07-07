using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the select_option tool.
/// The LLM specifies the question/prompt and the available options as a comma-separated list.
/// </summary>
public sealed record SelectOptionParams : IToolParameter
{
    /// <summary>
    /// The question or prompt for the user.
    /// </summary>
    [ToolParameter("The question or prompt describing what the user should choose. Be clear about what each option represents.")]
    public string Prompt { get; init; } = string.Empty;

    /// <summary>
    /// Comma-separated list of options for the user to choose from.
    /// Each option should be a single word or short phrase.
    /// Example: "option1,option2,option3"
    /// </summary>
    [ToolParameter("Comma-separated list of options for the user to choose from (e.g., 'daily,weekly,monthly'). Each option should be concise and descriptive.")]
    public string Options { get; init; } = string.Empty;
}

/// <summary>
/// Presents the user with a list of predefined options to choose from.
/// The agent pauses execution until the user selects an option via the chat UI,
/// then the selected option value is returned as the tool result.
/// Use this tool when the user needs to make a selection from a limited set of choices,
/// such as picking a configuration mode, selecting a file, or choosing a course of action.
/// </summary>
public sealed class SelectOptionTool : ToolBase<SelectOptionParams>
{
    public override string Name => "select_option";
    public override string Description =>
        "Present the user with a list of options to choose from. " +
        "Use this when the user needs to make a selection from predefined choices. " +
        "Provide a clear prompt explaining the decision and comma-separated options. " +
        "The user will see all options displayed and can select one. " +
        "Prefer this over ask_user when the response should be one of a known set of values.";

    /// <summary>
    /// This tool is inherently interactive — it always returns a
    /// <c>Confirmation</c> interrupt. The <c>RequiresApproval</c> mode
    /// (parameter review before execution) is incompatible because it would
    /// intercept the call before the tool's own interrupt is produced.
    /// This override forces <c>RequiresApproval</c> to <c>false</c> and
    /// throws if a caller attempts to set it to <c>true</c>.
    /// </summary>
    public override bool RequiresApproval
    {
        get => false;
        set
        {
            if (value)
                throw new InvalidOperationException(
                    $"{Name} is an interactive tool that inherently requires user interaction. " +
                    "It does not support the RequiresApproval mode.");
        }
    }
    
    public override Task<ToolResult> ExecuteAsync(
        SelectOptionParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(parameters.Prompt))
            return Task.FromResult(ToolResult.FromError("Prompt is required. Please provide a question or prompt for the selection."));

        if (string.IsNullOrWhiteSpace(parameters.Options))
            return Task.FromResult(ToolResult.FromError("Options list is required. Please provide a comma-separated list of choices."));

        var optionsList = parameters.Options
            .Split(',')
            .Select(o => o.Trim())
            .Where(o => !string.IsNullOrEmpty(o))
            .ToList();

        return Task.FromResult(optionsList.Count <= 1 
            ? ToolResult.FromError("At least two valid options are required for selection. Please provide a comma-separated list of choices.") 
            : ToolResult.FromSelectionInterrupt(parameters.Prompt, optionsList));
    }
}
