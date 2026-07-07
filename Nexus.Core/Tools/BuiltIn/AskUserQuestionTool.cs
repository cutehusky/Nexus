using System;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the ask_user tool.
/// The LLM specifies the question to ask the user and optional placeholder text.
/// </summary>
public sealed record AskUserParams : IToolParameter
{
    /// <summary>
    /// The question to ask the user.
    /// </summary>
    [ToolParameter("The question to ask the user. Be clear and specific so the user knows exactly what information is needed.")]
    public string Question { get; init; } = string.Empty;

    /// <summary>
    /// Optional placeholder text for the input field.
    /// </summary>
    [ToolParameter("Optional placeholder text displayed inside the input field to hint at the expected response format.")]
    public string? Placeholder { get; init; }
}

/// <summary>
/// Asks the user a question and waits for their free-form text input.
/// The agent pauses execution until the user types a response in the chat UI,
/// then the response is returned as the tool result.
/// Use this tool when you need information, clarification, or instructions
/// from the user that cannot be answered with simple yes/no or option selection.
/// </summary>
public sealed class AskUserTool : ToolBase<AskUserParams>
{
    public override string Name => "ask_user";
    public override string Description =>
        "Ask the user a question and wait for their text input. " +
        "Use this when you need information, clarification, or instructions " +
        "from the user to proceed with the task. " +
        "The user will see a text input field where they can type their answer. " +
        "Formulate clear, specific questions to get the most useful responses.";
    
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
        AskUserParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(parameters.Question))
            return Task.FromResult(ToolResult.FromError("Question is required. Please provide a question to ask the user."));

        return Task.FromResult(
            ToolResult.FromInputRequiredInterrupt(parameters.Question)
        );
    }
}
