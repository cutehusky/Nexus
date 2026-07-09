using Spectre.Console;

namespace Nexus.Client.CliComponent.Messages;

/// <summary>
/// View class for an error message with red styling.
/// Mirror of <c>Agent.UI.Messages.ErrorMessageView</c>.
/// </summary>
public class ErrorMessageView : MessageViewBase
{
    public ErrorMessageView(string id, string text)
        : base(id)
    {
        Title = "Error";
        Content = text;
    }

    public override string ToMarkup()
    {
        return $"[bold red]┌─ {Title}[/]\n" +
               $"[red]│[/] [red]{Markup.Escape(Content)}[/]\n" +
               $"[bold red]└─[/]";
    }
}
