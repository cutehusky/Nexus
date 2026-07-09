using System.Text.Json;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Event;
using Nexus.Core.Agent.Messages;

namespace Nexus.Client.CliComponent;

/// <summary>
/// Presenter component in the MVP architecture for CLI agent chat.
/// Orchestrates communication between the Model (IAgent) and the View (CliChatView).
/// Handles all business logic: sending messages, processing stream events, cancellation,
/// and interrupt resolution (approve/deny/input for tool calls).
/// This is a plain C# class with no console output dependencies.
/// Mirror of <c>Agent.UI.AgentChatPresenter</c> from the Unity AgentDemo.
/// </summary>
public class CliChatPresenter : IDisposable
{
    private readonly IAgent<string> _agent;
    private readonly CliChatView _view;
    private CancellationTokenSource? _cts;
    private bool _isProcessing;

    // Interrupt tracking
    private IReadOnlyList<Interrupt>? _pendingInterrupts;
    private readonly List<ResolvedInterrupt> _resolvedInterrupts = new();

    /// <summary>
    /// Current thread ID for the active conversation.
    /// </summary>
    public string CurrentThreadId { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// Fired when the presenter encounters a fatal error.
    /// </summary>
    public event Action<string>? ErrorOccurred;

    public CliChatPresenter(IAgent<string> agent, CliChatView view)
    {
        _agent = agent ?? throw new ArgumentNullException(nameof(agent));
        _view = view ?? throw new ArgumentNullException(nameof(view));

        // Subscribe to view events
        _view.SendRequested += OnSendRequested;
        _view.CancelRequested += OnCancelRequested;
    }

    /// <summary>
    /// Shows the welcome message with agent info.
    /// </summary>
    public void ShowWelcome()
    {
        var msg = $"Welcome! Agent: {_agent.Name} ({_agent.Id})";
        _view.AddSystemNotification(msg);
    }

    // ── Event Handlers ──

    private void OnSendRequested(string message)
    {
        if (_isProcessing) return;
        _ = SendMessageToAgentAsync(message);
    }

    private void OnCancelRequested()
    {
        _cts?.Cancel();
    }

    // ── Core Business Logic ──

    private async Task SendMessageToAgentAsync(string message, bool isRegeneration = false)
    {
        if (_isProcessing)
            return;

        if (_agent == null)
        {
            _view.AddErrorMessage("Agent is not initialized.");
            return;
        }

        _isProcessing = true;

        CancelStreaming();
        _cts = new CancellationTokenSource();

        try
        {
            var userMessage = new UserTextMessage
            {
                Content = message
            };
            var runInput = new AgentRunInput
            {
                RunId = Guid.NewGuid().ToString("N"),
                InputMessages = new[] { userMessage }
            };

            if (!isRegeneration)
            {
                _view.AddUserMessage(userMessage.Id, userMessage.Content);
            }

            await StreamAgentRunAsync(CurrentThreadId, runInput);
        }
        catch (OperationCanceledException)
        {
            _view.AddSystemNotification("(Cancelled)");
        }
        catch (Exception ex)
        {
            _view.AddErrorMessage($"Error: {ex.Message}");
            ErrorOccurred?.Invoke(ex.Message);
        }
        finally
        {
            _isProcessing = false;
        }
    }

    /// <summary>
    /// Resumes an interrupted agent run with the user's responses to pending interrupts.
    /// </summary>
    private async Task TryResumeWithInterruptResolutionAsync()
    {
        if (_isProcessing || _pendingInterrupts == null || _resolvedInterrupts.Count == 0)
            return;

        if (_resolvedInterrupts.Count != _pendingInterrupts.Count)
        {
            _view.AddSystemNotification("Cannot resume: not all pending interrupts have been resolved.");
            return;
        }

        // Verify all resolved interrupts correspond to pending interrupts
        var pendingIds = new HashSet<string>(_pendingInterrupts.Select(i => i.Id));
        var notFound = _resolvedInterrupts.Where(r => !pendingIds.Contains(r.InterruptId)).ToList();
        if (notFound.Count > 0)
        {
            _view.AddSystemNotification($"Cannot resume: resolved interrupts not found: {string.Join(", ", notFound.Select(r => r.InterruptId))}");
            return;
        }

        _isProcessing = true;

        CancelStreaming();
        _cts = new CancellationTokenSource();

        try
        {
            var runInput = new AgentRunInput
            {
                RunId = Guid.NewGuid().ToString("N"),
                InputMessages = Array.Empty<UserMessage>(),
                ResolvedInterrupts = _resolvedInterrupts.ToArray()
            };

            await StreamAgentRunAsync(CurrentThreadId, runInput);
        }
        catch (OperationCanceledException)
        {
            _view.AddSystemNotification("(Cancelled)");
        }
        catch (Exception ex)
        {
            _view.AddErrorMessage($"Error: {ex.Message}");
            ErrorOccurred?.Invoke(ex.Message);
        }
        finally
        {
            _isProcessing = false;
        }
    }

    /// <summary>
    /// Shared streaming loop for both initial messages and interrupt resumes.
    /// </summary>
    private async Task StreamAgentRunAsync(string threadId, AgentRunInput runInput)
    {
        var eventStream = _agent.StreamAsync(threadId, runInput, out _, _cts?.Token ?? default);
        if (eventStream == null)
        {
            _view.AddSystemNotification("Agent not initialized.");
            return;
        }

        await foreach (var evt in eventStream)
        {
            HandleStreamEvent(evt);
        }
    }

    // ── Stream Event Processing ──

    private void HandleStreamEvent(IEvent evt)
    {
        switch (evt)
        {
            case TextMessageStart start:
                _view.StartAssistantEntry(start.MessageId);
                break;

            case TextMessageContent { Delta: { Length: > 0 } } content:
                _view.AppendToAssistantEntry(content.MessageId, content.Delta);
                break;

            case TextMessageEnd end:
                _view.EndAssistantEntry(end.MessageId);
                break;

            case ReasoningMessageStart rStart:
                _view.StartReasoningEntry(rStart.MessageId);
                break;

            case ReasoningMessageContent { Delta: { Length: > 0 }, MessageId: { } } rChunk:
                _view.AppendToReasoningEntry(rChunk.MessageId, rChunk.Delta);
                break;

            case ReasoningMessageEnd rEnd:
                _view.EndReasoningEntry(rEnd.MessageId);
                break;

            case ToolCallStart toolStart:
                _view.AddToolCallEntry(toolStart.ToolCallId, toolStart.ToolCallName);
                break;

            case ToolCallArgs { Delta: { Length: > 0 } } toolArgs:
                _view.AppendToToolCallArgs(toolArgs.ToolCallId, toolArgs.Delta);
                break;

            case ToolCallEnd toolEnd:
                _view.EndToolCallEntry(toolEnd.ToolCallId);
                break;

            case ToolCallResult toolResult:
                _view.SetToolCallResult(toolResult.ToolCallId, toolResult.Content);
                break;

            case RunError error:
                _view.AddErrorMessage($"Run Error: {error.Message}");
                break;

            case StepStarted step:
                // Optionally log step info in status
                _view.WriteStatus($"  Step: {step.StepName}", "grey46");
                break;

            // ── Interrupt Handling ──
            case RunFinished<string>
            {
                Outcome:
                {
                    Type: "interrupt",
                    Interrupts: { Count: > 0 }
                }
            } runFinished:
                HandleInterrupt(runFinished.Outcome!.Interrupts!);
                break;
        }
    }

    /// <summary>
    /// Handles agent interrupts by showing interactive prompts via Spectre.Console.
    /// </summary>
    private void HandleInterrupt(IReadOnlyList<Interrupt> interrupts)
    {
        _pendingInterrupts = interrupts;
        _resolvedInterrupts.Clear();

        foreach (var interrupt in interrupts)
        {
            if (!string.IsNullOrEmpty(interrupt.ToolCallId))
            {
                var options = ExtractOptionsFromMetadata(interrupt.Metadata);
                var allowOther = ExtractAllowOtherFromMetadata(interrupt.Metadata);
                var multiSelect = ExtractMultiSelectFromMetadata(interrupt.Metadata);

                var shown = _view.ShowInterrupt(
                    interrupt.ToolCallId,
                    interrupt.Reason,
                    interrupt.Message ?? string.Empty,
                    options,
                    (approved, input) => OnInterruptResolved(interrupt.Id, approved, input),
                    allowOther,
                    multiSelect);

                if (shown)
                    continue;
            }

            // Fallback: show a generic notification for interrupts not tied to a tool call
            var msg = $"[yellow]• [{interrupt.Reason}][/]";
            if (!string.IsNullOrEmpty(interrupt.Message))
                msg += $" {interrupt.Message}";
            _view.AddSystemNotification(msg);
        }
    }

    /// <summary>
    /// Called when the user responds to a single interrupt.
    /// Only resumes the agent when ALL pending interrupts have been resolved.
    /// </summary>
    private void OnInterruptResolved(string interruptId, bool approved, string input)
    {
        if (_pendingInterrupts == null) return;

        if (_pendingInterrupts.All(p => p.Id != interruptId))
        {
            _view.AddSystemNotification($"Interrupt {interruptId} not found in pending interrupts.");
            return;
        }

        if (_resolvedInterrupts.Any(r => r.InterruptId == interruptId))
        {
            _view.AddSystemNotification($"Interrupt {interruptId} already resolved.");
            return;
        }

        object? payload = null;
        if (approved && !string.IsNullOrEmpty(input))
        {
            var pending = _pendingInterrupts.FirstOrDefault(p => p.Id == interruptId);
            if (pending?.Reason == InterruptReasons.ToolCall)
            {
                payload = TryParseJsonPayload(input) ?? input;
            }
            else
            {
                payload = input;
            }
        }

        var resolvedInterrupt = new ResolvedInterrupt
        {
            InterruptId = interruptId,
            Status = approved ? InterruptResolutionStatus.Resolved : InterruptResolutionStatus.Cancelled,
            Payload = payload
        };
        _resolvedInterrupts.Add(resolvedInterrupt);

        if (_resolvedInterrupts.Count < _pendingInterrupts.Count)
            return;

        _ = TryResumeWithInterruptResolutionAsync();
    }

    // ── Metadata Extraction Helpers ──

    private static string[] ExtractOptionsFromMetadata(IReadOnlyDictionary<string, object>? metadata)
    {
        if (metadata == null) return Array.Empty<string>();

        if (metadata.TryGetValue("options", out var optionsObj) && optionsObj is IEnumerable<object> optionsList)
        {
            return optionsList.Select(o => o?.ToString() ?? string.Empty)
                              .Where(s => !string.IsNullOrEmpty(s))
                              .ToArray();
        }

        return Array.Empty<string>();
    }

    private static bool ExtractAllowOtherFromMetadata(IReadOnlyDictionary<string, object>? metadata)
    {
        if (metadata == null) return false;

        if (metadata.TryGetValue("allowOther", out var allowOtherObj))
        {
            if (allowOtherObj is bool b) return b;
            if (allowOtherObj is string s && bool.TryParse(s, out var r)) return r;
        }

        return false;
    }

    private static bool ExtractMultiSelectFromMetadata(IReadOnlyDictionary<string, object>? metadata)
    {
        if (metadata == null) return false;

        if (metadata.TryGetValue("multiSelect", out var multiSelectObj))
        {
            if (multiSelectObj is bool b) return b;
            if (multiSelectObj is string s && bool.TryParse(s, out var r)) return r;
        }

        return false;
    }

    private static object? TryParseJsonPayload(string input)
    {
        if (string.IsNullOrEmpty(input)) return null;

        try
        {
            using var doc = JsonDocument.Parse(input);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                var dict = new Dictionary<string, object?>();
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    dict[prop.Name] = prop.Value.ValueKind switch
                    {
                        JsonValueKind.String => prop.Value.GetString(),
                        JsonValueKind.Number => prop.Value.GetRawText(),
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        _ => prop.Value.GetRawText()
                    };
                }
                return dict;
            }
        }
        catch { }

        return null;
    }

    /// <summary>
    /// Cancels the current streaming operation.
    /// </summary>
    public void CancelStreaming()
    {
        try { _cts?.Cancel(); } catch { }
    }

    /// <summary>
    /// Disposes the presenter and unsubscribes from view events.
    /// </summary>
    public void Dispose()
    {
        _view.SendRequested -= OnSendRequested;
        _view.CancelRequested -= OnCancelRequested;
        _cts?.Dispose();
    }
}
