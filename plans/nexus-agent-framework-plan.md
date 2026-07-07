# Nexus Agent Framework - Architectural Plan

## Overview

**Nexus** is a lightweight, pure C# agent framework designed for flexibility, minimal dependencies, and cross-platform compatibility (Unity, Godot, MAUI, Console, ASP.NET). It provides a modular architecture for building AI agents with ReAct reasoning loops, tool management, conversation handling, RAG, long-term memory, workflow graphs, and MCP support.

## Design Philosophy

| Principle | Description |
|---|---|
| **Zero MS Service Stack** | No dependency on `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.Logging`, or similar |
| **Pure C# Compliance** | Targets `netstandard2.1` (Unity-compatible) with no platform-specific dependencies |
| **Composable** | Every component is an interface-driven plugin; assemble what you need |
| **JSON-First Configuration** | Agents, graphs, tools, and memory are configurable via JSON schema |
| **Progressive Complexity** | Start with a simple ReAct loop; add memory, RAG, MCP as needed |
| **Game Engine Friendly** | No reflection-heavy patterns, no async-unsafe code, no platform-pinned dependencies |

## Solution Structure

```
Nexus/
├── Nexus.Core/                     # Core interfaces and abstractions (netstandard2.1)
│   ├── Agent/
│   │   ├── IAgent.cs               # Base agent interface
│   │   ├── AgentConfig.cs          # Agent configuration model
│   │   └── AgentResult.cs          # Agent execution result
│   ├── ReAct/
│   │   ├── IReActLoop.cs           # ReAct loop interface
│   │   ├── ReActStep.cs            # Single reasoning-action-observation step
│   │   └── ReActConfig.cs          # Loop configuration (max steps, etc.)
│   ├── Tools/
│   │   ├── ITool.cs                # Tool interface
│   │   ├── ToolResult.cs           # Tool execution result
│   │   └── ToolCollection.cs       # Tool registry/collection
│   ├── Conversation/
│   │   ├── IConversationStore.cs   # Conversation persistence interface
│   │   ├── Message.cs              # Message model (role, content, metadata)
│   │   └── Conversation.cs         # Conversation history container
│   ├── Memory/
│   │   ├── IMemoryStore.cs         # Long-term memory interface
│   │   ├── MemoryEntry.cs          # Memory entry model
│   │   └── ISummaryGenerator.cs    # Summarization interface
│   ├── RAG/
│   │   ├── IRagEngine.cs           # Retrieval-Augmented Generation interface
│   │   ├── IDocumentStore.cs       # Document storage interface
│   │   ├── IEmbeddingProvider.cs   # Embedding generation interface
│   │   └── ChunkingStrategy.cs     # Document chunking strategies
│   ├── Workflow/
│   │   ├── IWorkflowGraph.cs       # Graph/workflow definition interface
│   │   ├── WorkflowNode.cs         # Node definition
│   │   ├── WorkflowEdge.cs         # Edge/transition definition
│   │   └── IGraphRunner.cs         # Graph execution engine
│   ├── MCP/
│   │   ├── IMcpClient.cs           # Model Context Protocol client interface
│   │   ├── McpServerInfo.cs        # MCP server configuration
│   │   └── McpToolAdapter.cs       # Adapts MCP tools to ITool
│   ├── LLM/
│   │   ├── ILlmProvider.cs         # LLM provider interface
│   │   ├── LlmRequest.cs           # Request model
│   │   └── LlmResponse.cs          # Response model
│   ├── SubAgent/
│   │   ├── ISubAgentCoordinator.cs # Sub-agent delegation interface
│   │   └── SubAgentConfig.cs       # Sub-agent configuration
│   └── Serialization/
│       ├── IJsonSerializer.cs      # JSON abstraction (no Newtonsoft dependency forced)
│       └── ConfigConverter.cs      # JSON config to object graph
│
├── Nexus.Providers/                # LLM provider implementations
│   ├── Nexus.Providers.OpenAI/     # OpenAI / Azure OpenAI
│   ├── Nexus.Providers.Anthropic/  # Anthropic Claude
│   └── Nexus.Providers.Ollama/     # Local Ollama (good for game dev testing)
│
├── Nexus.Memory/                   # Memory implementations
│   ├── Nexus.Memory.InMemory/      # In-memory store (default)
│   ├── Nexus.Memory.LiteDB/        # LiteDB-backed persistence
│   └── Nexus.Memory.Sqlite/        # SQLite-backed persistence
│
├── Nexus.RAG/                      # RAG implementations
│   ├── Nexus.RAG.Basic/            # Simple keyword + chunk retrieval
│   └── Nexus.RAG.Embedding/        # Embedding-based semantic search
│
├── Nexus.Workflow/                 # Workflow/graph engines
│   └── Nexus.Workflow.Json/        # JSON-defined workflow graph runner
│
├── Nexus.MCP/                      # MCP protocol implementations
│   └── Nexus.MCP.Transport/        # SSE and stdio transport
│
├── Nexus.Serialization/            # Serialization implementations
│   └── Nexus.Serialization.SystemTextJson/  # System.Text.Json adapter
│
└── Nexus.sln                       # Solution file
```

