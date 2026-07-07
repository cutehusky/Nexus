using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.Core.LLM;

/// <summary>
/// Generates JSON Schema dictionaries (compatible with <see cref="LlmRequest.JsonSchema"/>)
/// from .NET types using reflection and <see cref="System.Text.Json"/> serialization attributes.
///
/// This enables automatic structured output schema generation for agent result types
/// without requiring manual schema definition or third-party dependencies.
/// </summary>
public static class JsonSchemaGenerator
{
    /// <summary>
    /// Generates a JSON Schema <see cref="Dictionary{TKey,TValue}"/> for the specified type.
    /// The schema describes the JSON structure expected for LLM structured output,
    /// using property names, types, descriptions, and constraints inferred from
    /// <see cref="System.Text.Json"/> attributes and the type's public API.
    /// </summary>
    /// <param name="type">The .NET type to generate a schema for.</param>
    /// <param name="typeName">Optional name for the root schema type (defaults to the type's name).</param>
    /// <returns>A JSON Schema dictionary suitable for <see cref="LlmRequest.JsonSchema"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="type"/> is null.</exception>
    public static IReadOnlyDictionary<string, object> GenerateSchema(Type type, string? typeName = null)
    {
        if (type == null) throw new ArgumentNullException(nameof(type));

        // Handle collection types at the root
        if (IsCollectionType(type, out var elementType))
        {
            var itemsSchema = GeneratePropertySchema(elementType!);
            return new Dictionary<string, object>
            {
                ["type"] = "array",
                ["items"] = itemsSchema
            };
        }

        var schema = GenerateObjectSchema(type);
        return schema;
    }

    /// <summary>
    /// Generates a JSON Schema for the specified type, wrapping the result in a root
    /// object with <c>$schema</c> metadata suitable for use as an LLM response format.
    /// </summary>
    /// <param name="type">The .NET type to generate a schema for.</param>
    /// <param name="typeName">Optional name for the root schema type (defaults to the type's name).</param>
    /// <returns>A complete JSON Schema dictionary suitable for <see cref="LlmRequest.JsonSchema"/>.</returns>
    public static IReadOnlyDictionary<string, object> GenerateResponseSchema(Type type, string? typeName = null)
    {
        var schema = GenerateSchema(type, typeName);
        var result = new Dictionary<string, object>(schema)
        {
            ["$schema"] = "http://json-schema.org/draft-07/schema#"
        };
        return result;
    }

    /// <summary>
    /// Generates a JSON Schema for type <typeparamref name="T"/>.
    /// </summary>
    /// <typeparam name="T">The type to generate a schema for.</typeparam>
    /// <param name="typeName">Optional name for the root schema type.</param>
    /// <returns>A JSON Schema dictionary.</returns>
    public static IReadOnlyDictionary<string, object> GenerateSchema<T>(string? typeName = null)
        => GenerateSchema(typeof(T), typeName);

    /// <summary>
    /// Generates a JSON Schema for type <typeparamref name="T"/> suitable for LLM response format.
    /// </summary>
    public static IReadOnlyDictionary<string, object> GenerateResponseSchema<T>(string? typeName = null)
        => GenerateResponseSchema(typeof(T), typeName);

    // ── Private implementation ──

    private static Dictionary<string, object> GenerateObjectSchema(Type type)
    {
        var properties = new Dictionary<string, object>();
        var required = new List<string>();

        var bindingFlags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        // Collect properties
        foreach (var prop in type.GetProperties(bindingFlags))
        {
            if (prop.GetIndexParameters().Length > 0)
                continue; // Skip indexed properties

            if (ShouldIgnore(prop))
                continue;

            var name = GetJsonPropertyName(prop, out var isRequired);
            var propSchema = GeneratePropertySchema(prop.PropertyType);

            properties[name] = propSchema;

            if (isRequired)
                required.Add(name);
        }

        // Collect fields
        foreach (var field in type.GetFields(bindingFlags))
        {
            if (ShouldIgnore(field))
                continue;

            if (field.IsStatic)
                continue;

            var name = GetJsonFieldName(field, out var isRequired);
            var fieldSchema = GeneratePropertySchema(field.FieldType);

            properties[name] = fieldSchema;

            if (isRequired)
                required.Add(name);
        }

        var result = new Dictionary<string, object>
        {
            ["type"] = "object",
            ["properties"] = properties
        };

        if (required.Count > 0)
            result["required"] = required;

        // Add additional properties support based on JsonSerializerOptions behavior
        // By default, System.Text.Json ignores unknown properties unless specified
        result["additionalProperties"] = false;

        return result;
    }

