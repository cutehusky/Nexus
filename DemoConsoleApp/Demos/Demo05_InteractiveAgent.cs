using System.Text;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
using Nexus.Core.Logger;
using Nexus.Core.ReAct;
using Nexus.Core.Tools;
using Spectre.Console;

// ReSharper disable once CheckNamespace — tools belong in the Demos namespace

namespace DemoConsoleApp.Demos;

/// <summary>
/// DEMO 5: Interactive ReAct Agent CLI using Spectre.Console
/// Provides a rich terminal UI for conversing with the agent in real time.
/// Supports tool calling, reasoning display, and session-level conversation persistence.
/// </summary>
public static class Demo05_InteractiveAgent
{
    public static async Task RunAsync(ILlmProvider provider, string model, ILogger logger)
    {
        // ── Welcome Screen ──
        AnsiConsole.Write(
            new FigletText("Nexus Agent")
                .Color(Color.Cyan));

        AnsiConsole.Write(
            new FigletText("Interactive Demo")
                .Color(Color.Green));

        AnsiConsole.Write(new Rule("[yellow]Spectre.Console[/]") { Justification = Justify.Center });
        AnsiConsole.WriteLine();

        // ── File-based Storage ──
        var conversationStore = new FileConversation("data/conversations");
        var stateStorage = new FileStateStorage("data/states");

        // Show storage info
        var storagePanel = new Panel(
                new Markup(
                    $"[grey]Conversations:[/] [cyan]{Path.GetFullPath("data/conversations")}[/]\n" +
                    $"[grey]State files:  [/] [cyan]{Path.GetFullPath("data/states")}[/]"))
            .Header("[yellow]💾 File-Based Storage[/]")
            .HeaderAlignment(Justify.Left)
            .BorderColor(Color.Yellow)
            .Border(BoxBorder.Rounded)
            .Padding(new Padding(2, 1, 2, 1));
        AnsiConsole.Write(storagePanel);
        AnsiConsole.WriteLine();

        // ── Configuration ──
        var modelConfig = new ModelConfig
        {
            Model = model,
            MaxTokens = 4096,
            Temperature = 0.7f,
        };

        // Register tools (reusing tools from Demo03 + interrupt-aware tool)
        var toolCollection = new ToolCollection();
        toolCollection.Register(new GetCurrentTimeTool());
        toolCollection.Register(new CalculateTool());
        toolCollection.Register(new SendMessageTool());

        var config = new ReActConfig
        {
            LlmProvider = provider,
            Tools = toolCollection,
            ModelConfig = modelConfig,
            MaxIterations = 10,
            ConversationStore = conversationStore,
            StateStorage = stateStorage,
            SystemPrompt =
                "You are a helpful AI assistant with access to tools. When asked questions that require " +
                "real-time data or computation, use the available tools to get accurate answers.\n\n" +
                "Available tools:\n" +
                "- get_current_time: Returns the current UTC date and time.\n" +
                "- calculate: Performs arithmetic expressions (e.g., '2 + 2', '150 * 3.14', '(100 - 20) / 4').\n" +
                "- send_message: Sends a message to a recipient. Requires user confirmation before sending. " +
                "The user will be prompted to approve or cancel.\n\n" +
                "Be conversational, concise, and helpful.",
            Logger = logger,
        };

        var agent = new ReActAgent<string>("interactive-agent", "Nexus Assistant", config);

        // ── Show available tools ──
        ShowToolTable(toolCollection);

        // ── Session management ──
        var currentSession = $"session-{DateTime.Now:yyyyMMdd}";
        var sessionDir = Path.GetFullPath("data/conversations");

        AnsiConsole.MarkupLine(
            $"[grey]Session: [bold yellow]{Markup.Escape(currentSession)}[/] — " +
            $"type [green]/new[/] for new session, [green]/sessions[/] to list[/]");
        AnsiConsole.MarkupLine("[grey]Type [bold]your message[/] to chat, or use commands: " +
                               "[/][green]/exit[/], [green]/help[/], [green]/tools[/], [green]/clear[/]");
        AnsiConsole.WriteLine();

        // ── Interactive Loop ──
        var threadId = currentSession;

        while (true)
        {
            // ── Prompt for user input ──
            var input = AnsiConsole.Prompt(
                new TextPrompt<string>($"[bold springgreen3]You[/] [dim]({Markup.Escape(threadId)})>[/] ")
                    .PromptStyle("white")
                    .AllowEmpty());

            if (string.IsNullOrWhiteSpace(input))
                continue;

            // ── Handle commands ──
            var commandHandled = HandleCommand(input, toolCollection, ref threadId, sessionDir);
            if (commandHandled)
                continue;

            // ── Run agent (may involve interrupt → resume cycle) ──
            var currentInput = input;
            while (true)
            {
                // Prepare agent input
                var runInput = new AgentRunInput
                {
                    RunId = Guid.NewGuid().ToString("N"),
                    InputMessages = new UserMessage[]
                    {
                        new UserTextMessage { Content = currentInput }
                    }.AsReadOnly(),
                };

                // Stream agent response
                var interrupt = await StreamAgentResponseAsync(agent, threadId, runInput);

                // If no interrupt, we're done with this turn
                if (interrupt == null)
                    break;

                // ── Handle interrupt: prompt user for resolution ──
                AnsiConsole.WriteLine();
                var interruptPanel = new Panel(
                        new Markup(
                            $"[yellow]⚠️  Interrupt:[/] [bold]{Markup.Escape(interrupt.Reason)}[/]\n" +
                            $"[grey]{Markup.Escape(interrupt.Message ?? "No additional details.")}[/]"))
                    .Header("[yellow]🛑 Action Required[/]")
                    .HeaderAlignment(Justify.Left)
                    .BorderColor(Color.Yellow)
                    .Border(BoxBorder.Rounded)
                    .Padding(new Padding(2, 1, 2, 1));
                AnsiConsole.Write(interruptPanel);

                var resolveChoice = AnsiConsole.Prompt(
                    new SelectionPrompt<string>()
                        .Title("[yellow]How would you like to proceed?[/]")
                        .AddChoices(
                            "[green]Approve and proceed[/]",
                            "[red]Cancel and reject[/]"));

                AnsiConsole.WriteLine();

                var isApproved = resolveChoice.StartsWith("[green]");

                // Prepare resolved interrupt for resume
                var resolvedInterrupts = new List<ResolvedInterrupt>
                {
                    new()
                    {
                        InterruptId = interrupt.Id,
                        Status = isApproved
                            ? InterruptResolutionStatus.Resolved
                            : InterruptResolutionStatus.Cancelled,
                        Payload = isApproved
                            ? new { approved = true, response = "User approved the action." }
                            : new { approved = false, response = "User rejected the action." }
                    }
                };

                // Resume the agent with the resolved interrupt
                // Use a separate variable — `var runInput` above creates a new
                // variable each while iteration, so reassignment would be lost.
                var resumeInput = new AgentRunInput
                {
                    RunId = Guid.NewGuid().ToString("N"),
                    InputMessages = Array.Empty<UserMessage>(),
                    ResolvedInterrupts = resolvedInterrupts.AsReadOnly()
                };

                AnsiConsole.MarkupLine(
                    isApproved
                        ? "[green]✅ Approved! Resuming agent…[/]"
                        : "[red]❌ Rejected. Notifying agent…[/]");
                AnsiConsole.WriteLine();

                // Stream the resume — may trigger further interrupts
                interrupt = await StreamAgentResponseAsync(agent, threadId, resumeInput);
                if (interrupt == null)
                    break;
                // If there's another interrupt, loop continues naturally
            }

            AnsiConsole.WriteLine();
        }
    }