## Phase 1: Core Foundation

### 1.1 Core Abstractions (`Nexus.Core`)

#### `ILlmProvider` - LLM Communication
```csharp
public interface ILlmProvider
{
    string ProviderName { get; }
    Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct = default);
    Task<IAsyncEnumerable<string>> StreamAsync(LlmRequest request, CancellationToken ct = default);
}
```

- Pure abstraction — no dependency on HttpClient directly in interface
- Supports both single-response and streaming
- Request carries messages, tools, system prompt, temperature, stop tokens
- Response carries content, finish reason, token usage, tool call IDs

#### `ITool` - Tool Abstraction
```csharp
public interface ITool
{
    string Name { get; }
    string Description { get; }
    string Version { get; }
    ToolSchema Schema { get; }        // JSON Schema for parameters
    Task<ToolResult> ExecuteAsync(string parameters, CancellationToken ct = default);
}
```

- `ToolSchema` describes parameters as JSON Schema (for LLM function calling)
- `ToolResult` carries success/failure, result content, error details, metadata
- `ToolCollection` is a thread-safe registry with name-based lookup

#### `IAgent` - The Agent
```csharp
public interface IAgent
{
    string Id { get; }
    string Name { get; }
    AgentConfig Config { get; }
    Task<AgentResult> ExecuteAsync(Conversation conversation, CancellationToken ct = default);
}
```

- Single entry point for running an agent
- `AgentConfig` carries system prompt, LLM provider reference, tool collection reference, memory references, max iterations
- `AgentResult` carries final response, full step history, token usage, errors

### 1.2 ReAct Loop Implementation

The ReAct (Reasoning + Acting) loop is the core execution engine.

```
┌─────────────────────────────────────────────────────────────────┐
│                        ReAct Loop                               │
│                                                                  │
│  ┌──────────┐     ┌──────────┐     ┌──────────┐                │
│  │  Thought  │────>│  Action  │────>│  Observe │──┐             │
│  │  (LLM)   │     │  (Tool)  │     │ (Result) │  │             │
│  └──────────┘     └──────────┘     └──────────┘  │             │
│        │                                            │             │
│        │    ┌───────────────────────────────────────┘             │
│        │    │  (loop until final answer or max steps)             │
│        ▼    ▼                                                     │
│  ┌──────────────────────────────────────────────┐                │
│  │         Final Answer / Aggregate Result       │                │
│  └──────────────────────────────────────────────┘                │
└─────────────────────────────────────────────────────────────────┘
```

**Step Detail:**
1. **Thought**: LLM receives conversation history + tool schemas, produces either a final answer or a tool call
2. **Action**: Parse tool call from LLM response (function calling or structured output), execute the tool
3. **Observe**: Tool result is appended as a new message, loop continues
4. **Repeat** until final answer or max iterations reached

**Key Design Decisions:**
- Tool call extraction must support both native function-calling APIs (OpenAI, Anthropic) and text-parsed formats (for local models)
- A `ToolCallParser` strategy pattern handles different response formats
- Streaming support: can stream intermediate thoughts or final answer incrementally

