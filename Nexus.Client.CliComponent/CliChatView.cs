using System.Text.Json;
using Nexus.Client.CliComponent.Messages;
using Spectre.Console;

namespace Nexus.Client.CliComponent;

/// <summary>
/// View component in the MVP architecture for CLI-based agent chat.
/// Renders messages to the console using Spectre.Console markup.
/// Has no knowledge of Agent or business logic — only display and input.
/// Mirror of <c>Agent.UI.AgentChatView</c> from the Unity AgentDemo,
/// adapted for terminal I/O with Spectre.Console.
/// </summary>
public class CliChatView
{
    // ── Events raised for the Presenter ──
    public event Action<string>? SendRequested;
#pragma warning disable CS0067 // Used by presenter for future regeneration support
    public event Action<string, string>? RegenerateRequested;
#pragma warning restore CS0067
    public event Action? CancelRequested;

    /// <summary>All message views tracked by ID for streaming updates.</summary>
    private readonly Dictionary<string, MessageViewBase> _messageViews = new();

    /// <summary>Tracks the most recent assistant/reasoning message ID for streaming.</summary>
    private string? _streamingMessageId;

    /// <summary>
    /// Starts the interactive input loop. Displays a prompt and fires
    /// <see cref="SendRequested"/> when the user submits a message.
    /// This is a blocking call — it runs until cancellation.
    /// </summary>
    public void StartInputLoop(CancellationToken cancellationToken = default)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var input = AnsiConsole.Prompt(
                new TextPrompt<string>($"[bold springgreen3]You >[/]")
                    .PromptStyle("springgreen3")
                    .AllowEmpty());

            if (cancellationToken.IsCancellationRequested)
                break;

            if (string.IsNullOrWhiteSpace(input))
                continue;

            // Special commands
            if (input.Trim().Equals("/exit", StringComparison.OrdinalIgnoreCase) ||
                input.Trim().Equals("/quit", StringComparison.OrdinalIgnoreCase))
                break;

            if (input.Trim().Equals("/cancel", StringComparison.OrdinalIgnoreCase))
            {
                CancelRequested?.Invoke();
                continue;
            }