    /// <returns>The pending <see cref="Interrupt"/> if the run was interrupted, or null on success/error.</returns>
    private static async Task<Interrupt?> StreamAgentResponseAsync(
        ReActAgent<string> agent,
        string threadId,
        AgentRunInput runInput)
    {
        var reasoningBuilder = new StringBuilder();
        var textBuilder = new StringBuilder();
        var inReasoning = false;

        await foreach (var evt in agent.StreamAsync(threadId, runInput))
        {
            switch (evt)
            {
                // ── Reasoning ──
                case ReasoningMessageStart:
                    inReasoning = true;
                    reasoningBuilder.Clear();
                    break;

                case ReasoningMessageChunk chunk when chunk.Delta is { Length: > 0 }:
                    reasoningBuilder.Append(chunk.Delta);
                    break;

                case ReasoningMessageEnd when inReasoning && reasoningBuilder.Length > 0:
                    inReasoning = false;
                    var reasoningPanel = new Panel(
                            new Markup($"[grey]{Markup.Escape(reasoningBuilder.ToString().TrimEnd())}[/]"))
                        .Header("[grey]🧠 Reasoning[/]")
                        .HeaderAlignment(Justify.Left)
                        .BorderColor(Color.Grey)
                        .Border(BoxBorder.Rounded)
                        .Padding(new Padding(2, 0, 2, 0));
                    AnsiConsole.Write(reasoningPanel);
                    break;

                // ── Text content ──
                case TextMessageStart:
                    textBuilder.Clear();
                    break;

                case TextMessageContent content:
                    textBuilder.Append(content.Delta);
                    break;

                case TextMessageChunk chunk when chunk.Delta is { Length: > 0 }:
                    textBuilder.Append(chunk.Delta);
                    break;

                case TextMessageEnd when textBuilder.Length > 0:
                    var finalText = textBuilder.ToString().TrimEnd();
                    if (finalText.Length > 0)
                    {
                        var textPanel = new Panel(
                                new Markup(Markup.Escape(finalText)))
                            .Header($"[aqua]🤖 {agent.Name}[/]")
                            .HeaderAlignment(Justify.Left)
                            .BorderColor(Color.Aqua)
                            .Border(BoxBorder.Rounded)
                            .Padding(new Padding(2, 1, 2, 1));
                        AnsiConsole.Write(textPanel);
                    }
                    break;

                // ── Tool calls ──
                case ToolCallStart toolStart:
                    AnsiConsole.MarkupLine(
                        $"[darkorange]🔧 Calling tool:[/] [bold]{Markup.Escape(toolStart.ToolCallName)}[/]");
                    break;

                case ToolCallArgs toolArgs:
                    if (toolArgs.Delta.Length > 0)
                    {
                        AnsiConsole.Markup($"[grey]{Markup.Escape(toolArgs.Delta)}[/]");
                    }
                    break;

                case ToolCallEnd:
                    AnsiConsole.WriteLine();
                    break;

                case ToolCallResult toolResult:
                    var resultPreview = toolResult.Content.Length > 150
                        ? toolResult.Content[..150] + "…"
                        : toolResult.Content;
                    var resultPanel = new Panel(
                            new Markup($"[green]{Markup.Escape(resultPreview)}[/]"))
                        .Header("[green]📦 Tool Result[/]")
                        .HeaderAlignment(Justify.Left)
                        .BorderColor(Color.Green)
                        .Border(BoxBorder.Rounded)
                        .Padding(new Padding(2, 0, 2, 0));
                    AnsiConsole.Write(resultPanel);
                    break;

                // ── Step lifecycle ──
                case StepStarted step:
                    AnsiConsole.MarkupLine($"[grey]Step [bold]{Markup.Escape(step.StepName)}[/] started…[/]");
                    break;

                case StepFinished stepFinished:
                    if (stepFinished.Usage != null)
                        PrintUsage("Step Usage", stepFinished.Usage);
                    break;

                // ── Run lifecycle ──
                case RunFinished<string> finished:
                    if (finished.TotalUsage != null)
                        PrintUsage("Run Total Usage", finished.TotalUsage);
                    // Detect interrupt — return the first pending interrupt for resolution
                    if (finished.Outcome?.Type == "interrupt" &&
                        finished.Outcome.Interrupts is { Count: > 0 })
                    {
                        return finished.Outcome.Interrupts[0];
                    }
                    break;

                case RunError error:
                    var errorPanel = new Panel(
                            new Markup($"[red]{Markup.Escape(error.Message)}[/]"))
                        .Header("[red]❌ Error[/]")
                        .BorderColor(Color.Red)
                        .Border(BoxBorder.Rounded);
                    AnsiConsole.Write(errorPanel);
                    break;
            }
        }

        return null; // No interrupt — run completed normally
    }