### 1.3 Tool Call Management

```csharp
public class ToolCollection : IEnumerable<ITool>
{
    // Thread-safe register/unregister/resolve
    // Support for tool name aliasing
    // JSON serializable for configuration
}
```

**Features:**
- Register tools by name
- Allow/block lists for security
- Tool result truncation (prevent context overflow)
- Error handling and retry policies
- Concurrent execution support for independent tools

### 1.4 Conversation Management

```csharp
public class Conversation
{
    public string Id { get; }
    public string AgentId { get; }
    public List<Message> Messages { get; }
    public Dictionary<string, object> Metadata { get; }
    
    // Add methods, truncation strategies, serialization
}
```

**Features:**
- Message model with role (system, user, assistant, tool), content, tool_call_id, metadata
- Context window management: automatic truncation strategies (drop oldest, summarize, sliding window)
- Token counting (via LLM provider or heuristic)
- Save/load conversation state
- Support for multimodal content (text, image URLs, base64 images)

## Phase 2: Memory & RAG

### 2.1 Long-Term Memory

```
┌─────────────────┐     ┌──────────────────┐     ┌──────────────────┐
│  Conversation   │────>│  Memory Store    │────>│  Next Conversation│
│  (current)      │     │  (summaries,     │     │  context enriched │
│                 │     │   key facts,      │     │  with memories    │
│                 │     │   embeddings)     │     │                   │
└─────────────────┘     └──────────────────┘     └──────────────────┘
```

**Two Memory Types:**

1. **Working Memory** — short-term, within current conversation (implicit via message list)
2. **Long-Term Memory** — persisted across conversations
   - **Summary Memory**: Compress past conversations into summaries
   - **Fact Memory**: Extract key facts/entities as structured records
   - **Episodic Memory**: Store full conversation snapshots with retrieval

**Memory Retrieval Strategies:**
- Last-N summaries (sliding window of summaries)
- Semantic retrieval (embedding-based)
- Recency + relevance scoring

### 2.2 RAG (Retrieval-Augmented Generation)

```
┌────────────────────┐
│   Document Input   │
│  (text, markdown,  │
│   code, JSON)      │
└────────┬───────────┘
         ▼
┌────────────────────┐
│   Chunking         │
│  - Fixed size      │
│  - Semantic        │
│  - Recursive       │
└────────┬───────────┘
         ▼
┌────────────────────┐     ┌──────────────────┐
│   Embedding        │────>│  Vector Store     │
│   (via provider)   │     │  (in-memory,      │
│                    │     │   LiteDB, SQLite)  │
└────────────────────┘     └────────┬───────────┘
                                    ▼
┌────────────────────┐     ┌──────────────────┐
│   Query            │────>│  Retrieve         │────> Context for LLM
│   (user question)  │     │  top-K chunks     │
└────────────────────┘     └──────────────────┘
```

**Chunking Strategies:**
- Fixed-size with overlap
- Recursive character splitting (by paragraph, sentence)
- Semantic chunking (using embedding similarity boundaries)
- Code-aware chunking (respect function/class boundaries)

**Retrieval:**
- Cosine similarity search for embeddings
- Hybrid search (keyword + semantic, with weighting)
- Reranking of retrieved chunks

**Context Injection:**
- Retrieved chunks formatted as context block in system prompt
- Citation tracking (which document/chunk contributed)

### 2.3 Embedding Provider Interface

```csharp
public interface IEmbeddingProvider
{
    string ProviderName { get; }
    int Dimensions { get; }
    Task<float[]> GenerateEmbeddingAsync(string text, CancellationToken ct = default);
    Task<float[][]> GenerateEmbeddingsAsync(IEnumerable<string> texts, CancellationToken ct = default);
}
```

- Providers: OpenAI, Ollama (local), lightweight ONNX runtime for game builds
- Caching of embeddings to avoid redundant computation

## Phase 3: Workflow / Graph

### 3.1 Workflow Graph Architecture