            SendRequested?.Invoke(input.Trim());
        }
    }

    // ── Message Rendering ──

    /// <summary>
    /// Renders a single message by writing its markup to the console.
    /// </summary>
    public void RenderMessage(MessageViewBase message)
    {
        _messageViews[message.Id] = message;
        AnsiConsole.MarkupLine(message.ToMarkup());
        AnsiConsole.WriteLine();
    }

    /// <summary>
    /// Renders a user message and adds it to tracking.
    /// </summary>
    public void AddUserMessage(string id, string content)
    {
        var msg = new UserMessageView(id, content);
        _messageViews[id] = msg;
        RenderMessage(msg);
    }

    /// <summary>
    /// Renders a system notification message.
    /// </summary>
    public void AddSystemNotification(string text)
    {
        var msg = new SystemMessageView(Guid.NewGuid().ToString("N"), text);
        RenderMessage(msg);
    }

    /// <summary>
    /// Renders an error message.
    /// </summary>
    public void AddErrorMessage(string text)
    {
        var msg = new ErrorMessageView(Guid.NewGuid().ToString("N"), text);
        RenderMessage(msg);
    }

    /// <summary>
    /// Begins an assistant streaming entry. Creates a view and writes the opening markup.
    /// </summary>
    public void StartAssistantEntry(string msgId)
    {
        var msg = new AssistantMessageView(msgId, isStreaming: true);
        _messageViews[msgId] = msg;
        _streamingMessageId = msgId;

        // Write the header line, content will follow as deltas arrive
        AnsiConsole.Markup($"[bold dodgerblue1]┌─ Assistant[/]\n");
        AnsiConsole.Markup($"[dodgerblue1]│[/] ");
    }

    /// <summary>
    /// Appends content delta to the currently streaming assistant entry.
    /// </summary>
    public void AppendToAssistantEntry(string msgId, string delta)
    {
        if (_messageViews.TryGetValue(msgId, out var view) && view is AssistantMessageView assistant)
        {
            assistant.AppendContent(delta);
            AnsiConsole.Markup($"{Markup.Escape(delta)}");
        }
    }

    /// <summary>
    /// Finalizes the assistant streaming entry by writing the closing markup.
    /// </summary>
    public void EndAssistantEntry(string msgId)
    {
        if (_messageViews.TryGetValue(msgId, out var view) && view is AssistantMessageView assistant)
        {
            assistant.FinishStreaming();
            if (_streamingMessageId == msgId)
                _streamingMessageId = null;
        }

        AnsiConsole.MarkupLine($"\n[bold dodgerblue1]└─[/]");
        AnsiConsole.WriteLine();
    }

    /// <summary>
    /// Begins a reasoning streaming entry (collapsed by default).
    /// </summary>
    public void StartReasoningEntry(string msgId)
    {
        var msg = new ReasoningMessageView(msgId, isStreaming: true);
        _messageViews[msgId] = msg;
        _streamingMessageId = msgId;

        AnsiConsole.Markup($"[grey46]┌─ Reasoning[/]\n");
        AnsiConsole.Markup($"[grey46]│[/] [italic grey46]");
    }

    /// <summary>
    /// Appends content delta to the currently streaming reasoning entry.
    /// </summary>
    public void AppendToReasoningEntry(string msgId, string delta)
    {
        if (_messageViews.TryGetValue(msgId, out var view) && view is ReasoningMessageView reasoning)
        {
            reasoning.AppendContent(delta);
            AnsiConsole.Markup($"{Markup.Escape(delta)}");
        }
    }

    /// <summary>
    /// Finalizes the reasoning streaming entry.
    /// </summary>
    public void EndReasoningEntry(string msgId)
    {
        if (_messageViews.TryGetValue(msgId, out var view) && view is ReasoningMessageView reasoning)
        {
            reasoning.FinishStreaming();
            if (_streamingMessageId == msgId)
                _streamingMessageId = null;
        }

        AnsiConsole.MarkupLine($"[/]\n[grey46]└─[/]");
        AnsiConsole.WriteLine();
    }

    /// <summary>
    /// Adds a tool call entry with the tool name.
    /// </summary>
    public void AddToolCallEntry(string toolCallId, string toolName)
    {
        if (_messageViews.ContainsKey(toolCallId)) return;
        var msg = new ToolCallMessageView(toolCallId, toolName, isStreaming: true);
        _messageViews[toolCallId] = msg;

        AnsiConsole.MarkupLine($"[mediumpurple4]┌─ Tool: {Markup.Escape(toolName)}[/]");
        AnsiConsole.Markup($"[mediumpurple4]│[/] [grey62]Args:[/] ");
    }

    /// <summary>
    /// Appends argument delta to the tool call entry.
    /// </summary>
    public void AppendToToolCallArgs(string toolCallId, string delta)
    {
        if (_messageViews.TryGetValue(toolCallId, out var view) && view is ToolCallMessageView tool)
        {
            tool.AppendArgs(delta);
            AnsiConsole.Markup($"{Markup.Escape(delta)}");
        }
    }

    /// <summary>
    /// Finalizes a tool call entry by showing the complete args and closing the markup.
    /// </summary>
    public void EndToolCallEntry(string toolCallId)
    {
        if (_messageViews.TryGetValue(toolCallId, out var view) && view is ToolCallMessageView tool)
        {
            tool.FinishStreaming();
        }

        AnsiConsole.MarkupLine($"[/]");
        AnsiConsole.MarkupLine($"[mediumpurple4]└─[/]");
        AnsiConsole.WriteLine();
    }

    /// <summary>
    /// Sets the tool call result on an existing entry and re-renders it.
    /// </summary>
    public void SetToolCallResult(string toolCallId, string result)
    {
        if (_messageViews.TryGetValue(toolCallId, out var view) && view is ToolCallMessageView tool)
        {
            tool.SetResult(result);
            var truncated = result.Length > 500 ? result[..500] + "..." : result;
            AnsiConsole.MarkupLine($"[mediumpurple4]│[/] [green]→ Result:[/] {Markup.Escape(truncated)}");
        }
    }

    /// <summary>
    /// Shows interrupt controls via Spectre.Console prompts.
    /// Returns true if controls were shown.
    /// </summary>
    public bool ShowInterrupt(
        string toolCallId,
        string reason,
        string message,
        string[] options,
        Action<bool, string> onResolved,
        bool allowOther = false,
        bool multiSelect = false)
    {
        if (!_messageViews.TryGetValue(toolCallId, out var view) || view is not ToolCallMessageView tool)
            return false;

        tool.SetInterrupt(reason, message, options);
        RenderMessage(tool);

        // Handle based on reason type
        switch (reason)
        {
            case "confirmation":
            {
                var approved = AnsiConsole.Confirm(
                    string.IsNullOrEmpty(message) ? "Approve this action?" : message);
                onResolved?.Invoke(approved, approved ? "approved" : "denied");
                return true;
            }

            case "selection" when options is { Length: > 0 }:
                HandleSelectionInterrupt(message, options, allowOther, multiSelect, onResolved);
                return true;

            case "input_required":
            case "local_tool_call":
            {
                var input = AnsiConsole.Ask<string>(
                    string.IsNullOrEmpty(message) ? "Input required:" : $"{message} (or leave empty to deny)");
                var approved = !string.IsNullOrEmpty(input);
                onResolved?.Invoke(approved, approved ? input : "denied");
                return true;
            }

            default:
            {
                var approved = AnsiConsole.Confirm(
                    string.IsNullOrEmpty(message) ? $"Proceed with {reason}?" : message);
                onResolved?.Invoke(approved, approved ? "approved" : "denied");
                return true;
            }
        }
    }

    private static void HandleSelectionInterrupt(
        string message,
        string[] options,
        bool allowOther,
        bool multiSelect,
        Action<bool, string> onResolved)
    {
        if (multiSelect)
        {
            // Multi-select: user picks multiple via toggle prompts
            var selected = new List<string>();
            foreach (var opt in options)
            {
                if (AnsiConsole.Confirm($"Select '{opt}'?"))
                    selected.Add(opt);
            }

            if (allowOther)
            {
                var other = AnsiConsole.Ask<string>("Enter custom value (or leave empty):");
                if (!string.IsNullOrWhiteSpace(other))
                    selected.Add(other.Trim());
            }

            if (selected.Count > 0)
            {
                var result = JsonSerializer.Serialize(selected);
                onResolved?.Invoke(true, result);
            }
            else
            {
                onResolved?.Invoke(false, "denied");
            }
        }
        else
        {
            // Single-select
            var prompt = new SelectionPrompt<string>()
                .Title(message ?? "Select an option:")
                .PageSize(10)
                .MoreChoicesText("[grey](move up and down to reveal more options)[/]")
                .AddChoices(options);

            if (allowOther)
            {
                prompt.AddChoices("[Other...]");
            }

            var choice = AnsiConsole.Prompt(prompt);

            if (choice == "[Other...]")
            {
                var custom = AnsiConsole.Ask<string>("Enter custom value:");
                if (!string.IsNullOrWhiteSpace(custom))
                {
                    onResolved?.Invoke(true, custom.Trim());
                    return;
                }
                onResolved?.Invoke(false, "denied");
            }
            else
            {
                onResolved?.Invoke(true, choice);
            }
        }
    }

    /// <summary>
    /// Clears all tracked messages (for session reset).
    /// </summary>
    public void ClearMessages()
    {
        _messageViews.Clear();
        _streamingMessageId = null;
    }

    /// <summary>
    /// Sets the reasoning visibility for all tracked reasoning views.
    /// </summary>
    public void SetReasoningVisibility(bool visible)
    {
        foreach (var view in _messageViews.Values)
        {
            if (view is ReasoningMessageView reasoning)
            {
                if (visible) reasoning.Show();
                else reasoning.Hide();
            }
        }
    }

    /// <summary>
    /// Writes a status message to the console without tracking.
    /// </summary>
    public void WriteStatus(string text, string color = "grey58")
    {
        AnsiConsole.MarkupLine($"[{color}]{Markup.Escape(text)}[/]");
    }
}