    private static bool HandleCommand(string input, ToolCollection toolCollection, ref string threadId, string sessionDir)
    {
        var trimmed = input.Trim();
        var lower = trimmed.ToLowerInvariant();

        switch (lower)
        {
            case "/exit":
            case "/quit":
                AnsiConsole.MarkupLine("[yellow]Goodbye! 👋[/]");
                Environment.Exit(0);
                return true;

            case "/help":
                var helpTable = new Table()
                    .Border(TableBorder.Rounded)
                    .AddColumn(new TableColumn("[yellow]Command[/]"))
                    .AddColumn(new TableColumn("[yellow]Description[/]"))
                    .AddRow("/exit", "Exit the interactive demo")
                    .AddRow("/help", "Show this help message")
                    .AddRow("/tools", "List available tools with descriptions")
                    .AddRow("/sessions", "List saved conversation sessions")
                    .AddRow(Markup.Escape("/new [name]"), "Start a new session (default: today's date)")
                    .AddRow("/clear", "Clear the console screen");
                AnsiConsole.Write(helpTable);
                return true;

            case "/tools":
                ShowToolTable(toolCollection);
                return true;

            case "/sessions":
                ListSessions(sessionDir);
                return true;

            case "/clear":
                AnsiConsole.Clear();
                return true;
        }

        // /new [session-name]
        if (lower == "/new" || trimmed.StartsWith("/new ", StringComparison.OrdinalIgnoreCase))
        {
            var parts = trimmed.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            var newSession = parts.Length > 1
                ? parts[1]
                : $"session-{DateTime.Now:yyyyMMdd-HHmmss}";

            threadId = newSession;
            AnsiConsole.MarkupLine($"[green]Switched to new session:[/] [bold yellow]{Markup.Escape(threadId)}[/]");
            return true;
        }

        return false;
    }

