using Spectre.Console;

namespace Nexus.Client.CliComponent.Messages;

/// <summary>
/// View class for a user message.
/// Mirror of <c>Agent.UI.Messages.UserMessageView</c>.
/// </summary>
public class UserMessageView : MessageViewBase
{
    public UserMessageView(string id, string content)
        : base(id)
    {
        Title = "You";
        Content = content;
    }

    public override string ToMarkup()
    {
        return $"[bold springgreen3]┌─ {Title}[/]\n" +
               $"[springgreen3]│[/] {Markup.Escape(Content)}\n" +
               $"[bold springgreen3]└─[/]";
    }
}
