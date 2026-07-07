# Nexus Message & Agent Base Interface Plan

## Overview

Define the core abstractions for the Nexus agent framework: the message interface (`IMessage`) and the agent interface (`IAgent`), along with their supporting types. These interfaces are the foundation for all agent implementations in the framework.

## Current State

| File | Current Content | Issue |
|------|----------------|-------|
| [`Nexus.Core/Agent/IAgent.cs`](Nexus.Core/Agent/IAgent.cs) | `public class IAgent { }` | Should be an interface, not a class |
| [`Nexus.Core/Agent/IMessage.cs`](Nexus.Core/Agent/IMessage.cs) | `public class IMessage { }` | Should be an interface, not a class |

Both files exist but contain empty class declarations with incorrect names (they use the `I` prefix suggesting interfaces, but are implemented as classes).

## Proposed Types & Relationships

```
┌─────────────────────────────────────────────────────────────┐
│                    Core Abstractions                         │
│                                                              │
│  ┌──────────────────┐     ┌──────────────────┐              │
│  │    IMessage       │     │      IAgent       │              │
│  │  (interface)      │     │   (interface)     │              │
│  └────────┬─────────┘     └────────┬─────────┘              │
│           │                        │                          │
│           │ implements             │ references               │
│           ▼                        ▼                          │
│  ┌──────────────────┐     ┌──────────────────┐              │
│  │     Message      │     │   AgentConfig    │              │
│  │    (record)      │     │   (record)       │              │
│  └──────────────────┘     └──────────────────┘              │
│                                                              │
│  ┌──────────────────┐     ┌──────────────────┐              │
│  │   MessageRole    │     │   AgentResult    │              │
│  │    (enum)        │     │   (record)       │              │
│  └──────────────────┘     └──────────────────┘              │
│                                                              │
│  ┌──────────────────┐                                        │
│  │   Conversation   │  (holds List<IMessage>)                │
│  │   (class)        │                                        │
│  └──────────────────┘                                        │
└─────────────────────────────────────────────────────────────┘
```

## 1. `MessageRole` Enum

**File:** [`Nexus.Core/Agent/MessageRole.cs`](Nexus.Core/Agent/MessageRole.cs)

```csharp
namespace Nexus.Core.Agent
{
    public enum MessageRole
    {
        System,
        User,
        Assistant,
        Tool
    }
}
```

## 2. `IMessage` Interface (Base)

**File:** [`Nexus.Core/Agent/IMessage.cs`](Nexus.Core/Agent/IMessage.cs)

```csharp
using System;
using System.Collections.Generic;

namespace Nexus.Core.Agent
{
    public interface IMessage
    {
        string Id { get; }
        MessageRole Role { get; }
        DateTime Timestamp { get; }
        IReadOnlyDictionary<string, object>? Metadata { get; }
    }
}
```

**Design Notes:**
- `Id` — unique message identifier (e.g., UUID)
- `Role` — who sent the message (system, user, assistant, tool)
- `Timestamp` — when the message was created (useful for ordering and context management)
- `Metadata` — extensible key-value store for additional data (token counts, modality info, custom flags)
- This is a **base interface** — type-specific properties (Content, ToolCallId, etc.) are defined on concrete subclasses

## 2a. `TextMessage` — Concrete Message Class

**File:** [`Nexus.Core/Agent/TextMessage.cs`](Nexus.Core/Agent/TextMessage.cs)

```csharp
public class TextMessage : IMessage
{
    public string Id { get; init; }
    public MessageRole Role { get; init; }
    public DateTime Timestamp { get; init; }
    public IReadOnlyDictionary<string, object>? Metadata { get; init; }
    public string Content { get; init; }
}
```

Used for: system prompts, user input, plain assistant text responses.

## 2b. `ToolCallMessage` — Concrete Message Class

**File:** [`Nexus.Core/Agent/ToolCallMessage.cs`](Nexus.Core/Agent/ToolCallMessage.cs)

```csharp
public class ToolCallMessage : IMessage
{
    public string Id { get; init; }
    public MessageRole Role { get; init; } = MessageRole.Assistant;
    public DateTime Timestamp { get; init; }
    public IReadOnlyDictionary<string, object>? Metadata { get; init; }
    public string ToolCallId { get; init; }
    public string FunctionName { get; init; }
    public string Arguments { get; init; }
}
```

Used for: assistant-Initiated tool invocation requests in ReAct loops.

## 2c. `ToolResultMessage` — Concrete Message Class

**File:** [`Nexus.Core/Agent/ToolResultMessage.cs`](Nexus.Core/Agent/ToolResultMessage.cs)

```csharp
public class ToolResultMessage : IMessage
{
    public string Id { get; init; }
    public MessageRole Role { get; init; } = MessageRole.Tool;
    public DateTime Timestamp { get; init; }
    public IReadOnlyDictionary<string, object>? Metadata { get; init; }
    public string ToolCallId { get; init; }
    public string Content { get; init; }
    public string? Name { get; init; }
}
```

