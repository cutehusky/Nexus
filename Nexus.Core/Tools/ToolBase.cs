using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.LLM;

namespace Nexus.Core.Tools;

/// <summary>
/// Provides a convenient base class for implementing <see cref="ITool{T}"/>.
/// Handles JSON deserialization of parameters to <typeparamref name="T"/> and
/// automatically generates <see cref="LlmToolDefinition.Parameters"/> from
/// properties decorated with <see cref="ToolParameterAttribute"/>.
///
/// Supports complex nested objects, <c>List<T></c>, <c>IEnumerable<T></c>,
/// nullable types, and primitive types via recursive schema building.
/// </summary>
/// <typeparam name="T">The strongly-typed parameter type, implementing <see cref="IToolParameter"/>.</typeparam>
public abstract class ToolBase<T> : ITool<T> where T : IToolParameter, new()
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
    /// string to <typeparamref name="T"/>, then calling <see cref="ExecuteAsync(T, AgentRuntimeData, string, CancellationToken)"/>.
    /// </summary>
    public async Task<ToolResult> ExecuteAsync(string parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        try
        {
            var parsed = string.IsNullOrWhiteSpace(parameters) ? default : JsonSerializer.Deserialize<T>(parameters, JsonSerializerOptions.Web);
            return await ExecuteAsync(parsed ?? new T(), runtimeData, toolCallId, cancellationToken);
        }
        catch (JsonException ex)
        {
            return ToolResult.FromError($"Failed to parse parameters: {ex.Message}");
        }
    }

    public async Task<ToolResult> ExecuteAsyncAfterResolve(string parameters, AgentRuntimeData runtimeData, string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var parsed = string.IsNullOrWhiteSpace(parameters) ? default : JsonSerializer.Deserialize<T>(parameters, JsonSerializerOptions.Web);
            return await ExecuteAsyncAfterResolve(parsed ?? new T(), runtimeData, toolCallId, cancellationToken);
        }
        catch (JsonException ex)
        {
            return ToolResult.FromError($"Failed to parse parameters: {ex.Message}");
        }
    }

    /// <summary>
    /// Automatically builds an <see cref="LlmToolDefinition"/> by recursively reflecting
    /// on the properties of <typeparamref name="T"/>. Properties decorated with
    /// <see cref="ToolParameterAttribute"/> are included. Complex nested objects,
    /// <c>List<T></c>/<c>IEnumerable<T></c>, and nullable types are
    /// supported through recursive schema construction.
    /// </summary>
    /// <returns>An <see cref="LlmToolDefinition"/> describing this tool.</returns>
    public virtual LlmToolDefinition ToToolDefinition()
    {
        var schema = BuildObjectSchema(typeof(T));
        Debug.WriteLine($"Tool '{Name}' schema: {JsonSerializer.Serialize(schema, JsonSerializerOptions.Web)}");
        return new LlmToolDefinition
        {
            Name = Name,
            Description = Description,
            Parameters = schema
        };
    }

    /// <summary>
    /// Recursively builds a JSON Schema dictionary for the given <paramref name="type"/>.
    /// </summary>
    private static Dictionary<string, object> BuildObjectSchema(Type type)
    {
        var properties = new Dictionary<string, object>();
        var requiredParams = new List<string>();

        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var attr = prop.GetCustomAttribute<ToolParameterAttribute>();
            string description = attr?.Description ?? string.Empty;
            bool isRequired = attr?.Required ?? false;

            var propType = prop.PropertyType;

            // Unwrap Nullable<T>
            var underlyingType = Nullable.GetUnderlyingType(propType);
            if (underlyingType != null)
                propType = underlyingType;

            var propSchema = new Dictionary<string, object>();

            if (IsComplexType(propType))
            {
                // Nested object — recurse
                propSchema["type"] = "object";
                if (!string.IsNullOrEmpty(description))
                    propSchema["description"] = description;

                var subSchema = BuildObjectSchema(propType);
                propSchema["properties"] = subSchema["properties"];
                if (subSchema.ContainsKey("required"))
                    propSchema["required"] = subSchema["required"];
            }
            else if (IsEnumerableType(propType, out var itemType))
            {
                // Array / List — recurse into item type
                propSchema["type"] = "array";
                if (!string.IsNullOrEmpty(description))
                    propSchema["description"] = description;

                if (IsComplexType(itemType))
                {
                    propSchema["items"] = BuildObjectSchema(itemType);
                }
                else
                {
                    propSchema["items"] = new Dictionary<string, object>
                    {
                        ["type"] = MapPrimitiveType(itemType)
                    };
                }
            }
            else
            {
                // Primitive / simple type
                propSchema["type"] = MapPrimitiveType(propType);
                if (!string.IsNullOrEmpty(description))
                    propSchema["description"] = description;
            }

            properties[ToCamelCase(prop.Name)] = propSchema;

            if (isRequired)
                requiredParams.Add(ToCamelCase(prop.Name));
        }

        var schema = new Dictionary<string, object>
        {
            ["type"] = "object",
            ["properties"] = properties
        };

        if (requiredParams.Count > 0)
            schema["required"] = requiredParams;

        return schema;
    }

    /// <summary>
    /// Returns <c>true</c> if the type is a complex (non-primitive, non-string) object
    /// that should be represented as a nested JSON Schema object.
    /// </summary>
    private static bool IsComplexType(Type type)
    {
        if (type.IsPrimitive || type == typeof(string) || type == typeof(decimal) || type == typeof(DateTime))
            return false;
        if (type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(List<>) || type.GetGenericTypeDefinition() == typeof(IEnumerable<>)))
            return false;
        return type.IsClass || (type.IsValueType && !type.IsEnum);
    }

    /// <summary>
    /// Returns <c>true</c> if the type is <c>List<T></c> or <c>IEnumerable<T></c>,
    /// and outputs the element type via <paramref name="itemType"/>.
    /// </summary>
    private static bool IsEnumerableType(Type type, out Type itemType)
    {
        if (type.IsGenericType)
        {
            var def = type.GetGenericTypeDefinition();
            if (def == typeof(List<>) || def == typeof(IEnumerable<>))
            {
                itemType = type.GetGenericArguments()[0];
                return true;
            }
        }
        itemType = null!;
        return false;
    }

    private static string MapPrimitiveType(Type type)
    {
        if (type == typeof(string)) return "string";
        if (type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte)) return "integer";
        if (type == typeof(float) || type == typeof(double) || type == typeof(decimal)) return "number";
        if (type == typeof(bool)) return "boolean";
        return "string";
    }

    private static string ToCamelCase(string name)
    {
        if (string.IsNullOrEmpty(name) || char.IsLower(name[0]))
            return name;
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
