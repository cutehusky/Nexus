using System;

namespace Nexus.Core.Tools;

/// <summary>
/// Marks a property on an <see cref="IToolParameter"/> implementation as a
/// tool parameter. The property's name, type, and attribute metadata are
/// used to automatically build the JSON Schema for <see cref="ITool.ToToolDefinition"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class ToolParameterAttribute : Attribute
{
    /// <summary>
    /// Gets the description of this parameter, used by the LLM to understand what to provide.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Gets whether this parameter is required. Defaults to <c>true</c>.
    /// </summary>
    public bool Required { get; init; } = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="ToolParameterAttribute"/> class.
    /// </summary>
    /// <param name="description">A description of the parameter for the LLM.</param>
    public ToolParameterAttribute(string description)
    {
        Description = description ?? throw new ArgumentNullException(nameof(description));
    }
}