Used for: tool execution results, linked back to the originating `ToolCallMessage`.

## 3. `AgentConfig` Record

**File:** [`Nexus.Core/Agent/AgentConfig.cs`](Nexus.Core/Agent/AgentConfig.cs)

```csharp
namespace Nexus.Core.Agent
{
    public record AgentConfig
    {
        public string SystemPrompt { get; init; } = string.Empty;
        public int MaxIterations { get; init; } = 10;
        public double Temperature { get; init; } = 0.7;
        // Additional config properties (LLM provider, tools, memory) to be added as needed
    }
}
```

**Design Notes:**
- Uses `record` for immutability and value equality
- `SystemPrompt` — the system-level instructions for the agent
- `MaxIterations` — maximum ReAct loop iterations before forced stop
- `Temperature` — LLM temperature setting
- Will be extended with provider/tool/memory references in later phases

## 4. `AgentResult` Record

**File:** [`Nexus.Core/Agent/AgentResult.cs`](Nexus.Core/Agent/AgentResult.cs)

```csharp
using System.Collections.Generic;

namespace Nexus.Core.Agent
{
    public record AgentResult
    {
        public string FinalResponse { get; init; } = string.Empty;
        public IReadOnlyList<IMessage> Steps { get; init; } = System.Array.Empty<IMessage>();
        public bool Success { get; init; } = true;
        public string? ErrorMessage { get; init; }
    }
}
```

**Design Notes:**
- `FinalResponse` — the agent's final output text
- `Steps` — full history of messages generated during execution (thoughts, actions, observations)
- `Success` — whether execution completed without error
- `ErrorMessage` — details if execution failed

## 5. `IAgent` Interface

**File:** [`Nexus.Core/Agent/IAgent.cs`](Nexus.Core/Agent/IAgent.cs)

```csharp
using System.Threading;
using System.Threading.Tasks;

namespace Nexus.Core.Agent
{
    public interface IAgent
    {
        string Id { get; }
        string Name { get; }
        AgentConfig Config { get; }
        
        Task<AgentResult> ExecuteAsync(
            Conversation conversation,
            CancellationToken cancellationToken = default);
    }
}
```

**Design Notes:**
- `Id` — unique agent identifier
- `Name` — human-readable agent name
- `Config` — agent configuration (system prompt, max iterations, etc.)
- `ExecuteAsync` — the primary entry point: takes a conversation and returns a result
- `CancellationToken` — supports cancellation for long-running operations
- The `Conversation` parameter carries the message history and allows the agent to process context

## 6. `Conversation` Class

**File:** [`Nexus.Core/Agent/Conversation.cs`](Nexus.Core/Agent/Conversation.cs)

```csharp
using System;
using System.Collections.Generic;

namespace Nexus.Core.Agent
{
    public class Conversation
    {
        public string Id { get; init; } = Guid.NewGuid().ToString("N");
        public string? AgentId { get; init; }
        public List<IMessage> Messages { get; init; } = new();
        public Dictionary<string, object>? Metadata { get; init; }
    }
}
```

**Design Notes:**
- `Id` — auto-generated unique conversation identifier
- `AgentId` — optional link to the agent handling this conversation
- `Messages` — ordered list of messages (the conversation history)
- `Metadata` — extensible key-value store for conversation-level metadata
- Will be extended with context management methods (truncation, token counting) in later phases

## File Structure Changes

```
Nexus.Core/Agent/
├── IMessage.cs        ← Replace class with interface
├── MessageRole.cs     ← New enum
├── IAgent.cs          ← Replace class with interface
├── AgentConfig.cs     ← New record
├── AgentResult.cs     ← New record
└── Conversation.cs    ← New class
```

## Implementation Order

| Step | File | Action | Depends On |
|------|------|--------|-----------|
| 1 | `MessageRole.cs` | Create enum | — |
| 2 | `IMessage.cs` | Replace class with interface | Step 1 |
| 3 | `AgentConfig.cs` | Create record | — |
| 4 | `AgentResult.cs` | Create record | Step 2 |
| 5 | `Conversation.cs` | Create class | Step 2 |
| 6 | `IAgent.cs` | Replace class with interface | Steps 3-5 |

## Compatibility Considerations

- **netstandard2.1**: All types use only APIs available in netstandard2.1 (`System`, `System.Threading.Tasks`, `System.Collections.Generic`)
- **Nullable**: Enabled in project; all nullable reference types annotated with `?`
- **No external dependencies**: Pure C# with no NuGet package requirements
- **No MS DI dependency**: Interfaces use manual construction patterns
- **Unity compatible**: No reflection-heavy patterns or platform-specific code
