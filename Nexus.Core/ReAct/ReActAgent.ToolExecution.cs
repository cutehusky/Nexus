using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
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
        foreach (var (toolCallId, funcName, funcArgs, assistantMessageId) in runtime.ToolCallsInThisIteration)
        {
            var tool = Tools.Get(funcName);
            ToolResult result;

            if (tool != null)
            {
                try
                {
                    Logger.LogAgentEvent("ReActAgent", "ToolExecution", $"tool={funcName}, toolCallId={toolCallId}");
                    result = await tool.ExecuteAsync(funcArgs, runtime, cancellationToken);
                }
                catch (Exception ex)
                {
                    Logger.LogInfo("ReActAgent", $"Tool execution error for '{funcName}': {ex.Message}");
                    result = ToolResult.FromError($"Tool execution error: {ex.Message}");
                }
            }
            else
            {
                Logger.LogInfo("ReActAgent", $"Unknown tool: '{funcName}'");
                result = ToolResult.FromError($"Unknown tool: '{funcName}'");
            }

            // ── Check for interrupt ──
            if (result.IsInterrupted)
            {
                var interrupt = result.Interrupt!;
                Logger.LogAgentEvent("ReActAgent", "ToolInterrupt",
                    $"tool={funcName}, toolCallId={toolCallId}, interruptId={interrupt.Id}, reason={interrupt.Reason}");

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
                await PersistContextAsync(threadId, runtime, cancellationToken);
                
                // Do NOT add a ToolTextMessage for the interrupted tool call.
                // The tool result will be provided by the human on resume.
                // Do NOT persist the tool result — the run is paused.

                yield return CreateToolCallResult(
                    toolCallId,
                    $"Interrupted: {interrupt.Reason}",
                    "interrupt");

                yield break; // Stop executing further tools in this iteration
            }

            runtime.AddNewMessage(new ToolTextMessage
            {
                ToolCallId = toolCallId,
                IsSuccess = result.Success,
                Content = result.Content ?? "",
                Error = result.ErrorMessage
            });

            // Persist after each tool result
            await PersistContextAsync(threadId, runtime, cancellationToken);

            Logger.LogAgentEvent("ReActAgent", "ToolCallResult", $"toolCallId={toolCallId}, resultLength={(result.Content ?? result.ErrorMessage ?? "").Length}");
            yield return CreateToolCallResult(toolCallId, result.Content ?? result.ErrorMessage ?? "", "tool");
        }
    }
}
