using System.Text.Json;
using Nexus.Client.CliComponent.Models;
using Spectre.Console;

namespace Nexus.Client.CliComponent;

/// <summary>
/// CLI session manager for browsing and managing saved conversation sessions.
/// Mirror of <c>Agent.UI.SessionManagerView</c> from the Unity AgentDemo,
/// adapted for Spectre.Console interactive prompts and tables.
///
/// Scans a FileRunStore data directory for thread folders and their latest run files,
/// displaying each as a selectable session entry.
/// </summary>
public class CliSessionManager
{
    // ── Events ──
    public event Action<SessionInfo>? SessionSelected;
    public event Action<SessionInfo>? SessionDeleted;
    public event Action? NewSessionRequested;

    private readonly string _dataDir;
    private List<SessionInfo> _sessions = new();

    /// <summary>
    /// Initializes the session manager.
    /// </summary>
    /// <param name="dataDir">The FileRunStore data directory to scan.</param>
    public CliSessionManager(string dataDir = "data/runs")
    {
        _dataDir = dataDir;
    }

    /// <summary>
    /// Returns the list of currently loaded sessions.
    /// </summary>
    public IReadOnlyList<SessionInfo> Sessions => _sessions.AsReadOnly();

    /// <summary>
    /// Scans the data directory and refreshes the session list.
    /// </summary>
    public void Refresh()
    {
        _sessions = ScanSessions();
    }

    /// <summary>
    /// Shows the session browser as an interactive prompt.
    /// The user can select a session to load, create a new one, or cancel.
    /// </summary>
    public void OpenBrowser()
    {
        Refresh();

        var choices = new List<string>();

        // Build session list with display names
        var sessionMap = new Dictionary<string, SessionInfo>();
        foreach (var session in _sessions)
        {
            var label = FormatSessionLabel(session);
            sessionMap[label] = session;
            choices.Add(label);
        }

        choices.Add("[green]+ New Session[/]");

        if (_sessions.Count > 0)
            choices.Add("[red]Delete a Session[/]");

        choices.Add("[grey]Cancel[/]");

        var choice = AnsiConsole.Prompt(
            new SelectionPrompt<string>()
                .Title("[bold yellow]📂 Session Manager[/]")
                .PageSize(15)
                .MoreChoicesText("[grey](move up and down to see more sessions)[/]")
                .AddChoices(choices));

        // Handle the choice
        if (choice == "[green]+ New Session[/]")
        {
            var name = AnsiConsole.Ask<string>("Enter session name [grey](or leave blank for auto):[/]");
            NewSessionRequested?.Invoke();
            return;
        }

        if (choice == "[red]Delete a Session[/]")
        {
            OpenDeleteBrowser();
            return;
        }

        if (choice == "[grey]Cancel[/]")
            return;

        // Session selected
        if (sessionMap.TryGetValue(choice, out var selected))
        {
            SessionSelected?.Invoke(selected);
        }
    }

    /// <summary>
    /// Opens the session deletion browser.
    /// </summary>
    public void OpenDeleteBrowser()
    {
        Refresh();

        if (_sessions.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No sessions to delete.[/]");
            return;
        }

        var sessionMap = new Dictionary<string, SessionInfo>();
        var choices = new List<string>();

        foreach (var session in _sessions)
        {
            var label = FormatSessionLabel(session);
            sessionMap[label] = session;
            choices.Add(label);
        }

        choices.Add("[grey]Cancel[/]");

        var choice = AnsiConsole.Prompt(
            new SelectionPrompt<string>()
                .Title("[bold red]🗑 Delete Session[/]")
                .PageSize(15)
                .MoreChoicesText("[grey](move up and down)[/]")
                .AddChoices(choices));

        if (choice == "[grey]Cancel[/]" || !sessionMap.TryGetValue(choice, out var selected))
            return;

        if (AnsiConsole.Confirm($"[red]Are you sure you want to delete '{selected.DisplayName}'?[/]", false))
        {
            AnsiConsole.MarkupLine($"[red]Deleting session: {Markup.Escape(selected.ThreadId)}[/]");
            DeleteSessionFromDisk(selected);
            SessionDeleted?.Invoke(selected);
            Refresh();
        }
    }

