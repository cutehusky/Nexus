using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;

namespace DemoConsoleApp.Demos;

/// <summary>
/// DEMO 1: Low-level ILlmProvider.StreamAsync
/// Handles ALL LlmStreamEvent types (reasoning, text, tool calls, completion).
/// </summary>
public static class Demo01_LowLevelStream
{
    public static async Task RunAsync(ILlmProvider provider, string model)
    {
        Console.WriteLine("+---------------------------------------------+");
        Console.WriteLine("| DEMO 1: Low-level LLM Stream (raw events)  |");
        Console.WriteLine("+---------------------------------------------+");
        Console.WriteLine();

        var llmRequest = new LlmRequest
        {
            Messages = new[]
            {
                new UserTextMessage
                {
                    Content = "Explain quantum entanglement in simple terms. Also, what tools would you use to demonstrate it?"
                }
            }.AsReadOnly(),
            Model = model,
            MaxTokens = 1024,
            Temperature = 0.7f
        };

        Console.Write("Streaming...");
        Console.WriteLine();
        var res = await Utils.StreamLlmToConsole(provider, llmRequest);
        Console.WriteLine();
        Console.WriteLine($"\nStats: Reasoning={res.Reasoning.Length} chars, Answer={res.Text.Length} chars");
    }
}
