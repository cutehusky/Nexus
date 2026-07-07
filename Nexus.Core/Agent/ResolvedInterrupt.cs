namespace Nexus.Core.Agent;

/// <summary>
/// Defines the possible resolution statuses for an interrupt.
/// Per the AG-UI spec, denials are expressed inside the payload
/// (for example, <c>{ approved: false }</c>), not as a separate status.
/// </summary>
public enum InterruptResolutionStatus
{
    /// <summary>The user provided the required input; the agent should proceed.</summary>
    Resolved,
    /// <summary>The user abandoned without providing meaningful input.</summary>
    Cancelled
}

/// <summary>
/// Represents a resolved interrupt provided by the client when resuming
/// an interrupted agent run. Each resolved interrupt corresponds to an
/// <see cref="Interrupt"/> that was emitted in the previous run's
/// <see cref="Event.RunFinished&lt;T&gt;"/> outcome.
/// </summary>
public class ResolvedInterrupt
{
    /// <summary>
    /// The unique identifier of the <see cref="Interrupt"/> that is being resolved.
    /// Must match the <c>Id</c> of an interrupt from the previous run's outcome.
    /// </summary>
    public string InterruptId { get; init; } = string.Empty;

    /// <summary>
    /// The resolution status of this interrupt.
    /// <c>Resolved</c> — the user provided the required input; the agent should
    /// inject the <see cref="Payload"/> as the tool result and continue.
    /// <c>Cancelled</c> — the user abandoned without providing meaningful input;
    /// the agent should inject a cancellation result for the tool call.
    /// </summary>
    public InterruptResolutionStatus Status { get; init; } = InterruptResolutionStatus.Resolved;

    /// <summary>
    /// Optional payload containing the user's response.
    /// For <c>Resolved</c> interrupts, this is the user's input (which may express
    /// denial inside the payload, e.g., <c>{ approved: false }</c>).
    /// For <c>Cancelled</c>, payload should be omitted.
    /// </summary>
    public object? Payload { get; init; }
}