```
┌────────────────────────────────────────────────────────────┐
│                    Workflow Graph                           │
│                                                             │
│  ┌─────────┐     ┌─────────┐     ┌─────────┐              │
│  │  Node A  │────>│  Node B  │────>│  Node C  │            │
│  │  (Input) │     │ (Router)│     │ (Output) │            │
│  └─────────┘     └────┬────┘     └─────────┘              │
│                        │                                    │
│                   ┌────▼────┐                               │
│                   │  Node D  │  (parallel branch)           │
│                   │ (Search) │                               │
│                   └─────────┘                               │
└─────────────────────────────────────────────────────────────┘
```

**Node Types:**
| Node Type | Description |
|---|---|
| `LLMNode` | Invoke an LLM with a prompt template |
| `ToolNode` | Execute a specific tool |
| `RouterNode` | Conditional routing based on LLM output or data |
| `CodeNode` | Execute arbitrary C# logic (sandboxed) |
| `SubAgentNode` | Delegate to a sub-agent |
| `InputNode` | Entry point, parses user input |
| `OutputNode` | Terminal node, formats final response |
| `ParallelNode` | Fan-out to multiple branches |
| `MergeNode` | Join parallel branches |
| `LoopNode` | Repeat a subgraph until condition met |
| `MapNode` | Apply same operation to list of items |

**Graph Definition (JSON example):**
```json
{
  "graph": {
    "nodes": [
      { "id": "input", "type": "input", "config": {} },
      { "id": "router", "type": "router", "config": {
          "prompt": "Classify the query as 'search' or 'chat'",
          "output_key": "classification"
      }},
      { "id": "search", "type": "tool", "config": {
          "tool_name": "web_search",
          "max_results": 5
      }},
      { "id": "respond", "type": "llm", "config": {
          "system_prompt": "Answer using the search results.",
          "temperature": 0.7
      }},
      { "id": "chat", "type": "llm", "config": {
          "system_prompt": "You are a helpful assistant.",
          "temperature": 0.9
      }},
      { "id": "output", "type": "output", "config": {} }
    ],
    "edges": [
      { "from": "input", "to": "router" },
      { "from": "router", "to": "search", "condition": "classification == 'search'" },
      { "from": "router", "to": "chat", "condition": "classification == 'chat'" },
      { "from": "search", "to": "respond" },
      { "from": "respond", "to": "output" },
      { "from": "chat", "to": "output" }
    ]
  }
}
```

### 3.2 State Management

- Graph state is a `Dictionary<string, object>` passed between nodes
- Each node reads from and writes to the state dictionary
- `RouterNode` evaluates conditions against state
- State can be persisted/serialized for long-running workflows

### 3.3 Graph Runner

```csharp
public interface IGraphRunner
{
    Task<GraphResult> RunAsync(GraphDefinition graph, 
                               Dictionary<string, object> initialState,
                               CancellationToken ct = default);
    event Action<GraphExecutionEvent> OnNodeEnter;
    event Action<GraphExecutionEvent> OnNodeExit;
    event Action<GraphExecutionError> OnError;
}
```

- Events for UI progress visualization (useful in Unity/Godot)
- Error handling per node (retry, skip, abort)
- Max execution time guard
- Cycle detection for loops

## Phase 4: Sub-Agent Support

### 4.1 Sub-Agent Architecture

```
┌──────────────────────────────────────────────────────────────┐
│                     Parent Agent                              │
│                                                               │
│  ┌──────────────────────────────────────────────────────┐    │
│  │  SubAgentCoordinator                                  │    │
│  │  - Routes tasks to appropriate sub-agent              │    │
│  │  - Manages sub-agent lifecycle                        │    │
│  │  - Aggregates results                                 │    │
│  └──────────────────────────────────────────────────────┘    │
│                         │                                      │
│         ┌───────────────┼───────────────┐                      │
│         ▼               ▼               ▼                      │
│  ┌────────────┐  ┌────────────┐  ┌────────────┐               │
│  │ Sub-Agent A │  │ Sub-Agent B │  │ Sub-Agent C │             │
│  │ (Research)  │  │ (Coding)   │  │ (Review)   │             │
│  └────────────┘  └────────────┘  └────────────┘               │
└──────────────────────────────────────────────────────────────┘
```

