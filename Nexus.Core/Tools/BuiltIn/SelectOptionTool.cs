using System;
using System.Collections.Generic;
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

    public override async Task<ToolResult> ExecuteAsync(
        SelectOptionParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(parameters.Prompt))
            return ToolResult.FromError("Prompt is required. Please provide a question or prompt for the selection.");

        if (string.IsNullOrEmpty(parameters.Options))
            return ToolResult.FromError("Options list is required. Please provide a comma-separated list of choices.");

        var optionsList = parameters.Options
            .Split(',')
            .Select(o => o.Trim())
            .Where(o => !string.IsNullOrEmpty(o))
            .ToList();

        if (optionsList.Count == 0)
            return ToolResult.FromError("At least one valid option is required. Please provide non-empty options.");

        if (optionsList.Count == 1)
            return ToolResult.FromError("At least two options are required for a selection. Provide more than one choice.");

        // Format the message with the prompt and available options
        var message = $"{parameters.Prompt}\n\nOptions:\n" +
                      string.Join("\n", optionsList.Select((o, i) => $"  {i + 1}. {o}"));

        // Create a selection interrupt tied to this tool call
        var interrupt = new Interrupt
        {
            Id = Guid.NewGuid().ToString("N"),
            Reason = InterruptReasons.Selection,
            Message = message,
            ToolCallId = toolCallId,
            Metadata = new Dictionary<string, object>
            {
                ["options"] = optionsList,
                ["prompt"] = parameters.Prompt
            }
        };
        
        return await Task.FromResult(ToolResult.FromInterrupt(interrupt));
    }
}