    private static Dictionary<string, object> GeneratePropertySchema(Type type)
    {
        // Resolve nullable types
        var underlyingType = Nullable.GetUnderlyingType(type);
        var isNullable = underlyingType != null;
        var actualType = underlyingType ?? type;

        // Handle enums
        if (actualType.IsEnum)
        {
            var names = Enum.GetNames(actualType);
            var enumValues = names
                .Select(n => GetJsonEnumValue(actualType, n))
                .ToArray();

            var schema = new Dictionary<string, object>
            {
                ["type"] = "string",
                ["enum"] = enumValues
            };

            if (isNullable)
                schema["nullable"] = true;

            return schema;
        }

        // Handle primitive types
        if (actualType == typeof(string))
        {
            var schema = new Dictionary<string, object> { ["type"] = "string" };
            if (isNullable)
                schema["nullable"] = true;
            return schema;
        }

        if (actualType == typeof(bool))
        {
            var schema = new Dictionary<string, object> { ["type"] = "boolean" };
            if (isNullable)
                schema["nullable"] = true;
            return schema;
        }

        if (actualType == typeof(int) || actualType == typeof(long) || actualType == typeof(short) ||
            actualType == typeof(byte) || actualType == typeof(sbyte) || actualType == typeof(ushort) ||
            actualType == typeof(uint) || actualType == typeof(ulong))
        {
            var schema = new Dictionary<string, object> { ["type"] = "integer" };
            if (isNullable)
                schema["nullable"] = true;
            return schema;
        }

        if (actualType == typeof(float) || actualType == typeof(double) || actualType == typeof(decimal))
        {
            var schema = new Dictionary<string, object> { ["type"] = "number" };
            if (isNullable)
                schema["nullable"] = true;
            return schema;
        }

        // Handle DateTime and DateTimeOffset as string with format
        if (actualType == typeof(DateTime) || actualType == typeof(DateTimeOffset))
        {
            var schema = new Dictionary<string, object>
            {
                ["type"] = "string",
                ["format"] = "date-time"
            };
            if (isNullable)
                schema["nullable"] = true;
            return schema;
        }

        // Handle TimeSpan as string
        if (actualType == typeof(TimeSpan))
        {
            var schema = new Dictionary<string, object> { ["type"] = "string" };
            if (isNullable)
                schema["nullable"] = true;
            return schema;
        }

        // Handle Guid as string
        if (actualType == typeof(Guid))
        {
            var schema = new Dictionary<string, object> { ["type"] = "string" };
            if (isNullable)
                schema["nullable"] = true;
            return schema;
        }

        // Handle Uri as string
        if (actualType == typeof(Uri))
        {
            var schema = new Dictionary<string, object> { ["type"] = "string", ["format"] = "uri" };
            if (isNullable)
                schema["nullable"] = true;
            return schema;
        }

        // Handle Dictionary<string, TValue>
        if (actualType.IsGenericType && actualType.GetGenericTypeDefinition() == typeof(Dictionary<,>))
        {
            var genericArgs = actualType.GetGenericArguments();
            if (genericArgs[0] == typeof(string))
            {
                var valueSchema = GeneratePropertySchema(genericArgs[1]);
                return new Dictionary<string, object>
                {
                    ["type"] = "object",
                    ["additionalProperties"] = valueSchema
                };
            }
        }

        // Handle IDictionary<string, TValue>
        if (typeof(IDictionary).IsAssignableFrom(actualType) && actualType.IsGenericType)
        {
            var genericArgs = actualType.GetGenericArguments();
            if (genericArgs.Length == 2 && genericArgs[0] == typeof(string))
            {
                var valueSchema = GeneratePropertySchema(genericArgs[1]);
                return new Dictionary<string, object>
                {
                    ["type"] = "object",
                    ["additionalProperties"] = valueSchema
                };
            }
        }

        // Handle collections (arrays, lists, etc.)
        if (IsCollectionType(actualType, out var elementType))
        {
            var itemsSchema = elementType != null
                ? GeneratePropertySchema(elementType)
                : new Dictionary<string, object> { ["type"] = "string" };

            return new Dictionary<string, object>
            {
                ["type"] = "array",
                ["items"] = itemsSchema
            };
        }

        // Handle complex objects (including records)
        var objectSchema = GenerateObjectSchema(actualType);
        if (isNullable)
            objectSchema["nullable"] = true;
        return objectSchema;
    }

