using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;

namespace Nexus.Core.ReAct;

public partial class ReActAgent<T>
{
    /// <summary>
    /// Describes a single validation error with a machine-readable code.
    /// </summary>
    private sealed record ValidationError(string Message, string Code);

    // ── Expiry check ──

    /// <summary>
    /// Checks whether a pending interrupt has expired based on its <c>ExpiresAt</c> field.
    /// Returns a list (empty when not expired).
    /// </summary>
    private static ValidationError? CheckExpiry(Interrupt interrupt)
    {
        if (string.IsNullOrEmpty(interrupt.ExpiresAt) 
            || !DateTime.TryParse(interrupt.ExpiresAt, out var expiry))
            return null;

        if (DateTime.UtcNow > expiry)
        {
            return new ValidationError(
                $"Interrupt '{interrupt.Id}' expired at {interrupt.ExpiresAt} (UTC now: {DateTime.UtcNow:O}).",
                "interrupt_expired");
        }
        return null;
    }

    // ── Payload validation ──

    /// <summary>
    /// Validates a resolved interrupt's payload against its <c>responseSchema</c>.
    /// Checks required properties and basic type constraints.
    /// Returns a list (empty when valid), collecting <em>all</em> violations found.
    /// </summary>
    private static List<ValidationError> ValidatePayload(
        object? payload,
        IReadOnlyDictionary<string, object>? responseSchema)
    {
        var errors = new List<ValidationError>();

        if (responseSchema is not { Count: > 0 })
            return errors;

        // Serialize the schema to JSON for consistent access via JsonDocument
        string schemaJson;
        try
        {
            schemaJson = JsonSerializer.Serialize(responseSchema);
        }
        catch
        {
            return errors; // Can't validate against an unserializable schema
        }

        using var schemaDoc = JsonDocument.Parse(schemaJson);
        var schema = schemaDoc.RootElement;

        // Check required properties
        if (schema.TryGetProperty("required", out var requiredElement) &&
            requiredElement.ValueKind == JsonValueKind.Array)
        {
            var requiredProps = requiredElement.EnumerateArray()
                .Where(p => p.ValueKind == JsonValueKind.String)
                .Select(p => p.GetString())
                .ToList();

            if (requiredProps.Count > 0)
            {
                // Parse payload as JSON if needed
                JsonElement payloadRoot;
                if (payload is JsonElement je)
                {
                    payloadRoot = je;
                }
                else if (payload != null)
                {
                    try
                    {
                        var payloadJson = JsonSerializer.Serialize(payload);
                        using var payloadDoc = JsonDocument.Parse(payloadJson);
                        payloadRoot = payloadDoc.RootElement.Clone();
                    }
                    catch
                    {
                        errors.Add(new ValidationError("Payload is not valid JSON.", "invalid_payload"));
                        return errors;
                    }
                }
                else
                {
                    errors.Add(new ValidationError("Payload is required but was null.", "invalid_payload"));
                    return errors;
                }

                foreach (var prop in requiredProps)
                {
                    if (prop != null && !payloadRoot.TryGetProperty(prop, out _))
                    {
                        errors.Add(new ValidationError(
                            $"Payload is missing required property: '{prop}'.", "invalid_payload"));
                    }
                }
            }
        }

        return errors;
    }

    // ── Resume validation (accumulates all errors) ──

    /// <summary>
    /// Validates the entire resume request against pending interrupts, collecting
    /// <em>all</em> errors instead of stopping at the first one.
    /// Returns an empty list when the request is fully valid.
    /// </summary>
    private static List<ValidationError> ValidateResume(
        AgentRunInput input,
        AgentRuntimeData runtime)
    {
        var errors = new List<ValidationError>();
        var pendingInterrupts = runtime.StateSnapshot.PendingInterrupts; // guaranteed > 0
        var inputResolved = input.ResolvedInterrupts!; // guaranteed non-null and > 0
        // ── Structural checks ──

        // Build the set of resolved interrupt IDs
        var resolvedIds = inputResolved
            .Select(r => r.InterruptId)
            .ToHashSet();

        // Detect duplicates
        if (resolvedIds.Count != inputResolved.Count)
        {
            errors.Add(new ValidationError(
                "Duplicate interrupt IDs in ResolvedInterrupts. Each interrupt can only be resolved once.",
                "invalid_resume"));
            return errors; // No point validating further if duplicates exist
        }

        // Set equality: every pending interrupt must be resolved exactly once
        var pendingIds = new HashSet<string>(pendingInterrupts.Select(p => p.Id));
        if (!resolvedIds.SetEquals(pendingIds))
        {
            var missing = pendingIds.Except(resolvedIds).ToList();
            var extra = resolvedIds.Except(pendingIds).ToList();
            errors.Add(new ValidationError(
                $"Resolved interrupts do not match pending interrupts. " +
                $"Missing: [{string.Join(", ", missing)}]. " +
                $"Unknown: [{string.Join(", ", extra)}].",
                "invalid_resume"));
            return errors;
        }

        // ── Per-interrupt checks ──

        var pendingByInterruptId = pendingInterrupts.ToDictionary(p => p.Id);

        errors.AddRange(pendingInterrupts.Select(CheckExpiry).OfType<ValidationError>());

        foreach (var resolved in inputResolved)
        {
            if (!pendingByInterruptId.TryGetValue(resolved.InterruptId, out var pending))
                continue;

            // Payload validation — all schema violations are collected
            var payloadErrors = ValidatePayload(resolved.Payload, pending.ResponseSchema);
            errors.AddRange(payloadErrors.Select(pe => new ValidationError($"Payload validation failed for interrupt '{resolved.InterruptId}': {pe.Message}", pe.Code)));
        }

        return errors;
    }

