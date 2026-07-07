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
        foreach (var (toolCallId, funcName, funcArgs, assistantMessageId) in runtime.ToolCallsInThisIteration)
        {
            // ── Resolve tool across all collections ──
            // The LLM may call with a prefixed name like "[BuiltIn] web_search"
            // or just "web_search" (backward-compatible).
            var tool = ResolveTool(funcName);
            ToolResult result;

            if (tool != null)
            {
                try
                {
                    Logger.LogAgentInfo("ReActAgent", $"Executing tool '{funcName}' with args: {funcArgs} (toolCallId={toolCallId})", runtime);
                    result = await tool.ExecuteAsync(funcArgs, runtime, toolCallId, cancellationToken);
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

            // Persist after each tool result
            await PersistContextAsync(threadId, runtime, cancellationToken);

            yield return CreateToolCallResult(toolCallId, result.Content ?? result.ErrorMessage ?? "", "tool");
        }
    }

    // ── Tool resolution across collections ──

    /// <summary>
    /// Resolves a tool by its name across all <see cref="ReActAgent&lt;T&gt;.ToolCollections"/>.
    /// Returns the first matching tool found (iterates collections in order).
    /// If multiple collections have a tool with the same name, the first one wins.
    /// </summary>
    private ITool? ResolveTool(string funcName)
    {
        return ToolCollections
            .Select(collection => collection.Get(funcName)).OfType<ITool>().FirstOrDefault();
    }
}