    private static void ShowToolTable(ToolCollection toolCollection)
    {
        var tools = toolCollection.ToToolDefinitions();
        if (tools.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No tools registered.[/]");
            return;
        }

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

    private static void PrintUsage(
        string header,
        LlmUsage usage
        )
    {
        var parts = new List<string>
        {
            $"Requests: {usage.Requests}",
            $"Input: {usage.InputTokens}",
            $"Output: {usage.OutputTokens}"
        };
        if (usage.ReasoningTokens > 0)
            parts.Add($"Reasoning: {usage.ReasoningTokens}");
        if (usage.InputCacheHitTokens > 0)
            parts.Add($"Cache Hit: {usage.InputCacheHitTokens}");
        if (usage.InputCacheMissTokens > 0)
            parts.Add($"Cache Miss: {usage.InputCacheMissTokens}");
        if (usage.InputAudioTokens > 0)
            parts.Add($"Audio In: {usage.InputAudioTokens}");
        if (usage.OutputAudioTokens > 0)
            parts.Add($"Audio Out: {usage.OutputAudioTokens}");
        if (usage.Details is { Count: > 0 })
        {
            foreach (var kvp in usage.Details)
                parts.Add($"{kvp.Key}: {kvp.Value}");
        }

        AnsiConsole.MarkupLine($"[grey]━━ {header}: [bold]{string.Join("[/] · [bold]", parts)}[/][/]");
    }

    private static void ListSessions(string sessionDir)
    {
        if (!Directory.Exists(sessionDir))
        {
            AnsiConsole.MarkupLine("[grey]No saved sessions found.[/]");
            return;
        }

        var files = Directory.GetFiles(sessionDir, "*.json")
            .Select(f => new FileInfo(f))
            .OrderByDescending(f => f.LastWriteTime)
            .ToList();

        if (files.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No saved sessions found.[/]");
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("[cyan]📂 Saved Sessions[/]")
            .AddColumn(new TableColumn("[yellow]Session[/]"))
            .AddColumn(new TableColumn("[yellow]Messages[/]"))
            .AddColumn(new TableColumn("[yellow]Last Updated[/]"))
            .AddColumn(new TableColumn("[yellow]Size[/]"));

        foreach (var file in files)
        {
            var sessionName = Path.GetFileNameWithoutExtension(file.Name);
            var messageCount = EstimateMessageCount(file.FullName);
            var lastWrite = file.LastWriteTime.ToString("yyyy-MM-dd HH:mm");
            var size = file.Length switch
            {
                < 1024 => $"{file.Length} B",
                < 1024 * 1024 => $"{file.Length / 1024} KB",
                _ => $"{file.Length / (1024 * 1024)} MB"
            };

            table.AddRow(
                Markup.Escape(sessionName),
                messageCount.ToString(),
                lastWrite,
                size);
        }

        AnsiConsole.Write(table);
        AnsiConsole.WriteLine();
    }

    private static int EstimateMessageCount(string filePath)
    {
        try
        {
            var json = File.ReadAllText(filePath);
            var count = 0;
            int pos = 0;
            while ((pos = json.IndexOf("\"$type\"", pos, StringComparison.Ordinal)) >= 0)
            {
                count++;
                pos++;
            }
            return count > 0 ? count : 0;
        }
        catch
        {
            return 0;
        }
    }
}

// ════════════════════════════════════════════════════════════════════
// Interrupt-aware tool: requires user confirmation before "sending"
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// Parameter type for <see cref="SendMessageTool"/>.
/// </summary>
internal sealed record class SendMessageParams : IToolParameter
{
    [ToolParameter("The recipient of the message")]
    public string Recipient { get; init; } = string.Empty;

    [ToolParameter("The message content to send")]
    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// A tool that requires user confirmation before proceeding.
/// Returns <see cref="ToolResult.FromInterrupt"/> to pause the agent
/// and ask the human to approve or reject the action.
/// </summary>
internal sealed class SendMessageTool : ToolBase<SendMessageParams>
{
    public override string Name => "send_message";
    public override string Description =>
        "Sends a message to a recipient after getting user confirmation.";

    public override Task<ToolResult> ExecuteAsync(
        SendMessageParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        // Always interrupt for human confirmation
        var interrupt = new Interrupt
        {
            Id = Guid.NewGuid().ToString("N"),
            Reason = InterruptReasons.Confirmation,
            Message =
                $"Send message to '{parameters.Recipient}':\n" +
                $"\"{parameters.Message}\"\n\n" +
                "Do you approve this action?",
            ToolCallId = toolCallId, // Correlate with the originating LLM tool call
        };

        return Task.FromResult(ToolResult.FromInterrupt(
            interrupt,
            $"Awaiting confirmation to send message to '{parameters.Recipient}'."));
    }
}
