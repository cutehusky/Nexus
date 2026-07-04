using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.LLM;

namespace DemoConsoleApp;

public class Utils
{
    public static async Task StreamAgentToConsole<T>(
        IAgent<T> agent, 
        string threadId,
        AgentRunInput runInput
    )
    {

        await foreach (var agentEvent in agent.StreamAsync(threadId, runInput))
        {
            ConsolePrintEvent<T>(agentEvent);
        }
    }

    public static void ConsolePrintEvent<T>(IEvent agentEvent)
    {
        // ── Lifecycle events ──
        if (agentEvent is RunStarted runStarted)
        {
            Console.WriteLine(
                $"[RunStarted] threadId={runStarted.ThreadId}, runId={runStarted.RunId}, parentRunId={runStarted.ParentRunId ?? "(none)"}");
            return;
        }

        if (agentEvent is RunFinished<T> runFinished)
        {
            var outcomeType = runFinished.Outcome?.Type ?? "(unknown)";
            var resultStr = runFinished.Result?.ToString() ?? "";
            Console.WriteLine($"[RunFinished] outcome={outcomeType}, result={resultStr}");
            return;
        }

        if (agentEvent is RunError runError)
        {
            Console.WriteLine($"[RunError] code={runError.Code ?? "(none)"}, message={runError.Message}");
            return;
        }

        if (agentEvent is StepStarted stepStarted)
        {
            Console.WriteLine($"\n[StepStarted] name={stepStarted.StepName}");
            return;
        }

        if (agentEvent is StepFinished stepFinished)
        {
            Console.WriteLine($"\n[StepFinished] name={stepFinished.StepName}, usage={stepFinished.Usage?.ToString() ?? "N/A"} tokens");
            return;
        }

        // ── Reasoning events ──
        if (agentEvent is ReasoningStart reasoningStart)
        {
            Console.WriteLine($"\n[ReasoningStart] messageId={reasoningStart.MessageId}");
            return;
        }

        if (agentEvent is ReasoningMessageStart reasoningMsgStart)
        {
            Console.WriteLine(
                $"\n[ReasoningMessageStart] messageId={reasoningMsgStart.MessageId}, role={reasoningMsgStart.Role}");
            return;
        }

        if (agentEvent is ReasoningMessageChunk reasoningChunk)
        {
            if (reasoningChunk.Delta != null)
            {
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.Write(reasoningChunk.Delta);
                Console.ResetColor();
            }

            return;
        }

        if (agentEvent is ReasoningMessageEnd reasoningMsgEnd)
        {
            Console.WriteLine($"\n[ReasoningMessageEnd] messageId={reasoningMsgEnd.MessageId}");
            return;
        }

        if (agentEvent is ReasoningEnd reasoningEnd)
        {
            Console.WriteLine($"\n[ReasoningEnd] messageId={reasoningEnd.MessageId}");
            return;
        }

        if (agentEvent is ReasoningEncryptedValue reasoningEnc)
        {
            Console.WriteLine(
                $"[ReasoningEncryptedValue] subtype={reasoningEnc.Subtype}, entityId={reasoningEnc.EntityId}, encryptedLength={reasoningEnc.EncryptedValue.Length}");
            return;
        }

        // ── Text message events ──
        if (agentEvent is TextMessageStart textMsgStart)
        {
            Console.WriteLine($"\n[TextMessageStart] messageId={textMsgStart.MessageId}, role={textMsgStart.Role}");
            return;
        }

        if (agentEvent is TextMessageContent textContent)
        {
            Console.ForegroundColor = ConsoleColor.White;
            Console.Write(textContent.Delta);
            Console.ResetColor();
            return;
        }

        if (agentEvent is TextMessageEnd textMsgEnd)
        {
            Console.WriteLine($"\n[TextMessageEnd] messageId={textMsgEnd.MessageId}");
            return;
        }

        if (agentEvent is TextMessageChunk textChunk)
        {
            if (textChunk.Delta != null)
            {
                Console.ForegroundColor = ConsoleColor.White;
                Console.Write(textChunk.Delta);
                Console.ResetColor();
            }

            return;
        }

        // ── Tool call events ──
        if (agentEvent is ToolCallStart toolCallStart)
        {
            Console.WriteLine(
                $"\n[ToolCallStart] toolCallId={toolCallStart.ToolCallId}, name={toolCallStart.ToolCallName}");
            return;
        }

        if (agentEvent is ToolCallArgs toolCallArgs)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.Write(toolCallArgs.Delta);
            Console.ResetColor();
            return;
        }

        if (agentEvent is ToolCallChunk toolCallChunk)
        {
            Console.WriteLine(
                $"\n[ToolCallChunk] toolCallId={toolCallChunk.ToolCallId}, name={toolCallChunk.ToolCallName}, delta={toolCallChunk.Delta}");
            return;
        }

        if (agentEvent is ToolCallEnd toolCallEnd)
        {
            Console.WriteLine($"\n[ToolCallEnd] toolCallId={toolCallEnd.ToolCallId}");
            return;
        }

