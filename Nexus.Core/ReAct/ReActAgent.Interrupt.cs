using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
using Nexus.Core.Logger;
using Nexus.Core.Tools;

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

            // ── InterruptReasons.ToolCall: replace tool call args with resolved payload ──
            // When the interrupt reason is ToolCall, the resolved payload contains the
            // (potentially user-edited) tool arguments. Create a new LlmToolCall with
            // the updated FunctionArguments so the tool is actually executed on resume.
            if (pendingInterrupt.Reason == InterruptReasons.ToolCall &&
                resolved.Status == InterruptResolutionStatus.Resolved)
            {
                var newArgs =
                    // Serialize the payload to a JSON string for FunctionArguments
                    resolved.Payload != null ? JsonSerializer.Serialize(resolved.Payload) :
                    // No payload provided — keep the original LLM-generated arguments
                    toolCall.FunctionArguments;

                toolCall = toolCall with { FunctionArguments = newArgs };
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
    /// Applies resolved interrupt calls to the runtime.
    /// For <see cref="InterruptReasons.ToolCall"/> interrupts with
    /// <see cref="InterruptResolutionStatus.Resolved"/>, the tool is
    /// actually <em>executed</em> with the (potentially user-edited) arguments.
    /// For all other interrupts, the resolved payload is injected as a tool result.
    /// Yields <see cref="ToolCallResult"/> events for each resolved tool call.
    /// </summary>
    private async IAsyncEnumerable<IEvent> ApplyResolvedCalls(
        ResolvedToolCall[] resolvedCalls,
        AgentRuntimeData runtime,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var item in resolvedCalls)
        {
            var (interrupt, toolCall, resolution) = item;

            // ── InterruptReasons.ToolCall: execute the tool with resolved args ──
            if (interrupt.Reason == InterruptReasons.ToolCall &&
                resolution.Status == InterruptResolutionStatus.Resolved)
            {
                var tool = ResolveTool(toolCall.FunctionName);
                ToolResult result;

                if (tool != null)
                {
                    try
                    {
                        Logger.LogAgentInfo("ReActAgent",
                            $"Executing tool '{toolCall.FunctionName}' after interrupt resume " +
                            $"with args: {toolCall.FunctionArguments} (toolCallId={toolCall.Id})", runtime);
                        result = await tool.ExecuteAsyncAfterResolve(
                            toolCall.FunctionArguments, runtime, toolCall.Id, cancellationToken);
                    }
                    catch (NotImplementedException)
                    {
                        throw new InvalidOperationException(
                            $"Tool '{toolCall.FunctionName}' (toolCallId={toolCall.Id}) " +
                            $"does not implement ExecuteAsyncAfterResolve, which is required for " +
                            $"handling resolved interrupts. Please implement this method in the tool.");
                    }
                    catch (Exception ex)
                    {
                        Logger.LogAgentInfo("ReActAgent",
                            $"Tool execution error for '{toolCall.FunctionName}' after resume: " +
                            $"{ex.Message} (toolCallId={toolCall.Id})", runtime);
                        result = ToolResult.FromError($"Tool execution error: {ex.Message}");
                    }
                }
                else
                {
                    Logger.LogAgentInfo("ReActAgent",
                        $"Unknown tool on resume: '{toolCall.FunctionName}' (toolCallId={toolCall.Id})", runtime);
                    result = ToolResult.FromError($"Unknown tool: '{toolCall.FunctionName}'");
                }

                if (result.IsInterrupted)
                {
                    throw new InvalidOperationException(
                        $"Tool '{toolCall.FunctionName}' (toolCallId={toolCall.Id}) " +
                        $"returned an interrupt during resume, which is not allowed. " +
                        $"Interrupts can only be emitted during the initial run, not on resume.");
                }

                runtime.AddNewMessage(result.SubAgentId != null
                    ? new SubAgentTextMessage
                    {
                        ToolCallId = toolCall.Id,
                        IsSuccess = result.Success,
                        Content = result.Content ?? "",
                        Error = result.ErrorMessage,
                        SubAgentId = result.SubAgentId,
                        SubThreadId = result.SubThreadId ?? ""
                    }
                    : new ToolTextMessage
                    {
                        ToolCallId = toolCall.Id,
                        IsSuccess = result.Success,
                        Content = result.Content ?? "",
                        Error = result.ErrorMessage
                    });
                Logger.LogAgentInfo("ReActAgent",
                    $"Resolved interrupt '{resolution.InterruptId}' → " +
                    $"executed tool '{toolCall.Id}' ({toolCall.FunctionName}), " +
                    $"status={resolution.Status}", runtime);

                yield return CreateToolCallResult(
                    toolCall.Id, result.Content ?? result.ErrorMessage ?? "", "tool");
            }
            else
            {
                // ── Non-ToolCall interrupts: inject payload as tool result ──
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

                // Non-ToolCall interrupts are not sub-agent results; always use ToolTextMessage
                runtime.AddNewMessage(new ToolTextMessage
                {
                    ToolCallId = toolCall.Id,
                    IsSuccess = isResolved,
                    Content = isResolved ? payload : "",
                    Error = isResolved ? null : payload
                });
                Logger.LogAgentInfo("ReActAgent",
                    $"Resolved interrupt '{resolution.InterruptId}' → " +
                    $"tool call '{toolCall.Id}' ({toolCall.FunctionName}), " +
                    $"status={resolution.Status}", runtime);

                yield return CreateToolCallResult(toolCall.Id, payload, "tool");
            }
        }
    }

    // ── Interrupt resume orchestration ──

    /// <summary>
    /// Handles the interrupt resume logic at the start of a run.
    /// Validates the resume request against pending interrupts and applies
    /// resolutions. Yields events on success (including <see cref="ToolCallResult"/>
    /// for each resolved tool call), or a single <see cref="RunError"/> on failure.
    /// For <see cref="InterruptReasons.ToolCall"/> interrupts with
    /// <see cref="InterruptResolutionStatus.Resolved"/>, the tool is actually
    /// executed (not just injected as a result).
    /// </summary>
    private async IAsyncEnumerable<IEvent> HandleResumeInterrupts(
        AgentRunInput input,
        AgentRuntimeData runtime,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var pendingInterrupts = runtime.StateSnapshot.PendingInterrupts;
        switch (pendingInterrupts.Count)
        {
            case 0 when input.ResolvedInterrupts is { Count: > 0 }:
                yield return CreateRunError(
                    "Cannot resume: there are no pending interrupts to resolve. " +
                    "Start a new run without ResolvedInterrupts.",
                    code: "no_pending_interrupts");
                yield break;
            case > 0 when input.ResolvedInterrupts is not { Count: > 0 }:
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

                await foreach (var e in ApplyResolvedCalls(resolvedCalls, runtime, cancellationToken))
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
        return CreateRunError(combinedMessage, "invalid_resume");
    }
}