    private static bool IsCollectionType(Type type, out Type? elementType)
    {
        elementType = null;

        // String is not a collection
        if (type == typeof(string))
            return false;

        // Arrays
        if (type.IsArray)
        {
            elementType = type.GetElementType();
            return true;
        }

        // Generic collections
        if (type.IsGenericType)
        {
            var genericTypeDef = type.GetGenericTypeDefinition();

            // List<T>, IList<T>, ICollection<T>, IEnumerable<T>, etc.
            if (genericTypeDef == typeof(List<>) ||
                genericTypeDef == typeof(IList<>) ||
                genericTypeDef == typeof(ICollection<>) ||
                genericTypeDef == typeof(IEnumerable<>) ||
                genericTypeDef == typeof(IReadOnlyList<>) ||
                genericTypeDef == typeof(IReadOnlyCollection<>) ||
                genericTypeDef == typeof(HashSet<>) ||
                genericTypeDef == typeof(ISet<>) ||
                genericTypeDef == typeof(ArraySegment<>))
            {
                elementType = type.GetGenericArguments()[0];
                return true;
            }
        }

        // Non-generic collections
        if (typeof(ICollection).IsAssignableFrom(type) ||
            typeof(IList).IsAssignableFrom(type) ||
            typeof(IEnumerable).IsAssignableFrom(type))
        {
            elementType = typeof(object);
            return true;
        }

        return false;
    }

    private static bool ShouldIgnore(MemberInfo member)
    {
        return member.GetCustomAttribute<JsonIgnoreAttribute>() != null;
    }

    private static string GetJsonPropertyName(PropertyInfo prop, out bool isRequired)
    {
        var attr = prop.GetCustomAttribute<JsonPropertyNameAttribute>();
        var name = attr?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(prop.Name);

        // A property is required if it's a value type (non-nullable) and not explicitly optional
        isRequired = !IsNullableType(prop.PropertyType) &&
                     prop.GetCustomAttribute<JsonRequiredAttribute>() == null;

        // JsonRequiredAttribute makes it explicitly required
        if (prop.GetCustomAttribute<JsonRequiredAttribute>() != null)
            isRequired = true;

        return name;
    }

    private static string GetJsonFieldName(FieldInfo field, out bool isRequired)
    {
        var attr = field.GetCustomAttribute<JsonPropertyNameAttribute>();
        var name = attr?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(field.Name);

        isRequired = !IsNullableType(field.FieldType) &&
                     field.GetCustomAttribute<JsonRequiredAttribute>() == null;

        if (field.GetCustomAttribute<JsonRequiredAttribute>() != null)
            isRequired = true;

        return name;
    }

    private static string GetJsonEnumValue(Type enumType, string name)
    {
        var member = enumType.GetMember(name).FirstOrDefault();
        var attr = member?.GetCustomAttribute<JsonPropertyNameAttribute>();
        return attr?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(name);
    }

    private static bool IsNullableType(Type type)
    {
        if (!type.IsValueType)
            return true; // Reference types are nullable

        return Nullable.GetUnderlyingType(type) != null;
    }
}