**Delegation Strategies:**
1. **Static routing** — agent A always handles X
2. **LLM-based routing** — parent LLM decides which sub-agent to invoke
3. **Tool-based delegation** — sub-agents exposed as tools to the parent agent

**Sub-Agent as a Tool:**
- Sub-agents implement `ITool` where `ExecuteAsync` runs the sub-agent with the given input
- Enables recursive agent hierarchies
- Results streamed back to parent

### 4.2 Sub-Agent Communication

- Input/output via serialized `Dictionary<string, object>` (JSON-compatible)
- Shared context can be passed (conversation history, relevant memories)
- Result aggregation: parent can collect from multiple sub-agents and synthesize

## Phase 5: MCP (Model Context Protocol)

### 5.1 MCP Client Architecture

```
┌─────────────────────────────────────────────────────┐
│                    MCP Client                        │
│                                                      │
│  ┌──────────────┐    ┌──────────────┐               │
│  │  Transport    │───>│  Protocol     │              │
│  │  (stdio, SSE) │    │  (JSON-RPC)  │              │
│  └──────────────┘    └──────┬───────┘               │
│                              │                        │
│                   ┌──────────▼──────────┐            │
│                   │   Tool Discovery     │            │
│                   │   & Invocation       │            │
│                   └──────────┬──────────┘            │
│                              │                        │
│                   ┌──────────▼──────────┐            │
│                   │  McpToolAdapter     │            │
│                   │  (ITool wrapper)    │            │
│                   └────────────────────┘            │
└─────────────────────────────────────────────────────┘
```

**Transports:**
- **stdio**: Spawn MCP server as subprocess, communicate via stdin/stdout (simplest for dev)
- **SSE**: HTTP Server-Sent Events (for remote servers)
- **Custom**: Extensible transport interface

**Protocol:**
- JSON-RPC 2.0 message format
- Tool discovery (list tools)
- Tool invocation (call tool)
- Resource management (if MCP server exposes resources)
- Connection lifecycle: initialize, negotiate capabilities, run, shutdown

**Integration:**
- `McpToolAdapter` wraps MCP tools as `ITool` instances
- Auto-discovered on connection
- Hot-reload supported (reconnect to re-discover)

## Phase 6: Other Agent Architectures

### 6.1 Planned Architecture Support

| Architecture | Description | Priority |
|---|---|---|
| **Plan-and-Execute** | Agent first plans steps, then executes them sequentially | Medium |
| **Reflection** | Agent generates output, critiques itself, refines | Medium |
| **Mixture of Agents** | Multiple agents generate responses, aggregator synthesizes best | Low |
| **Tree-of-Thoughts** | Explore multiple reasoning paths simultaneously | Low |
| **Self-Consistency** | Run same prompt multiple times, vote on best answer | Low |
| **Orchestrator-Worker** | Orchestrator delegates to specialized worker agents | Medium (covers sub-agent) |

### 6.2 Extensibility Points

- New architectures implement `IAgent` or extend `ReActLoop`
- Workflow graphs can compose architectures (e.g., a reflection node within a graph)
- Architecture config can be JSON-defined for quick experimentation

## Cross-Cutting Concerns

### Dependency Injection

No MS DI container. Instead, provide:
1. **Manual wiring** — simple constructors and factory methods
2. **Service locator pattern** — lightweight `ServiceRegistry` class (optional)
3. **Builder pattern** — fluent configuration API:

```csharp
var agent = AgentBuilder.Create()
    .WithLlmProvider(new OpenAiProvider("sk-..."))
    .WithTool(new WebSearchTool())
    .WithMemory(new LiteDbMemoryStore("memories.db"))
    .WithReActLoop(maxSteps: 10)
    .Build();
```

### Logging

- Simple `ILogger` interface with `LogLevel`
- Default `ConsoleLogger` and `NullLogger` implementations
- No dependency on `Microsoft.Extensions.Logging`
- Event-based hooks for UI progress display

### Serialization

- `IJsonSerializer` interface to abstract JSON handling
- Default implementation using `System.Text.Json` (included in .NET Standard 2.1 via package)
- Optional Newtonsoft.Json adapter for Unity compatibility (Unity ships Newtonsoft)

