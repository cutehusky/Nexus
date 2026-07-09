using Spectre.Console;

namespace Nexus.Client.CliComponent.Messages;

/// <summary>
/// View class for an assistant streaming chat message.
/// Mirror of <c>Agent.UI.Messages.AssistantMessageView</c>.
/// </summary>
public class AssistantMessageView : MessageViewBase, IStreamMessageView
{
    public bool IsStreaming { get; private set; }

    public AssistantMessageView(string id, bool isStreaming = true)
        : base(id)
    {
        Title = "Assistant";
        IsStreaming = isStreaming;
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

    public override string ToMarkup()
    {
        return $"[bold dodgerblue1]┌─ {Title}[/]\n" +
               $"[dodgerblue1]│[/] {Markup.Escape(Content)}\n" +
               $"[bold dodgerblue1]└─[/]";
    }
}
