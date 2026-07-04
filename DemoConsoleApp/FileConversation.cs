using System.Text.Json;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;

namespace DemoConsoleApp;

/// <summary>
/// File-based implementation of <see cref="Nexus.Core.Agent.Context.IConversation"/>.
/// Stores conversation messages per thread as JSON files in a configurable directory.
/// Each thread gets its own file: <c>{dataDir}/{threadId}.json</c>.
/// Messages survive process restarts — useful for continuing conversations across sessions.
///
/// Uses manual <see cref="JsonDocument"/> conversion for polymorphic message types,
/// avoiding any custom <see cref="System.Text.Json.Serialization.JsonConverter"/> to
/// prevent infinite recursion in System.Text.Json.
/// </summary>
public sealed class FileConversation : Nexus.Core.Agent.Context.IConversation
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _dataDir;
    private readonly object _lock = new();

    public FileConversation(string dataDir = "data/conversations")
    {
        _dataDir = dataDir;
        Directory.CreateDirectory(_dataDir);
    }

    private string GetFilePath(string threadId) =>
        Path.Combine(_dataDir, $"{SanitizeThreadId(threadId)}.json");

    private static string SanitizeThreadId(string threadId)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Concat(threadId.Select(ch => invalid.Contains(ch) ? '_' : ch));
    }

    public Task<IEnumerable<IMessage>> GetMessagesAsync(string threadId)
    {
        lock (_lock)
        {
            var path = GetFilePath(threadId);
            if (!File.Exists(path))
                return Task.FromResult(Enumerable.Empty<IMessage>());

            var json = File.ReadAllText(path);
            var doc = JsonDocument.Parse(json);
            var messages = DeserializeMessages(doc.RootElement);
            return Task.FromResult(messages.AsEnumerable());
        }
    }

    public Task AddMessagesAsync(string threadId, IEnumerable<IMessage> messages)
    {
        lock (_lock)
        {
            var path = GetFilePath(threadId);
            var allMessages = new List<IMessage>();

            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var doc = JsonDocument.Parse(json);
                allMessages.AddRange(DeserializeMessages(doc.RootElement));
            }

            allMessages.AddRange(messages);

            var jsonArray = SerializeMessages(allMessages);
            File.WriteAllText(path, jsonArray);

            return Task.CompletedTask;
        }
    }

    // ── Manual serialization (no JsonConverter involved) ──

    private static List<IMessage> DeserializeMessages(JsonElement array)
    {
        var messages = new List<IMessage>();
        foreach (var element in array.EnumerateArray())
        {
            var msg = DeserializeMessage(element);
            if (msg != null)
                messages.Add(msg);
        }
        return messages;
    }

    private static IMessage? DeserializeMessage(JsonElement obj)
    {
        if (!obj.TryGetProperty("$type", out var typeProp))
            return null;

        var typeName = typeProp.GetString();

        return typeName switch
        {
            "UserTextMessage" => DeserializeUserTextMessage(obj),
            "AssistantTextMessage" => DeserializeAssistantTextMessage(obj),
            "AssistantMessage" => DeserializeAssistantMessage(obj),
            "ToolTextMessage" => DeserializeToolTextMessage(obj),
            _ => null
        };
    }

    private static UserTextMessage DeserializeUserTextMessage(JsonElement obj)
    {
        var msg = new UserTextMessage
        {
            Content = GetString(obj, "content") ?? "",
            Id = GetString(obj, "id") ?? Guid.NewGuid().ToString("N"),
            Timestamp = TryGetDateTime(obj, "timestamp") ?? DateTime.UtcNow,
        };
        return msg;
    }

    private static AssistantTextMessage DeserializeAssistantTextMessage(JsonElement obj)
    {
        var msg = new AssistantTextMessage
        {
            Content = GetString(obj, "content") ?? "",
            Id = GetString(obj, "id") ?? Guid.NewGuid().ToString("N"),
            Timestamp = TryGetDateTime(obj, "timestamp") ?? DateTime.UtcNow,
        };
        return msg;
    }

    private static AssistantMessage DeserializeAssistantMessage(JsonElement obj)
    {
        var msg = new AssistantMessage
        {
            Id = GetString(obj, "id") ?? Guid.NewGuid().ToString("N"),
            Timestamp = TryGetDateTime(obj, "timestamp") ?? DateTime.UtcNow,
        };

        if (obj.TryGetProperty("toolCalls", out var tcArray) || obj.TryGetProperty("ToolCalls", out tcArray))
        {
            var calls = new List<LlmToolCall>();
            foreach (var tc in tcArray.EnumerateArray())
            {
                calls.Add(new LlmToolCall
                {
                    Id = GetString(tc, "id") ?? "",
                    FunctionName = GetString(tc, "functionName") ?? GetString(tc, "FunctionName") ?? "",
                    FunctionArguments = GetString(tc, "functionArguments") ?? GetString(tc, "FunctionArguments") ?? "{}",
                });
            }
            if (calls.Count > 0)
                msg = new AssistantMessage
                {
                    Id = msg.Id,
                    Timestamp = msg.Timestamp,
                    ToolCalls = calls.AsReadOnly(),
                };
        }

        return msg;
    }

    private static ToolTextMessage DeserializeToolTextMessage(JsonElement obj)
    {
        var msg = new ToolTextMessage
        {
            ToolCallId = GetString(obj, "toolCallId") ?? GetString(obj, "ToolCallId") ?? "",
            IsSuccess = !(obj.TryGetProperty("isSuccess", out var success) && success.ValueKind == JsonValueKind.False) &&
                        !(obj.TryGetProperty("IsSuccess", out var success2) && success2.ValueKind == JsonValueKind.False),
            Content = GetString(obj, "content") ?? "",
            Error = GetString(obj, "error") ?? GetString(obj, "Error"),
            Id = GetString(obj, "id") ?? Guid.NewGuid().ToString("N"),
            Timestamp = TryGetDateTime(obj, "timestamp") ?? DateTime.UtcNow,
        };
        return msg;
    }

    private static string SerializeMessages(List<IMessage> messages)
    {
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });

        writer.WriteStartArray();
        foreach (var msg in messages)
        {
            WriteMessage(writer, msg);
        }
        writer.WriteEndArray();
        writer.Flush();

        stream.Position = 0;
        return new StreamReader(stream).ReadToEnd();
    }

    private static void WriteMessage(Utf8JsonWriter writer, IMessage message)
    {
        writer.WriteStartObject();

        writer.WriteString("$type", message.GetType().Name);
        writer.WriteString("id", message.Id);
        writer.WriteString("role", message.Role.ToString());
        writer.WriteString("timestamp", message.Timestamp.ToString("O"));

        switch (message)
        {
            case UserTextMessage utm:
                writer.WriteString("content", utm.Content);
                break;

            case AssistantTextMessage atm:
                writer.WriteString("content", atm.Content);
                break;

            case AssistantMessage am when am.ToolCalls is { Count: > 0 }:
                writer.WriteStartArray("toolCalls");
                foreach (var tc in am.ToolCalls)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", tc.Id);
                    writer.WriteString("functionName", tc.FunctionName);
                    writer.WriteString("functionArguments", tc.FunctionArguments);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                break;

            case ToolTextMessage ttm:
                writer.WriteString("toolCallId", ttm.ToolCallId);
                writer.WriteBoolean("isSuccess", ttm.IsSuccess);
                writer.WriteString("content", ttm.Content);
                if (ttm.Error != null)
                    writer.WriteString("error", ttm.Error);
                break;
        }

        writer.WriteEndObject();
    }

    // ── Helpers ──

    private static string? GetString(JsonElement obj, string propertyName)
    {
        if (obj.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
            return prop.GetString();
        // Also try with different casing
        if (obj.TryGetProperty(propertyName, out prop) && prop.ValueKind == JsonValueKind.String)
            return prop.GetString();
        return null;
    }

    private static DateTime? TryGetDateTime(JsonElement obj, string propertyName)
    {
        if (obj.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            if (DateTime.TryParse(prop.GetString(), null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt))
                return dt;
        }
        return null;
    }
}
