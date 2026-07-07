using System.Collections.Generic;

namespace Nexus.Core.Tools;

/// <summary>
/// Interface for parameter types used with <see cref="ManualToolBase{T}"/>.
/// The parameter class defines its own JSON Schema by implementing
/// <see cref="BuildSchema"/>, allowing fully manual schema construction
/// without reflection — suitable for AOT/IL2CPP environments.
/// </summary>
/// <example>
/// <code>
/// internal sealed record class CalculateParameters : IManualToolParameter
/// {
///     public string Expression { get; init; } = string.Empty;
///
///     public Dictionary&lt;string, object&gt; BuildSchema()
///     {
///         return ToolSchema.Object(
///             ToolSchema.Prop("expression", "The arithmetic expression", required: true)
///         );
///     }
/// }
/// </code>
/// </example>
public interface IManualToolParameter : IToolParameter
{
    /// <summary>
    /// Builds the JSON Schema dictionary for this parameter type.
    /// Called by <see cref="ManualToolBase{T}.ToToolDefinition"/>
    /// to construct the <c>parameters</c> field of an <c>LlmToolDefinition</c>.
    /// </summary>
    /// <returns>A dictionary representing the JSON Schema for the tool's parameters.</returns>
    Dictionary<string, object> BuildSchema();
}
