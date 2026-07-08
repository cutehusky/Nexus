using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.Core.Agent.Context;

/// <summary>
/// Represents a pending tool call that was registered but not yet executed.
/// Replaces the previous value-tuple pattern to ensure proper JSON serialization
/// by <see cref="System.Text.Json"/> (which does not natively support value tuples).
///
/// <para><see cref="MessageId"/> is empty (<c>null</c> or <c>string.Empty</c>) when
/// the tool call was registered from an interrupt resolution (no new <c>AssistantMessage</c>
/// was created). Non-empty when registered from the LLM stream.</para>
/// </summary>
[JsonConverter(typeof(PendingToolCallConverter))]
public sealed record PendingToolCall
{
    /// <summary>The unique identifier for this tool call.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>The name of the tool function to invoke.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>JSON-encoded arguments for the tool call.</summary>
    public string Arguments { get; init; } = string.Empty;

    /// <summary>
    /// The ID of the <see cref="Messages.AssistantMessage"/> that contained this tool call.
    /// Empty when registered from an interrupt resolution.
    /// </summary>
    public string MessageId { get; init; } = string.Empty;

    /// <summary>
    /// Whether this tool call was registered from an interrupt resolution.
    /// Inferred from <see cref="MessageId"/> being empty.
    /// </summary>
    [JsonIgnore]
    public bool IsInterruptResolved => string.IsNullOrEmpty(MessageId);
}

/// <summary>
/// Custom JSON converter for <see cref="PendingToolCall"/> that serializes it compactly
/// as an array [id, name, arguments, messageId] for backward compatibility and brevity.
/// </summary>
public sealed class PendingToolCallConverter : JsonConverter<PendingToolCall>
{
    public override PendingToolCall Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.StartArray)
        {
            // Deserialize from compact array format: [id, name, arguments, messageId]
            var items = new List<string>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                items.Add(reader.TokenType == JsonTokenType.String ? reader.GetString() ?? "" : "");
            }

            return new PendingToolCall
            {
                Id = items.Count > 0 ? items[0] : "",
                Name = items.Count > 1 ? items[1] : "",
                Arguments = items.Count > 2 ? items[2] : "",
                MessageId = items.Count > 3 ? items[3] : "",
            };
        }

        // Fall back to object deserialization
        var obj = JsonSerializer.Deserialize<Dictionary<string, string>>(ref reader, options);
        return new PendingToolCall
        {
            Id = obj?.TryGetValue("id", out var id) == true ? id : "",
            Name = obj?.TryGetValue("name", out var name) == true ? name : "",
            Arguments = obj?.TryGetValue("arguments", out var args) == true ? args : "",
            MessageId = obj?.TryGetValue("messageId", out var msgId) == true ? msgId : "",
        };
    }

    public override void Write(Utf8JsonWriter writer, PendingToolCall value, JsonSerializerOptions options)
    {
        // Write as JSON object for clarity and compatibility
        writer.WriteStartObject();
        writer.WriteString("id", value.Id);
        writer.WriteString("name", value.Name);
        writer.WriteString("arguments", value.Arguments);
        writer.WriteString("messageId", value.MessageId);
        writer.WriteEndObject();
    }
}
