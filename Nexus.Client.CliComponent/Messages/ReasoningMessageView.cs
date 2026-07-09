using Spectre.Console;

namespace Nexus.Client.CliComponent.Messages;

/// <summary>
/// View class for a reasoning streaming message with show/hide capability.
/// Mirror of <c>Agent.UI.Messages.ReasoningMessageView</c>.
/// In the CLI, reasoning is collapsed by default and shown only on demand.
/// </summary>
public class ReasoningMessageView : MessageViewBase, IStreamMessageView
{
    private bool _isVisible;

    public bool IsStreaming { get; private set; }

    /// <summary>Whether the reasoning content is currently expanded.</summary>
    public bool IsVisible => _isVisible;

    public ReasoningMessageView(string id, bool isStreaming = true)
        : base(id)
    {
        Title = "Reasoning";
        IsStreaming = isStreaming;
        _isVisible = false;
    }

    public void AppendContent(string delta)
    {
        Content += delta;
    }

    public void SetContent(string text)
    {
        Content = text;
    }

    public void FinishStreaming()
    {
        IsStreaming = false;
    }

    public void ToggleVisibility()
    {
        _isVisible = !_isVisible;
    }

    /// <summary>Shows the reasoning content (expands it).</summary>
    public void Show() => _isVisible = true;

    /// <summary>Hides the reasoning content (collapses it).</summary>
    public void Hide() => _isVisible = false;

    public override string ToMarkup()
    {
        if (!_isVisible || string.IsNullOrEmpty(Content))
        {
            return $"[grey46]┌─ {Title}[/]\n" +
                   $"[grey46]│[/] [italic grey46](reasoning hidden — use toggle_reasoning to show)[/]\n" +
                   $"[grey46]└─[/]";
        }

        return $"[grey46]┌─ {Title}[/]\n" +
               $"[grey46]│[/] {Markup.Escape(Content)}\n" +
               $"[grey46]└─[/]";
    }
}
