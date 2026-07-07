using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.LLM;

namespace Nexus.Core.Tools;

/// <summary>
/// An abstract base for implementing <see cref="ITool{T}"/> suitable for
/// AOT environments such as IL2CPP, Unity, or Native AOT where runtime
/// reflection is unavailable or restricted.
///
/// The parameter type <typeparamref name="T"/> implements
/// <see cref="IManualToolParameter"/> and may define its own JSON Schema
/// via <see cref="IManualToolParameter.BuildSchema"/> (instance method)
/// or via a <c>static readonly</c> field for zero-allocation access.
///
/// JSON deserialization from the raw string to <typeparamref name="T"/>
/// is handled automatically.
///
/// Supports two execution modes (like <see cref="Mcp.McpToolWrapper"/>):
/// <list type="bullet">
///   <item><b>Auto-approve</b> (<c>RequiresApproval = false</c>, default) — executes the tool
///   directly without user intervention.</item>
///   <item><b>Requires approval</b> (<c>RequiresApproval = true</c>) — returns a
///   <see cref="ToolResult.Interrupt"/> with <c>tool_call</c> reason, pausing the agent
///   for user review/approval of parameters before execution.</item>
/// </list>
///
/// <para><b>Note:</b> No <c>Activator.CreateInstance</c> is used anywhere in
/// this base class, making it fully compatible with AOT/IL2CPP environments.</para>
/// </summary>
/// <typeparam name="T">
/// The strongly-typed parameter type, implementing <see cref="IManualToolParameter"/>.
/// </typeparam>
/// <example>
/// <code>
/// // Parameter class defines schema via a static readonly field
/// internal sealed record class GreetParams : IManualToolParameter
/// {
///     public static readonly Dictionary<string, object> Schema = ToolSchema.Object(
///         ToolSchema.Prop("name", "The name to greet", required: true)
///     );
///
///     public string Name { get; init; } = string.Empty;
///     public Dictionary<string, object> BuildSchema() => Schema;
/// }
///
/// // Tool class defines ToToolDefinition() referencing the static schema
/// internal sealed class GreetTool : ManualToolBase<GreetParams>
/// {
///     public override string Name => "greet";
///     public override string Description => "Greets a person by name.";
///
///     public override Task<ToolResult> ExecuteAsync(GreetParams p, AgentRuntimeData r, CancellationToken ct)
///     {
///         return Task.FromResult(ToolResult.FromSuccess($"Hello, {p.Name}!"));
///     }
///
///     public override LlmToolDefinition ToToolDefinition() => new()
///     {
///         Name = Name, Description = Description,
///         Parameters = GreetParams.Schema
///     };
/// }
/// </code>
/// </example>
public abstract class ManualToolBase<T> : ITool<T> where T : IManualToolParameter, new()
{
    private bool _requiresApproval;

    /// <inheritdoc />
    public abstract string Name { get; }

    /// <inheritdoc />
    public abstract string Description { get; }

    /// <summary>
    /// Gets or sets whether this tool requires explicit user approval before executing.
    /// When <c>true</c>, the first call to <see cref="ExecuteAsync(string, AgentRuntimeData, string, CancellationToken)"/>
    /// returns an interrupt with <see cref="InterruptReasons.ToolCall"/>, pausing the agent
    /// for user review. After the user approves, the runtime calls
    /// <see cref="ExecuteAsyncAfterResolve(string, AgentRuntimeData, string, CancellationToken)"/>
    /// which executes the tool directly.
    /// Default: <c>false</c> (auto-approve, execute directly).
    /// </summary>
    public bool RequiresApproval
    {
        get => _requiresApproval;
        set => _requiresApproval = value;
    }

    /// <summary>
    /// Sets whether this tool requires user approval before execution.
    /// Convenience method matching <see cref="Mcp.McpToolWrapper.SetRequiresApproval"/>.
    /// </summary>
    public void SetRequiresApproval(bool requiresApproval)
    {
        _requiresApproval = requiresApproval;
    }

