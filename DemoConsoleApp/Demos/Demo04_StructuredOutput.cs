using System.Text.Json;
using System.Text.Json.Serialization;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Context;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
using Nexus.Core.Logger;
using Nexus.Core.ReAct;
using Nexus.Core.Tools;

namespace DemoConsoleApp.Demos;

/// <summary>
/// DEMO 4: ReActAgent with Structured JSON Output (T != string)
/// Uses a structured type to receive parsed JSON results.
/// </summary>
public static class Demo04_StructuredOutput
{
    public static async Task RunAsync(ILlmProvider provider, string model, ILogger logger)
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

        // Stream and capture the structured result via the out parameter
        Task<AgentRunResult<BookRecommendation[]>> resultTask;
        await foreach (var evt in structAgent.StreamAsync("demo-thread-struct", structRunInput, out resultTask))
        {
            Utils.ConsolePrintEvent<BookRecommendation[]>(evt);
        }

        var structResult = await resultTask;
        BookRecommendation[]? structuredResult = structResult.Success ? structResult.Result : null;
        Console.WriteLine();

        if (structuredResult is { Length: > 0 })
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"\n[Structured Result] Deserialized {structuredResult.Length} book(s) from JSON:");
            Console.ResetColor();
            foreach (var book in structuredResult)
            {
                Console.WriteLine($"  - \"{book.Title}\" by {book.Author} ({book.Genre}, {book.Year})");
                Console.WriteLine($"    Why: {book.Reason}");
            }

            var rawJson = JsonSerializer.Serialize(structuredResult, new JsonSerializerOptions { WriteIndented = true });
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
