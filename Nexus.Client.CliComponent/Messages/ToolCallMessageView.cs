using System.Text.Json;
using Spectre.Console;

namespace Nexus.Client.CliComponent.Messages;

/// <summary>
/// View class for a tool call message with args, result display,
/// and optional interactive interrupt controls.
/// Mirror of <c>Agent.UI.Messages.ToolCallMessageView</c> adapted for CLI.
/// </summary>
public class ToolCallMessageView : MessageViewBase, IStreamMessageView
{
    private string _args = string.Empty;
    private string? _result;
    private bool _hasInterrupt;
    private string _interruptReason = string.Empty;
    private string _interruptMessage = string.Empty;
    private string[] _interruptOptions = [];

    public string ToolName { get; }
    public bool IsStreaming { get; private set; }
    public bool HasInterrupt => _hasInterrupt;
    public string Args => _args;
    public string? Result => _result;

    public ToolCallMessageView(string id, string toolName, bool isStreaming = false)
        : base(id)
    {
        ToolName = toolName;
        Title = $"Tool: {toolName}";
        IsStreaming = isStreaming;
    }

    public void AppendArgs(string delta)
    {
        _args += delta;
        Content = _args;
    }

    public void SetArgs(string text)
    {
        _args = text;
        Content = _args;
    }

    public void SetResult(string result)
    {
        _result = result;
    }

    public void FinishStreaming()
    {
        IsStreaming = false;
    }

    /// <summary>
    /// Attaches interrupt metadata to this tool call view.
    /// The CLI presenter uses this to know what kind of prompt to show.
    /// </summary>
    public void SetInterrupt(string reason, string message, string[] options)
    {
        _hasInterrupt = true;
        _interruptReason = reason;
        _interruptMessage = message;
        _interruptOptions = options ?? [];
    }

    public string InterruptReason => _interruptReason;
    public string InterruptMessage => _interruptMessage;
    public string[] InterruptOptions => _interruptOptions;

    public override string ToMarkup()
    {
        var markup = $"[mediumpurple4]┌─ {Markup.Escape(Title)}[/]\n";

        if (!string.IsNullOrEmpty(_args))
        {
            try
            {
                var parsed = JsonDocument.Parse(_args);
                var formatted = JsonSerializer.Serialize(parsed.RootElement, new JsonSerializerOptions { WriteIndented = true });
                markup += $"[mediumpurple4]│[/] [grey62]Args:[/]\n";
                foreach (var line in formatted.Split('\n'))
                {
                    markup += $"[mediumpurple4]│[/] {Markup.Escape(line)}\n";
                }
            }
            catch
            {
                markup += $"[mediumpurple4]│[/] [grey62]Args:[/] {Markup.Escape(_args)}\n";
            }
        }

        if (_result != null)
        {
            var truncated = _result.Length > 500 ? _result[..500] + "..." : _result;
            markup += $"[mediumpurple4]│[/]\n";
            markup += $"[mediumpurple4]│[/] [green]→ Result:[/] {Markup.Escape(truncated)}\n";
        }

        if (_hasInterrupt)
        {
            markup += $"[mediumpurple4]│[/]\n";
            markup += $"[mediumpurple4]│[/] [yellow]⚠ Interrupt:[/] [italic]{Markup.Escape(_interruptReason)}[/]\n";
            if (!string.IsNullOrEmpty(_interruptMessage))
            {
                markup += $"[mediumpurple4]│[/] [yellow]{Markup.Escape(_interruptMessage)}[/]\n";
            }
        }

        markup += $"[mediumpurple4]└─[/]";
        return markup;
    }
}