    /// <summary>
    /// When overridden in a derived class, executes the tool with the given
    /// strongly-typed parameters.
    /// </summary>
    /// <param name="parameters">The deserialized strongly-typed parameters.</param>
    /// <param name="runtimeData">The runtime data for the current agent execution.</param>
    /// <param name="toolCallId">The unique identifier of the tool call, used to correlate interrupts with the originating LLM request.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A <see cref="ToolResult"/> containing the execution result.</returns>
    public abstract Task<ToolResult> ExecuteAsync(T parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether this tool requires user approval before execution.
    /// By default, returns the value of <see cref="RequiresApproval"/>, but can be overridden in derived classes to implement custom logic based on the parameters or runtime data.
    /// </summary>
    /// <param name="parameters"></param>
    /// <param name="runtimeData"></param>
    /// <param name="toolCallId"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    public virtual Task<bool> CheckNeedApprovalAsync(T parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(RequiresApproval);
    }
    
    /// <summary>
    /// Executes the tool by first deserializing the JSON <paramref name="parameters"/>
    /// string to <typeparamref name="T"/>, then calling
    /// <see cref="ExecuteAsync(T, AgentRuntimeData, string, CancellationToken)"/>.
    /// Uses <see cref="JsonSerializer.Deserialize{T}(string, JsonSerializerOptions?)"/>
    /// which is compatible with source-generated serializers in AOT scenarios.
    ///
    /// When <see cref="RequiresApproval"/> is <c>true</c>, instead of executing directly,
    /// this returns an interrupt so the UI can present the parameters for user review/approval.
    /// </summary>
    /// <remarks>
    /// When the parameters string is null or empty, <c>default(T)</c> is passed
    /// to the typed <see cref="ExecuteAsync(T, AgentRuntimeData, string, CancellationToken)"/>.
    /// No <c>Activator.CreateInstance</c> is used.
    /// </remarks>
    public async Task<ToolResult> ExecuteAsync(string parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        try
        {
            var parsed = string.IsNullOrWhiteSpace(parameters) ? default : JsonSerializer.Deserialize<T>(parameters, JsonSerializerOptions.Web);
            
            // ── Approval mode: return interrupt for user review ──
            if (await CheckNeedApprovalAsync(parsed ?? new T(), runtimeData, toolCallId, cancellationToken).ConfigureAwait(false))
            {
                return ToolResult.FromToolCallInterrupt(Name, parameters, ToToolDefinition().Parameters);
            }
            
            // ── Auto-approve mode: execute directly ──
            return await ExecuteAsync(parsed ?? new T(), runtimeData, toolCallId, cancellationToken);
        }
        catch (JsonException ex)
        {
            return ToolResult.FromError($"Failed to parse parameters: {ex.Message}");
        }
    }

    /// <summary>
    /// After the user approves execution (during approval mode), this method is called
    /// to actually execute the tool. It always executes directly, regardless of
    /// <see cref="RequiresApproval"/>.
    /// </summary>
    public Task<ToolResult> ExecuteAsyncAfterResolve(string parameters, AgentRuntimeData runtimeData, string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var parsed = string.IsNullOrWhiteSpace(parameters) ? default : JsonSerializer.Deserialize<T>(parameters, JsonSerializerOptions.Web);
            return ExecuteAsync(parsed ?? new T(), runtimeData, toolCallId, cancellationToken);
        }
        catch (JsonException ex)
        {
            return Task.FromResult(ToolResult.FromError($"Failed to parse parameters: {ex.Message}"));
        }
    }

    /// <summary>
    /// Builds the <see cref="LlmToolDefinition"/> for this tool.
    /// The derived class should override this to provide the tool definition,
    /// typically referencing a static schema field on <typeparamref name="T"/>
    /// built with <see cref="ToolSchema"/> helpers.
    /// </summary>
    /// <returns>An <see cref="LlmToolDefinition"/> describing this tool.</returns>
    public abstract LlmToolDefinition ToToolDefinition();
}
