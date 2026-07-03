using System.Threading;
using System.Threading.Tasks;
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
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A <see cref="ToolResult"/> containing the execution result.</returns>
    Task<ToolResult> ExecuteAsync(string parameters, CancellationToken cancellationToken = default);

    /// <summary>
    /// Converts this tool to an <see cref="LlmToolDefinition"/> for inclusion in LLM requests.
    /// </summary>
    /// <returns>An <see cref="LlmToolDefinition"/> describing this tool.</returns>
    LlmToolDefinition ToToolDefinition();
}
