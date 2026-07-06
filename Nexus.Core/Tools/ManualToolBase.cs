using System;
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
    /// <inheritdoc />
    public abstract string Name { get; }

    /// <inheritdoc />
    public abstract string Description { get; }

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
    /// When overridden in a derived class, executes the tool with the given
    /// strongly-typed parameters after resolving any interrupts.
    /// </summary>
    public virtual Task<ToolResult> ExecuteAsyncAfterResolve(T parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default) 
        => throw new NotImplementedException("ExecuteAsyncAfterResolve is not implemented for this tool.");

    /// <summary>
    /// Executes the tool by first deserializing the JSON <paramref name="parameters"/>
    /// string to <typeparamref name="T"/>, then calling
    /// <see cref="ExecuteAsync(T, AgentRuntimeData, string, CancellationToken)"/>.
    /// Uses <see cref="JsonSerializer.Deserialize{T}(string, JsonSerializerOptions?)"/>
    /// which is compatible with source-generated serializers in AOT scenarios.
    /// </summary>
    /// <remarks>
    /// When the parameters string is null or empty, <c>default(T)</c> is passed
    /// to the typed <see cref="ExecuteAsync(T, AgentRuntimeData, string, CancellationToken)"/>.
    /// No <c>Activator.CreateInstance</c> is used.
    /// </remarks>
    public Task<ToolResult> ExecuteAsync(string parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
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

    public Task<ToolResult> ExecuteAsyncAfterResolve(string parameters, AgentRuntimeData runtimeData, string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var parsed = string.IsNullOrWhiteSpace(parameters) ? default : JsonSerializer.Deserialize<T>(parameters, JsonSerializerOptions.Web);
            return ExecuteAsyncAfterResolve(parsed ?? new T(), runtimeData, toolCallId, cancellationToken);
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
