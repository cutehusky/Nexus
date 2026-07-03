using System.Text.Json;
using System.Text.Json.Serialization;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Context;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
using Nexus.Core.ReAct;
using Nexus.Core.Tools;

namespace DemoConsoleApp.Demos;

/// <summary>
/// DEMO 4: ReActAgent with Structured JSON Output (T != string)
/// Uses a structured type to receive parsed JSON results.
/// </summary>
public static class Demo04_StructuredOutput
{
    public static async Task RunAsync(ILlmProvider provider, string model, ILlmLogger logger)
    {
        Console.WriteLine("+---------------------------------------------+");
        Console.WriteLine("| DEMO 4: Structured JSON output (T != string)|");
        Console.WriteLine("+---------------------------------------------+");
        Console.WriteLine();

        var structModelConfig = new ModelConfig
        {
            Model = model,
            MaxTokens = 2048,
            Temperature = 0.7f,
        };

        var structConfig = new ReActConfig
        {
            LlmProvider = provider,
            Tools = new ToolCollection(),
            ConversationStore = new InMemoryConversation(),
            ModelConfig = structModelConfig,
            MaxIterations = 3,
            SystemPrompt =
                "You are a book recommendation assistant. Always respond with valid JSON matching the requested schema. " +
                "Do not include any text outside the JSON. Use the EXACT JSON structure requested.",
            Logger = logger
        };

        var structAgent = new ReActAgent<BookRecommendation[]>("struct-agent", "StructDemoAgent", structConfig);

        var structRunInput = new AgentRunInput
        {
            RunId = Guid.NewGuid().ToString("N"),
            InputMessages = new[]
            {
                new UserTextMessage
                {
                    Content = @"Recommend 2 books. Respond ONLY with a JSON array of objects, each having:
- ""title"" (string)
- ""author"" (string)
- ""genre"" (string)
- ""year"" (integer)
- ""reason"" (string, why you recommend it)
Do not include markdown formatting or any text outside the JSON array."
                }
            }.AsReadOnly()
        };

        Console.Write("Structured-output agent streaming...");
        Console.WriteLine();

        // Stream and capture the structured result
        BookRecommendation[]? structuredResult = null;
        await foreach (var evt in structAgent.StreamAsync("demo-thread-struct", structRunInput))
        {
            if (evt is RunFinished<BookRecommendation[]> finished)
            {
                structuredResult = finished.Result;
            }

            // Print all events except raw RunFinished<T> (handled above)
            PrintEvent(evt);
        }

        Console.WriteLine();

        if (structuredResult is { Length: > 0 } books)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"\n[Structured Result] Deserialized {books.Length} book(s) from JSON:");
            Console.ResetColor();
            foreach (var book in books)
            {
                Console.WriteLine($"  - \"{book.Title}\" by {book.Author} ({book.Genre}, {book.Year})");
                Console.WriteLine($"    Why: {book.Reason}");
            }

            var rawJson = JsonSerializer.Serialize(books, new JsonSerializerOptions { WriteIndented = true });
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"\n  Raw deserialized JSON:");
            Console.WriteLine($"  {rawJson.Replace("\n", "\n  ")}");
            Console.ResetColor();
        }
        else
        {
            Console.WriteLine("\n[Structured Result] No books returned or deserialization failed.");
        }
    }

    private static void PrintEvent(IEvent evt)
    {
        switch (evt)
        {
            case RunStarted runStarted:
                Console.WriteLine($"[RunStarted] threadId={runStarted.ThreadId}, runId={runStarted.RunId}");
                break;

            case RunFinished<BookRecommendation[]>:
                // Handled by the caller
                break;

            case RunError runError:
                Console.WriteLine($"[RunError] code={runError.Code ?? "(none)"}, message={runError.Message}");
                break;

            case StepStarted stepStarted:
                Console.WriteLine($"\n[StepStarted] name={stepStarted.StepName}");
                break;

            case StepFinished stepFinished:
                Console.WriteLine($"\n[StepFinished] name={stepFinished.StepName}");
                break;

            case ReasoningMessageStart reasoningMsgStart:
                Console.WriteLine($"\n[ReasoningMessageStart] messageId={reasoningMsgStart.MessageId}");
                break;

            case ReasoningMessageChunk reasoningChunk:
                if (reasoningChunk.Delta != null)
                {
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.Write(reasoningChunk.Delta);
                    Console.ResetColor();
                }
                break;

            case ReasoningMessageEnd reasoningMsgEnd:
                Console.WriteLine($"\n[ReasoningMessageEnd] messageId={reasoningMsgEnd.MessageId}");
                break;

            case TextMessageStart textMsgStart:
                Console.WriteLine($"\n[TextMessageStart] messageId={textMsgStart.MessageId}");
                break;

            case TextMessageChunk textChunk:
                if (textChunk.Delta != null)
                {
                    Console.ForegroundColor = ConsoleColor.White;
                    Console.Write(textChunk.Delta);
                    Console.ResetColor();
                }
                break;

            case TextMessageEnd textMsgEnd:
                Console.WriteLine($"\n[TextMessageEnd] messageId={textMsgEnd.MessageId}");
                break;

            case ToolCallStart toolCallStart:
                Console.WriteLine($"\n[ToolCallStart] toolCallId={toolCallStart.ToolCallId}, name={toolCallStart.ToolCallName}");
                break;

            case ToolCallArgs toolCallArgs:
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.Write(toolCallArgs.Delta);
                Console.ResetColor();
                break;

            case ToolCallEnd toolCallEnd:
                Console.WriteLine($"\n[ToolCallEnd] toolCallId={toolCallEnd.ToolCallId}");
                break;

            case ToolCallResult toolResult:
                var contentPreview = toolResult.Content.Length > 100
                    ? toolResult.Content[..100] + "..."
                    : toolResult.Content;
                Console.WriteLine($"\n[ToolCallResult] toolCallId={toolResult.ToolCallId}, content={contentPreview}");
                break;

            case EventBase eb:
                Console.WriteLine($"[EventBase] type={eb.Type}, id={eb.Id}");
                break;

            default:
                Console.WriteLine($"[Unknown IEvent] {evt.GetType().Name}");
                break;
        }
    }
}

/// <summary>
/// Structured output type: a book recommendation.
/// Used with ReActAgent<BookRecommendation[]> to demonstrate JSON structural deserialization.
/// </summary>
internal sealed record BookRecommendation
{
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [JsonPropertyName("author")]
    public string Author { get; init; } = string.Empty;

    [JsonPropertyName("genre")]
    public string Genre { get; init; } = string.Empty;

    [JsonPropertyName("year")]
    public int Year { get; init; }

    [JsonPropertyName("reason")]
    public string Reason { get; init; } = string.Empty;
}