    // ── ResolvedToolCall record ──
    private sealed record ResolvedToolCall(
        Interrupt Interrupt,
        LlmToolCall ToolCall,
        ResolvedInterrupt Resolution);

    // ── Resolution helpers (accumulates all build errors) ──

    /// <summary>
    /// Attempts to build resolved tool calls for every resolved interrupt.
    /// Returns the calls and <em>all</em> errors encountered, so that the caller
    /// can report a complete picture to the client.
    /// </summary>
    private static (ResolvedToolCall[] Calls, List<ValidationError> Errors) TryBuildResolvedCalls(
        AgentRunInput input,
        AgentRuntimeData runtime)
    {
        var pendingInterrupts = runtime.StateSnapshot.PendingInterrupts;
        var pendingByInterruptId = pendingInterrupts.ToDictionary(p => p.Id);
        var assistantMessagesById = BuildAssistantMessageMap(runtime.Messages);
        var errors = new List<ValidationError>();
        var results = new List<ResolvedToolCall>();

        foreach (var resolved in input.ResolvedInterrupts!)
        {
            if (!pendingByInterruptId.TryGetValue(resolved.InterruptId, out var pendingInterrupt))
            {
                // Already reported by ValidateResume set-equality check; skip silently.
                continue;
            }

            if (!TryFindToolCall(assistantMessagesById, pendingInterrupt, out var toolCall))
            {
                errors.Add(new ValidationError(
                    $"Cannot locate tool call (toolCallId='{pendingInterrupt.ToolCallId}', " +
                    $"assistantMessageId='{pendingInterrupt.AssistantMessageId}') " +
                    $"for interrupt '{resolved.InterruptId}'. The conversation history may " +
                    $"be corrupted or the assistant message has been pruned.",
                    "corrupted_runtime"));
                continue;
            }

            results.Add(new ResolvedToolCall(pendingInterrupt, toolCall, resolved));
        }

        return (results.ToArray(), errors);
    }

    private static Dictionary<string, AssistantMessage> BuildAssistantMessageMap(
        IReadOnlyList<IMessage> messages)
    {
        var map = new Dictionary<string, AssistantMessage>(messages.Count);
        foreach (var msg in messages)
        {
            if (msg is AssistantMessage am)
            {
                // Last occurrence wins (messages are append-only, later = more recent)
                map[am.Id] = am;
            }
        }
        return map;
    }

    private static bool TryFindToolCall(
        Dictionary<string, AssistantMessage> assistantMessagesById,
        Interrupt pendingInterrupt,
        [NotNullWhen(true)] out LlmToolCall? foundToolCall)
    {
        foundToolCall = null;

        if (string.IsNullOrEmpty(pendingInterrupt.ToolCallId))
            return false;

        if (string.IsNullOrEmpty(pendingInterrupt.AssistantMessageId) ||
            !assistantMessagesById.TryGetValue(pendingInterrupt.AssistantMessageId, out var assistantMsg) ||
            assistantMsg.ToolCalls is not { Count: > 0 }) 
            return false;
        
        foundToolCall = assistantMsg.ToolCalls.FirstOrDefault(tc => tc.Id == pendingInterrupt.ToolCallId);
        return foundToolCall != null;
    }
    
