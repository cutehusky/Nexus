using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.Logger;
using Nexus.Core.Tools;

namespace Nexus.Core.ReAct;

public partial class ReActAgent<T>
{
    // ── Tool execution ──
    
    private async IAsyncEnumerable<IEvent> ExecuteToolCallsAsync(
        string threadId,
        AgentRuntimeData runtime,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var reactRuntime = (ReActAgentRuntimeData)runtime;

        // Keep executing while there are pending tool calls.
        // After each execution, the tool call is popped from the list.
        while (reactRuntime.HasToolCallsInThisIteration)
        {
            var pendingCall = reactRuntime.ToolCallsInThisIteration[0];
            var toolCallId = pendingCall.Id;
            var funcName = pendingCall.Name;
            var funcArgs = pendingCall.Arguments;
            var assistantMessageId = pendingCall.MessageId;
            
            // Infer IsInterruptResolved from MessageId emptiness:
            // empty MessageId → tool call was registered from an interrupt resolution.
            var isInterruptResolved = pendingCall.IsInterruptResolved;
            
            // ── Resolve tool across all collections ──
            var tool = ResolveTool(funcName);
            ToolResult result;

            if (tool != null)
            {
                try
                {
                    Logger.LogAgentInfo("ReActAgent", $"Executing tool '{funcName}' with args: {funcArgs} (toolCallId={toolCallId}, isInterruptResolved={isInterruptResolved})", runtime);
                    if (isInterruptResolved)
                    {
                        // Interrupt-resolved tool calls use ExecuteAsyncAfterResolve
                        // to respect the (potentially user-edited) arguments.
                        result = await tool.ExecuteAsyncAfterResolve(
                            funcArgs, runtime, toolCallId, cancellationToken);
                        if (result.IsInterrupted)
                            throw new InvalidToolOperationException(
                                $"Tool '{funcName}' (toolCallId={toolCallId}) " +
                                $"returned an interrupt during ExecuteAsyncAfterResolve, which is not allowed. " +
                                $"Tools must return a final result when called from a resolved interrupt.");
                    }
                    else
                    {
                        // Normal LLM-generated tool calls use ExecuteAsync.
                        result = await tool.ExecuteAsync(
                            funcArgs, runtime, toolCallId, cancellationToken);
                    }
                }
                catch (NotImplementedException) when (isInterruptResolved)
                {
                    throw new InvalidOperationException(
                        $"Tool '{funcName}' (toolCallId={toolCallId}) " +
                        $"does not implement ExecuteAsyncAfterResolve, which is required for " +
                        $"handling resolved interrupts. Please implement this method in the tool.");
                }
                catch (InvalidToolOperationException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Logger.LogAgentInfo("ReActAgent", $"Tool execution error for '{funcName}': {ex.Message} (toolCallId={toolCallId})", runtime);
                    result = ToolResult.FromError($"Tool execution error: {ex.Message}");
                }
            }
            else
            {
                Logger.LogAgentInfo("ReActAgent", $"Unknown tool: '{funcName}' (toolCallId={toolCallId})", runtime);
                result = ToolResult.FromError($"Unknown tool: '{funcName}'");
            }
            
            // Remove the executed tool call from the list, regardless of success or failure.
            reactRuntime.RemoveFirstToolCall();
            
            // ── Check for interrupt ──
            if (result.IsInterrupted)
            {
                var interrupt = result.Interrupt!;
                Logger.LogAgentInfo("ReActAgent", $"Tool '{funcName}' interrupted execution: {interrupt.Reason} (toolCallId={toolCallId})", runtime);
                
                // Build metadata from the interrupt's metadata plus tool context
                var metadata = interrupt.Metadata != null
                    ? new Dictionary<string, object>(interrupt.Metadata)
                    : new Dictionary<string, object>();
                metadata["functionName"] = funcName;
                metadata["funcArgs"] = funcArgs;

                runtime.StateSnapshot.PendingInterrupts =
                [
                    new Interrupt
                    {
                        Id = interrupt.Id,
                        Reason = interrupt.Reason,
                        Message = interrupt.Message,
                        ToolCallId = toolCallId,
                        AssistantMessageId = assistantMessageId,
                        ResponseSchema = interrupt.ResponseSchema,
                        ExpiresAt = interrupt.ExpiresAt,
                        Metadata = metadata
                    }
                ];
                // Save remaining tool calls (IsInterruptResolved is inferred from empty MessageId)
                var remainingToolCalls = reactRuntime.ToolCallsInThisIteration.ToList();
                runtime.StateSnapshot.PendingToolCalls = remainingToolCalls.Count > 0
                    ? remainingToolCalls
                    : null;
                runtime.SetRunFinished();
                await PersistContextAsync(threadId, runtime, cancellationToken);

                yield return CreateToolCallResult(
                    toolCallId,
                    $"Interrupted: {interrupt.Reason}",
                    "interrupt");

                yield break;
            }

            runtime.AddNewMessage(result.SubAgentId != null
                ? new SubAgentTextMessage
                {
                    ToolCallId = toolCallId,
                    IsSuccess = result.Success,
                    Content = result.Content ?? "",
                    Error = result.ErrorMessage,
                    SubAgentId = result.SubAgentId,
                    SubThreadId = result.SubThreadId ?? ""
                }
                : new ToolTextMessage
                {
                    ToolCallId = toolCallId,
                    IsSuccess = result.Success,
                    Content = result.Content ?? "",
                    Error = result.ErrorMessage
                });
            await PersistContextAsync(threadId, runtime, cancellationToken);

            yield return CreateToolCallResult(toolCallId, result.Content ?? result.ErrorMessage ?? "", "tool");
        }
    }

    // ── Tool resolution across collections ──

    private ITool? ResolveTool(string funcName)
    {
        return ToolCollections
            .Select(collection => collection.Get(funcName)).OfType<ITool>().FirstOrDefault();
    }
}
