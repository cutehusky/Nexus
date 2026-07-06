using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.LLM;

namespace Nexus.Core.Tools;

/// <summary>
/// Defines the contract for a tool that can be invoked by an agent.
/// Tools are callable functions that the LLM can request to execute,
/// such as web searches, file operations, code execution, etc.
/// </summary>
public interface ITool
{
    /// <summary>
    /// Gets the unique name of this tool, used by the LLM to reference it.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets a description of what this tool does, used by the LLM to decide when to call it.
    /// </summary>
    string Description { get; }

    /// <summary>
    /// Executes the tool with the given JSON-serialized parameters.
    /// </summary>
    /// <param name="parameters">The JSON-serialized parameters for the tool invocation.</param>
    /// <param name="runtimeData">The runtime data for the current agent execution, providing access to messages, state, and other context.</param>
    /// <param name="toolCallId">The unique identifier of the tool call, used to correlate interrupts with the originating LLM request.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A <see cref="ToolResult"/> containing the execution result.</returns>
    Task<ToolResult> ExecuteAsync(string parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default);

    Task<ToolResult> ExecuteAsyncAfterResolve(string parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Converts this tool to an <see cref="LlmToolDefinition"/> for inclusion in LLM requests.
    /// </summary>
    /// <returns>An <see cref="LlmToolDefinition"/> describing this tool.</returns>
    LlmToolDefinition ToToolDefinition();
}

/// <summary>
/// Defines a strongly-typed tool contract where parameters are deserialized
/// into <typeparamref name="T"/> for type-safe execution.
/// </summary>
/// <typeparam name="T">The strongly-typed parameter type, implementing <see cref="IToolParameter"/>.</typeparam>
public interface ITool<T> : ITool where T : IToolParameter
{
    /// <summary>
    /// Executes the tool with the given strongly-typed parameters.
    /// </summary>
    /// <param name="parameters">The deserialized parameters for the tool invocation.</param>
    /// <param name="runtimeData">The runtime data for the current agent execution.</param>
    /// <param name="toolCallId">The unique identifier of the tool call, used to correlate interrupts with the originating LLM request.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A <see cref="ToolResult"/> containing the execution result.</returns>
    Task<ToolResult> ExecuteAsync(T parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default);
}
