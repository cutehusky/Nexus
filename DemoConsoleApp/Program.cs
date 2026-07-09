using DemoConsoleApp.Demos;
using Nexus.Core.Logger;
using OpenAI;
using Nexus.OpenAI;
using Spectre.Console;
using dotenv.net;

// Load the .env file into the system environment
DotEnv.Load();

// Read configuration from environment variables
var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
var endpoint = Environment.GetEnvironmentVariable("OPENAI_API_ENDPOINT") ?? "https://api.deepseek.com";
var model = Environment.GetEnvironmentVariable("OPENAI_MODEL") ?? "deepseek-v4-flash";
if (string.IsNullOrEmpty(apiKey))
{
    Console.WriteLine("Error: OPENAI_API_KEY environment variable is not set.");
    return;
}

// ============================================================
// Demo Entry Point
// ============================================================
// var logger = new ConsoleLogger(LogLevel.Info);
var logger = new FileLogger(
    filePath: "logs/nexus.log",
    minLevel: LogLevel.Trace,
    categoryFilter: ["OpenAI"],
    categoryFilterMode: LogFilterMode.Include
);
Console.WriteLine($"Logging to file: {logger.FilePath}");


// Create provider with diagnostic logger
OpenAIClientOptions? clientOptions = null;
if (!string.IsNullOrEmpty(endpoint))
{
    clientOptions = new OpenAIClientOptions { Endpoint = new Uri(endpoint) };
}
var provider = new OpenAiLlmProvider(apiKey, model, clientOptions, logger);

// ── Demo selector ──
AnsiConsole.Write(
    new FigletText("Nexus Agent")
        .Color(Color.Cyan));

AnsiConsole.Write(new Rule("[yellow]Demo Selector[/]") { Justification = Justify.Center });
AnsiConsole.WriteLine();

var choice = AnsiConsole.Prompt(
    new SelectionPrompt<string>()
        .Title("[bold]Select a demo to run:[/]")
        .PageSize(10)
        .MoreChoicesText("[grey](Move up and down to see more demos)[/]")
        .AddChoices(
            "1) Low-Level LLM Streaming",
            "2) ReAct Agent (string output)",
            "3) ReAct Agent with Tool Calls",
            "4) Structured JSON Output",
            "5) [springgreen3]Interactive Agent CLI[/]  ← NEW!",
            "6) [springgreen3]Workflow Engine (DAG Node System)[/]  ← NEW!",
            "7) [springgreen3]MVP CLI Chat Component[/]  ← NEW!",
            "[red]Exit[/]"));

AnsiConsole.Clear();

switch (choice)
{
    case "1) Low-Level LLM Streaming":
        await Demo01_LowLevelStream.RunAsync(provider, model);
        break;

    case "2) ReAct Agent (string output)":
        await Demo02_ReActAgent.RunAsync(provider, model, logger);
        break;

    case "3) ReAct Agent with Tool Calls":
        await Demo03_ToolCall.RunAsync(provider, model, logger);
        break;

    case "4) Structured JSON Output":
        await Demo04_StructuredOutput.RunAsync(provider, model, logger);
        break;

    case "5) [springgreen3]Interactive Agent CLI[/]  ← NEW!":
        await Demo05_InteractiveAgent.RunAsync(provider, model, logger);
        break;

    case "6) [springgreen3]Workflow Engine (DAG Node System)[/]  ← NEW!":
        await Demo06_Workflow.RunAsync();
        break;

    case "7) [springgreen3]MVP CLI Chat Component[/]  ← NEW!":
        await Demo07_CliComponent.RunAsync(provider, model, logger);
        break;

    case "[red]Exit[/]":
        AnsiConsole.MarkupLine("[yellow]Goodbye![/]");
        return;
}

AnsiConsole.WriteLine();
AnsiConsole.MarkupLine("[grey]Demo completed. Press any key to exit…[/]");
Console.ReadKey();