### Async Support

- `Task`-based async throughout
- `CancellationToken` on all long-running operations
- `IAsyncEnumerable` for streaming support
- Unity-compatible: provide synchronous wrapper extension methods

### Error Handling

- `AgentException` base class for framework errors
- `ToolExecutionException` for tool failures
- `LlmException` for provider errors
- Retry policies with exponential backoff
- Graceful degradation (continue on tool error if allowed)

## Implementation Roadmap

### Phase 1: Core (Priority: Highest)
1. Set up solution structure with `Nexus.Core` class library
2. Define core interfaces: `IAgent`, `ILlmProvider`, `ITool`, `IConversationStore`
3. Implement `Message`, `Conversation`, `ToolCollection`
4. Implement `ReActLoop` — the core execution engine
5. Implement `ToolCallParser` for function-calling and text-based formats
6. Implement basic `InMemoryConversationStore`
7. Create first LLM provider (OpenAI) as reference implementation
8. Create `AgentBuilder` fluent API
9. Unit tests for ReAct loop, tool management, conversation

### Phase 2: Memory & RAG (Priority: High)
1. Define `IMemoryStore`, `MemoryEntry` interfaces
2. Implement `InMemoryMemoryStore`
3. Implement conversation summarization strategy
4. Define `IRagEngine`, `IDocumentStore`, `IEmbeddingProvider`
5. Implement chunking strategies
6. Implement in-memory vector store with cosine similarity
7. Create embedding provider (Ollama + OpenAI)
8. Context injection for RAG into ReAct loop
9. Implement `LiteDBMemoryStore` for persistence
10. Unit + integration tests

### Phase 3: Workflow / Graph (Priority: Medium)
1. Define `IWorkflowGraph`, `WorkflowNode`, `WorkflowEdge`
2. Define all node types
3. Implement JSON graph definition parser
4. Implement `GraphRunner` with state management
5. Implement router node with condition evaluation
6. Implement parallel node support
7. Create graph visualizer / debugger (optional)
8. Implement `SubAgentNode` (ties into Phase 4)
9. Unit + integration tests

### Phase 4: Sub-Agent (Priority: Medium)
1. Define `ISubAgentCoordinator`
2. Implement sub-agent as `ITool` wrapper
3. Implement static routing
4. Implement LLM-based routing
5. Implement result aggregation
6. Integration tests

### Phase 5: MCP (Priority: Medium)
1. Define `IMcpClient`, `IMcpTransport`
2. Implement JSON-RPC 2.0 message handling
3. Implement stdio transport
4. Implement SSE transport
5. Implement `McpToolAdapter` (wraps MCP tools as `ITool`)
6. Auto-discovery on connection
7. Connection lifecycle management
8. Integration tests with reference MCP servers

### Phase 6: Other Architectures (Priority: Low)
1. Plan-and-Execute agent
2. Reflection agent
3. Orchestrator-Worker (extends sub-agent)
4. Tree-of-Thoughts / Self-Consistency
5. Documentation and examples

## Testing Strategy

| Layer | Testing Approach | Example |
|---|---|---|
| **Unit** | Core logic in isolation with mocked dependencies | ReAct loop with mock LLM returning known responses |
| **Integration** | Real LLM + tools in controlled scenarios | Full conversation with RAG retrieval |
| **Contract** | Interface compliance tests | Ensure all `ITool` implementations pass same validation suite |
| **Performance** | Token usage, latency, memory benchmarks | Measure context window management efficiency |
| **Compatibility** | Run tests across target platforms | Test on .NET 8, Unity mono, Godot mono runners |

## Future Considerations

- **Pluggable authentication** for providers (API key, OAuth, Azure AD)
- **Agent to agent communication** protocol (allowing agents to call each other across process boundaries)
- **Plugin system** for loading external tools/memory providers at runtime
- **Observability** hooks for OpenTelemetry-style tracing
- **Built-in evaluation** framework for testing agent performance
- **WebAssembly** support for browser-based agents
- **AOT compilation** compatibility for Unity IL2CPP and game console targets
