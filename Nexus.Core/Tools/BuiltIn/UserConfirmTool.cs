using System;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the confirm tool.
/// The LLM specifies the action prompt requiring approval and optional context details.
/// </summary>
public sealed record ConfirmParams : IToolParameter
{
    /// <summary>
    /// The action or decision that needs user confirmation.
    /// </summary>
    [ToolParameter("The action or decision description that needs user approval. Clearly state what will happen if approved, so the user can make an informed decision.")]
    public string Prompt { get; init; } = string.Empty;

    /// <summary>
    /// Optional details or context to show the user.
    /// </summary>
    [ToolParameter("Optional additional details, context, rationale, or explanation of risks/consequences to help the user make an informed decision.")]
    public string? Details { get; init; }
}

/// <summary>
/// Pauses the agent to request user confirmation before proceeding with an action.
/// Presents the user with Approve/Deny buttons in the chat UI, then returns
/// the result ("approved" or "denied").
/// Use this tool for sensitive operations requiring human oversight, such as:
/// - Executing potentially destructive operations
/// - Modifying or deleting data
/// - Accessing sensitive information
/// - Making irreversible changes
/// - Any action where policy mandates human approval
/// </summary>
public sealed class UserConfirmTool : ToolBase<ConfirmParams>
{
    public override string Name => "confirm";
    public override string Description =>
        "Request user approval before proceeding with an action. " +
        "Use this when you need human confirmation for sensitive operations " +
        "like modifying data, sending messages, making irreversible changes, " +
        "or any action with significant consequences. " +
        "Provide a clear description of what action needs approval " +
        "and optionally include context about risks or consequences. " +
        "The user will see Approve/Deny buttons in the chat interface to respond.";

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
        ConfirmParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(parameters.Prompt))
            return Task.FromResult(ToolResult.FromError("Prompt is required. Please describe what action needs approval."));
        
        return Task.FromResult(ToolResult.FromConfirmationInterrupt(
            parameters.Prompt,
            parameters.Details));
    }
}
