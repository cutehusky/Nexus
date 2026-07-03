using System.Text.Json;
using DemoConsoleApp;
using DemoConsoleApp.Demos;
using Nexus.Core.LLM;
using OpenAI;
using Nexus.OpenAI;

// ============================================================
// Demo Entry Point
// ============================================================
var logger = new ConsoleLlmLogger();
logger.LogInfo("Demo", "Starting Nexus Demos");

Console.WriteLine("=== Nexus Agent Framework Demos ===");
Console.WriteLine();

// Read configuration from environment variables
var apiKey = "sk-6375a9ca140d4aef8abe616ccc711d86";
var endpoint = "https://api.deepseek.com";
var model = "deepseek-v4-flash";

// Create provider with diagnostic logger
OpenAIClientOptions? clientOptions = null;
if (!string.IsNullOrEmpty(endpoint))
{
    clientOptions = new OpenAIClientOptions { Endpoint = new Uri(endpoint) };
}
var provider = new OpenAiLlmProvider(apiKey, model, clientOptions, logger);

// await Demo01_LowLevelStream.RunAsync(provider, model);
// Console.WriteLine();
//
// await Demo02_ReActAgent.RunAsync(provider, model, logger);
// Console.WriteLine();

await Demo03_ToolCall.RunAsync(provider, model, logger);
Console.WriteLine();

await Demo04_StructuredOutput.RunAsync(provider, model, logger);
Console.WriteLine();

Console.ResetColor();
Console.WriteLine("\n=== All Demos Complete ===");
logger.LogInfo("Demo", "All demos completed successfully");
