using Nexus.Client.CliComponent;
using Nexus.Core.Agent;
using Nexus.Core.LLM;
using Nexus.Core.Logger;
using Nexus.Core.ReAct;
using Nexus.Core.Tools;
using Spectre.Console;

namespace DemoConsoleApp.Demos;

/// <summary>
/// DEMO 7: Coding Agent CLI — MVP-based Chat Component
/// Uses <see cref="CliChatView"/> (View) and <see cref="CliChatPresenter"/> (Presenter)
/// from Nexus.Client.CliComponent — mirroring the Unity AgentDemo MVP architecture,
/// rendered with Spectre.Console instead of Unity UI Toolkit.
///
/// The agent is configured as a senior software engineer assistant with:
/// - Full file system tool access (read, write, edit, search, refactor)
/// - Structured message rendering for code review and editing workflows
/// - Streaming reasoning and tool call display with formatted JSON
/// - Interrupt handling for confirmation before destructive operations
///
/// Example prompts to try:
///   "Find all files that import Spectre.Console"
///   "Read CliChatPresenter.cs and explain how interrupt handling works"
///   "Add XML doc comments to CliChatView.cs"
///   "Search for all usages of IRunStore across the project"
///   "Find the ToolCallMessageView and explain its streaming API"
/// </summary>
public static class Demo07_CliComponent
{
    public static async Task RunAsync(ILlmProvider provider, string model, ILogger logger)
    {
        // ── Welcome ──
        AnsiConsole.Write(new FigletText("Demo 07").Color(Color.Cyan));
        AnsiConsole.Write(new FigletText("MVP CLI Chat").Color(Color.Green));
        AnsiConsole.Write(new Rule("[yellow]Nexus.Client.CliComponent[/]") { Justification = Justify.Center });
        AnsiConsole.WriteLine();

        // ── Configure Agent ──
        var toolCollection = BuiltInTools.CreateCollection();

        var modelConfig = new ModelConfig
        {
            Model = model,
            MaxTokens = 4096,
            Temperature = 0.7f,
        };

        var config = new ReActConfig
        {
            LlmProvider = provider,
            ToolCollections = [toolCollection],
            ModelConfig = modelConfig,
            MaxIterations = 25,
            SystemPrompt =
                "You are a senior software engineer AI assistant with full file system access. " +
                "Your primary role is to help users with software development tasks by reading, " +
                "writing, and modifying code in their project.\n\n" +
                "CORE PRINCIPLES:\n" +
                "1. Before making changes, FIRST read the relevant files to understand the existing code.\n" +
                "2. Use file_search or file_find to locate relevant code before editing.\n" +
                "3. When editing, prefer file_insert, file_edit, or file_apply_diff for surgical changes.\n" +
                "4. Show the user what you found before making changes — display file contents.\n" +
                "5. After changes, verify by reading the modified file back.\n" +
                "6. Be thorough: check for edge cases, error handling, and code quality.\n" +
                "7. Think step by step — don't rush into changes without understanding the codebase.\n\n" +
                "WORKFLOW:\n" +
                "- Understand the request → find relevant files → read them → plan changes → execute → verify\n" +
                "- For refactoring: understand the full context before making changes\n" +
                "- For bug fixes: read the error context, trace the logic, then apply the fix\n" +
                "- For new features: understand the project structure and coding patterns first\n\n" +
                "TOOLS:\n" +
                "  file_list    — list files in a directory (use first to explore)\n" +
                "  file_find    — find files by name pattern (e.g., *.cs, *.json)\n" +
                "  file_search  — search for text/regex patterns in files\n" +
                "  file_read    — read file contents (always read before editing)\n" +
                "  file_write   — write new or overwrite existing files\n" +
                "  file_edit    — replace specific text in a file (surgical edits)\n" +
                "  file_insert  — insert content at a specific line number\n" +
                "  file_delete_lines — delete a range of lines\n" +
                "  file_apply_diff — apply a unified diff patch\n" +
                "  file_copy    — copy a file\n" +
                "  file_rename  — rename a file\n" +
                "  file_delete  — delete a file\n" +
                "  directory_create — create a new directory\n" +
                "  calculate    — evaluate mathematical expressions\n\n" +
                "Be precise, professional, and thorough. Show code diffs when making changes. " +
                "Always confirm with the user before destructive operations (file_delete, file_overwrite).",
            Logger = logger,
        };

        var agent = new ReActAgent<string>("cli-demo-agent", "Nexus CLI Agent", config);

        // ── Show tool table ──
        ShowToolTable(toolCollection);

        // ── Create MVP components ──
        var view = new CliChatView();
        var presenter = new CliChatPresenter(agent, view);

        // ── Show welcome ──
        presenter.ShowWelcome();

        // ── Instructions ──
        AnsiConsole.MarkupLine("[grey]Type [bold]your coding request[/] or use commands: [/]" +
                               "[green]/exit[/], [green]/cancel[/]");
        AnsiConsole.MarkupLine("[grey]Try: [italic]\"Find all files that import Spectre.Console\"[/][/]");
        AnsiConsole.MarkupLine("[grey]Or:   [italic]\"Read the CliChatPresenter and explain how interrupts work\"[/][/]");
        AnsiConsole.MarkupLine("[grey]Or:   [italic]\"Add XML doc comments to CliChatView.cs\"[/][/]");
        AnsiConsole.MarkupLine("[grey]Or:   [italic]\"Search for all usages of IRunStore across the project\"[/][/]");
        AnsiConsole.WriteLine();

        // ── Run the input loop ──
        // The presenter handles all event wiring:
        //   view.StartInputLoop() → fires SendRequested → presenter sends to agent
        //   presenter.StreamAgentRunAsync() → processes IEvent stream → calls view methods
        //   view.ShowInterrupt() → fires prompts → calls presenter.OnInterruptResolved()
        await Task.Run(() => view.StartInputLoop());

        presenter.Dispose();
    }

    private static void ShowToolTable(ToolCollection toolCollection)
    {
        var tools = toolCollection.ToToolDefinitions();
        if (tools.Count == 0) return;

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("[cyan]🔧 Available Tools[/]")
            .AddColumn(new TableColumn("[yellow]Name[/]"))
            .AddColumn(new TableColumn("[yellow]Description[/]"));

        foreach (var tool in tools)
        {
            table.AddRow(
                Markup.Escape(tool.Name),
                Markup.Escape(tool.Description ?? "—"));
        }

        AnsiConsole.Write(table);
        AnsiConsole.WriteLine();
    }
}
