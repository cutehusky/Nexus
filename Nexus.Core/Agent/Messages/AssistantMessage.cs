using System.Collections.Generic;
using Nexus.Core.LLM;

namespace Nexus.Core.Agent.Messages
{
    /// <summary>
    /// A message representing an assistant's response, which can contain text content,
    /// tool call requests, or both. This matches how modern LLM APIs represent assistant
    /// responses — an assistant message can have both text (like "I'll search for that")
    /// and tool calls (like weather() and calendar()).
    /// </summary>
    public class AssistantMessage : MessageBase
    {
        public override MessageRole Role => MessageRole.Assistant;


        /// <summary>
        /// The tool calls requested by the assistant, if any.
        /// An assistant message can contain multiple tool calls (e.g., weather() and calendar()).
        /// When present alongside <see cref="Content"/>, both are part of the same response.
        /// </summary>
        public IReadOnlyList<LlmToolCall>? ToolCalls { get; init; }
    }
}