    /// <summary>
    /// Renders the session list as a Spectre.Console Table.
    /// </summary>
    public void RenderSessionTable()
    {
        Refresh();

        if (_sessions.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No saved sessions found. Start a conversation to create one.[/]");
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title($"[cyan]📂 Saved Sessions ({_sessions.Count})[/]")
            .AddColumn(new TableColumn("[yellow]Name[/]"))
            .AddColumn(new TableColumn("[yellow]Messages[/]"))
            .AddColumn(new TableColumn("[yellow]Last Activity[/]"))
            .AddColumn(new TableColumn("[yellow]Thread ID[/]"));

        foreach (var session in _sessions)
        {
            table.AddRow(
                Markup.Escape(session.DisplayName),
                session.MessageCount.ToString(),
                FormatTimestamp(session.LastActivity),
                Markup.Escape(Truncate(session.ThreadId, 20)));
        }

        AnsiConsole.Write(table);
        AnsiConsole.WriteLine();
    }

    // ── Session Scanning ──

    private List<SessionInfo> ScanSessions()
    {
        var sessions = new List<SessionInfo>();

        if (!Directory.Exists(_dataDir))
            return sessions;

        foreach (var threadDir in Directory.EnumerateDirectories(_dataDir))
        {
            var threadId = Path.GetFileName(threadDir);
            if (string.IsNullOrEmpty(threadId)) continue;

            var runFiles = Directory.EnumerateFiles(threadDir, "*.json")
                .OrderByDescending(f => f)
                .ToList();

            if (runFiles.Count == 0) continue;

            var latestRun = runFiles[0];
            var session = ParseSessionInfo(threadId, latestRun);
            if (session != null)
                sessions.Add(session);
        }

        sessions.Sort((a, b) => b.LastActivity.CompareTo(a.LastActivity));
        return sessions;
    }

    private SessionInfo? ParseSessionInfo(string threadId, string runFilePath)
    {
        try
        {
            var json = File.ReadAllText(runFilePath);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var latestRunId = root.TryGetProperty("runId", out var runIdProp)
                ? runIdProp.GetString() : null;

            int messageCount = 0;
            DateTime lastActivity = DateTime.MinValue;
            string? firstUserContent = null;

            if (root.TryGetProperty("messages", out var messagesArray))
            {
                messageCount = messagesArray.GetArrayLength();

                foreach (var msg in messagesArray.EnumerateArray())
                {
                    if (msg.TryGetProperty("timestamp", out var tsProp) &&
                        tsProp.ValueKind == JsonValueKind.String)
                    {
                        if (DateTime.TryParse(tsProp.GetString(), null,
                            System.Globalization.DateTimeStyles.RoundtripKind, out var ts))
                        {
                            if (ts > lastActivity)
                                lastActivity = ts;
                        }
                    }

                    if (firstUserContent == null &&
                        msg.TryGetProperty("role", out var roleProp) &&
                        roleProp.GetString() == "user" &&
                        msg.TryGetProperty("content", out var contentProp))
                    {
                        firstUserContent = contentProp.GetString();
                    }
                }
            }

            var displayName = DeriveDisplayName(threadId, firstUserContent);

            return new SessionInfo
            {
                ThreadId = threadId,
                DisplayName = displayName,
                LastActivity = lastActivity,
                MessageCount = messageCount,
                LatestRunId = latestRunId
            };
        }
        catch
        {
            return null;
        }
    }

    private static string DeriveDisplayName(string threadId, string? firstUserMessage)
    {
        if (!string.IsNullOrEmpty(firstUserMessage))
        {
            var text = firstUserMessage.Replace("\r", "").Replace("\n", " ").Trim();
            return text.Length > 60 ? text[..60] + "..." : text;
        }

        return threadId.Length > 16 ? threadId[..16] + "..." : threadId;
    }

    // ── Deletion ──

    private void DeleteSessionFromDisk(SessionInfo session)
    {
        try
        {
            var threadDir = Path.Combine(_dataDir, session.ThreadId);
            if (Directory.Exists(threadDir))
                Directory.Delete(threadDir, recursive: true);
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Failed to delete session: {Markup.Escape(ex.Message)}[/]");
        }
    }

    // ── Formatting Helpers ──

    private static string FormatSessionLabel(SessionInfo session)
    {
        var timeStr = FormatTimestamp(session.LastActivity);
        return $"[cyan]{Markup.Escape(session.DisplayName)}[/] [grey]({session.MessageCount} msgs, {timeStr})[/]";
    }

    private static string FormatTimestamp(DateTime dt)
    {
        if (dt == DateTime.MinValue) return "unknown";

        var diff = DateTime.UtcNow - dt.ToUniversalTime();

        if (diff.TotalMinutes < 1) return "just now";
        if (diff.TotalHours < 1) return $"{(int)diff.TotalMinutes}m ago";
        if (diff.TotalDays < 1) return $"{(int)diff.TotalHours}h ago";
        if (diff.TotalDays < 7) return $"{(int)diff.TotalDays}d ago";

        return dt.ToLocalTime().ToString("MMM dd, HH:mm");
    }

    private static string Truncate(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return value;
        return value.Length <= maxLength ? value : value[..maxLength] + "...";
    }
}
