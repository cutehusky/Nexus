using Spectre.Console;

namespace Nexus.Client.CliComponent.Messages;

/// <summary>
/// View class for a system notification message (info, errors, status).
/// Mirror of <c>Agent.UI.Messages.SystemMessageView</c>.
/// </summary>
public class SystemMessageView : MessageViewBase
{
    public SystemMessageView(string id, string text)
        : base(id)
    {
        Title = "System";
        Content = text;
    }

    public override string ToMarkup()
    {
        return $"[bold grey58]┌─ {Title}[/]\n" +
               $"[grey58]│[/] {Markup.Escape(Content)}\n" +
               $"[bold grey58]└─[/]";
    }
}