    /// <summary>
    /// Applies resolved interrupt calls to the runtime: injects tool result messages
    /// and yields <see cref="ToolCallResult"/> events for each resolved tool call.
    /// </summary>
    private static IEnumerable<IEvent> ApplyResolvedCalls(
        ResolvedToolCall[] resolvedCalls,
        AgentRuntimeData runtime,
        ILlmLogger logger)
    {
        var events = new List<IEvent>();
        foreach (var item in resolvedCalls)
        {
            var (_, toolCall, resolution) = item;

            // Serialize payload deterministically — ToString() on Dictionary<,>
            // or arbitrary objects produces type names, not content.
            string payload;
            switch (resolution.Status)
            {
                case InterruptResolutionStatus.Resolved:
                    payload = resolution.Payload != null
                        ? JsonSerializer.Serialize(resolution.Payload)
                        : "";
                    break;
                case InterruptResolutionStatus.Cancelled:
                    payload = resolution.Payload != null
                        ? JsonSerializer.Serialize(resolution.Payload)
                        : "Interrupt was cancelled";
                    break;
                default:
                    payload = resolution.Payload?.ToString() ?? "Unknown resolution status";
                    break;
            }

            var isResolved = resolution.Status == InterruptResolutionStatus.Resolved;

            var toolResultMsg = new ToolTextMessage
            {
                ToolCallId = toolCall.Id,
                IsSuccess = isResolved,
                Content = isResolved ? payload : "",
                Error = isResolved ? null : payload
            };

            runtime.AddNewMessage(toolResultMsg);
            logger.LogInfo("ReActAgent",
                $"Resolved interrupt '{resolution.InterruptId}' → " +
                $"tool call '{toolCall.Id}' ({toolCall.FunctionName}), " +
                $"status={resolution.Status}");

            // Emit ToolCallResult event against the original toolCallId
            // (per AG-UI spec: the resumed run emits ToolCallResult, not
            //  ToolCallStart/ToolCallArgs/ToolCallEnd).
            events.Add(CreateToolCallResult(toolCall.Id, payload, "tool"));
        }
        return events;
    }

    // ── Interrupt resume orchestration ──

    /// <summary>
    /// Handles the interrupt resume logic at the start of a run.
    /// Validates the resume request against pending interrupts and applies
    /// resolutions. Yields events on success (including <see cref="ToolCallResult"/>
    /// for each resolved tool call), or a single <see cref="RunError"/> on failure.
    /// </summary>
    private IEnumerable<IEvent> HandleResumeInterrupts(
        AgentRunInput input,
        AgentRuntimeData runtime)
    {
        var pendingInterrupts = runtime.StateSnapshot.PendingInterrupts;
        switch (pendingInterrupts.Count)
        {
            case 0 when input.ResolvedInterrupts is { Count: > 0 }:
                Logger.LogAgentEvent("ReActAgent", "RunError",
                    $"thread has no pending interrupts but ResolvedInterrupts were provided");
                yield return CreateRunError(
                    "Cannot resume: there are no pending interrupts to resolve. " +
                    "Start a new run without ResolvedInterrupts.",
                    code: "no_pending_interrupts");
                yield break;
            case > 0 when input.ResolvedInterrupts is not { Count: > 0 }:
                Logger.LogAgentEvent("ReActAgent", "RunError",
                    $"thread has {pendingInterrupts.Count} pending interrupt(s) but no ResolvedInterrupts provided");
                yield return CreateRunError(
                    "Cannot start a new run: there are unresolved interrupts from the previous run. " +
                    "Provide ResolvedInterrupts to resume, or clear the pending interrupts manually.",
                    code: "pending_interrupts");
                yield break;
            case > 0:
            {
                // Collect all validation errors before deciding to fail
                var validationErrors = ValidateResume(input, runtime);
                if (validationErrors.Count > 0)
                {
                    yield return CreateResumeErrorFromValidationErrors(validationErrors);
                    yield break;
                }
                
                var (resolvedCalls, buildErrors) = TryBuildResolvedCalls(input, runtime);
                if (buildErrors.Count > 0)
                {
                    yield return CreateResumeErrorFromValidationErrors(buildErrors);
                    yield break;
                }

                foreach (var e in ApplyResolvedCalls(resolvedCalls, runtime, Logger))
                    yield return e;

                runtime.StateSnapshot.PendingInterrupts = [];
                yield break;
            }
            default:
                yield break;
        }
    }
    
    private RunError CreateResumeErrorFromValidationErrors(List<ValidationError> errors)
    {
        var combinedMessage = string.Join("; ", errors.Select(e => e.Message));
        Logger.LogAgentEvent("ReActAgent", "RunError", combinedMessage);
        return CreateRunError(combinedMessage, "invalid_resume");
    }
}