        if (agentEvent is ToolCallResult toolResult)
        {
            var contentPreview = toolResult.Content.Length > 100
                ? toolResult.Content[..100] + "..."
                : toolResult.Content;
            Console.WriteLine(
                $"\n[ToolCallResult] toolCallId={toolResult.ToolCallId}, role={toolResult.Role ?? "(default)"}, content={contentPreview}");
            return;
        }

        // ── State events ──
        if (agentEvent is StateSnapshot stateSnapshot)
        {
            if (stateSnapshot.Snapshot != null)
            {
                Console.WriteLine($"[StateSnapshot] keys={string.Join(", ", stateSnapshot.Snapshot.Variables.Keys)} Usage={stateSnapshot.Snapshot.TotalUsage?.ToString() ?? "N/A"} tokens");
            }

            return;
        }

        if (agentEvent is StateDelta stateDelta)
        {
            Console.WriteLine($"[StateDelta] {stateDelta.Delta.Count} operations");
            return;
        }

        if (agentEvent is MessagesSnapshot messagesSnapshot)
        {
            Console.WriteLine($"[MessagesSnapshot] {messagesSnapshot.Messages.Count} messages");
            return;
        }

        // ── Activity events ──
        if (agentEvent is ActivitySnapshot activitySnapshot)
        {
            Console.WriteLine(
                $"[ActivitySnapshot] messageId={activitySnapshot.MessageId}, type={activitySnapshot.ActivityType}, replace={activitySnapshot.Replace}");
            return;
        }

        if (agentEvent is ActivityDelta activityDelta)
        {
            Console.WriteLine(
                $"[ActivityDelta] messageId={activityDelta.MessageId}, type={activityDelta.ActivityType}, {activityDelta.Patch.Count} patch ops");
            return;
        }

        // ── Special events ──
        if (agentEvent is Raw raw)
        {
            Console.WriteLine($"[Raw] source={raw.Source ?? "(unknown)"}, eventType={raw.Event?.GetType().Name}");
            return;
        }

        if (agentEvent is Custom custom)
        {
            Console.WriteLine($"[Custom] name={custom.Name}, value={custom.Value}");
            return;
        }

        if (agentEvent is MetaEvent meta)
        {
            Console.WriteLine($"[MetaEvent] metaType={meta.MetaType}");
            return;
        }

        // ── Fallback for any unhandled event ──
        if (agentEvent is EventBase eb)
        {
            Console.WriteLine($"[EventBase] type={eb.Type}, id={eb.Id}, ts={eb.Timestamp}");
        }
        else
        {
            Console.WriteLine($"[Unknown IEvent] {agentEvent.GetType().Name}");
        }
    }

    public static async Task<(string Reasoning, string Text)> StreamLlmToConsole(ILlmProvider provider, LlmRequest request)
    {
        var reasoningContent = new System.Text.StringBuilder();
        var textContent = new System.Text.StringBuilder();
        
        await foreach (var streamEvent in provider.StreamAsync(request))
        {
            // ── Reasoning/Thinking content ──
            if (streamEvent is ReasoningDeltaEvent reasoning)
            {
                Console.ResetColor();
                if (reasoningContent.Length == 0)
                {
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.Write("\n[Thinking] ");
                }
                
                Console.ResetColor();
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.Write(reasoning.ReasoningDelta);
                reasoningContent.Append(reasoning.ReasoningDelta);
                continue;
            }

            // ── Text content ──
            if (streamEvent is TextDeltaEvent text)
            {
                Console.ResetColor();
                if (textContent.Length == 0)
                {
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.Write("\n[Text] ");
                }
                
                Console.ResetColor();
                Console.Write(text.ContentDelta);
                textContent.Append(text.ContentDelta);
                continue;
            }

            // ── Tool calls ──
            if (streamEvent is ToolCallStartedEvent tcStarted)
            {
                Console.ResetColor();
                Console.WriteLine($"\n[ToolCall Started] id={tcStarted.ToolCallId}, function={tcStarted.FunctionName}");
                continue;
            }

            if (streamEvent is ToolCallArgumentsEvent tcArgs)
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.Write(tcArgs.ArgumentsDelta);
                Console.ResetColor();
                continue;
            }

            if (streamEvent is ToolCallFinishedEvent tcFinished)
            {
                Console.ResetColor();
                Console.WriteLine($"\n[ToolCall Finished] id={tcFinished.ToolCallId}, function={tcFinished.FunctionName}, args={tcFinished.Arguments}");
                continue;
            }

            // ── Stream completion ──
            if (streamEvent is StreamCompletedEvent completed)
            {
                Console.ResetColor();
                Console.WriteLine($"\n[Stream Complete] FinishReason={completed.FinishReason}, Fingerprint={completed.SystemFingerprint}");
                if (completed.Usage != null)
                {
                    Console.WriteLine($"   Tokens: {completed.Usage.InputTokens} in / {completed.Usage.OutputTokens} out");
                }
                continue;
            }

            // ── Fallback ──
            Console.ResetColor();
            Console.WriteLine($"\n[Unknown LlmStreamEvent] {streamEvent.GetType().Name}");
        }
        
        return (reasoningContent.ToString(), textContent.ToString());
    }
}

