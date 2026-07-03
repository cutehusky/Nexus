using System.Collections.Generic;

namespace Nexus.Core.Tools;

/// <summary>
/// Static helper for building JSON Schema parameter dictionaries without reflection.
/// Used by <see cref="IManualToolParameter.BuildSchema"/> implementations and
/// also available for any code that needs to construct tool parameter schemas.
/// </summary>
public static class ToolSchema
{
    /// <summary>
    /// Creates an object schema dictionary with the specified properties.
    /// </summary>
    /// <param name="properties">The property entries to include in the object.</param>
    /// <returns>A dictionary representing an object parameter schema.</returns>
    public static Dictionary<string, object> Object(params Dictionary<string, object>[] properties)
    {
        var propsDict = new Dictionary<string, object>();
        var required = new List<string>();

        foreach (var prop in properties)
        {
            if (prop == null) continue;

            var name = prop.GetValueOrDefault("__name") as string;
            var isRequired = prop.GetValueOrDefault("__required") is true;

            if (name != null)
            {
                var schema = new Dictionary<string, object>(prop);
                schema.Remove("__name");
                schema.Remove("__required");
                propsDict[name] = schema;

                if (isRequired)
                    required.Add(name);
            }
        }

        var result = new Dictionary<string, object>
        {
            ["type"] = "object",
            ["properties"] = propsDict
        };

        if (required.Count > 0)
            result["required"] = required;

        return result;
    }

    /// <summary>
    /// Creates a string property schema entry.
    /// </summary>
    /// <param name="name">The property name (camelCase).</param>
    /// <param name="description">Description of the property for the LLM.</param>
    /// <param name="required">Whether the property is required.</param>
    /// <param name="enumValues">Optional enum values for the property.</param>
    /// <returns>A dictionary entry for use with <see cref="Object"/>.</returns>
    public static Dictionary<string, object> StringProp(string name, string description, bool required = true, string[]? enumValues = null)
    {
        var prop = new Dictionary<string, object>
        {
            ["__name"] = name,
            ["__required"] = required,
            ["type"] = "string",
            ["description"] = description
        };

        if (enumValues is { Length: > 0 })
            prop["enum"] = enumValues;

        return prop;
    }

    /// <summary>
    /// Creates an integer property schema entry.
    /// </summary>
    public static Dictionary<string, object> IntegerProp(string name, string description, bool required = true)
    {
        return new Dictionary<string, object>
        {
            ["__name"] = name,
            ["__required"] = required,
            ["type"] = "integer",
            ["description"] = description
        };
    }

    /// <summary>
    /// Creates a number (float/double) property schema entry.
    /// </summary>
    public static Dictionary<string, object> NumberProp(string name, string description, bool required = true)
    {
        return new Dictionary<string, object>
        {
            ["__name"] = name,
            ["__required"] = required,
            ["type"] = "number",
            ["description"] = description
        };
    }

    /// <summary>
    /// Creates a boolean property schema entry.
    /// </summary>
    public static Dictionary<string, object> BooleanProp(string name, string description, bool required = true)
    {
        return new Dictionary<string, object>
        {
            ["__name"] = name,
            ["__required"] = required,
            ["type"] = "boolean",
            ["description"] = description
        };
    }

    /// <summary>
    /// Creates an enum (string with restricted values) property schema entry.
    /// </summary>
    public static Dictionary<string, object> EnumProp(string name, string description, string[] values, bool required = true)
    {
        return StringProp(name, description, required, values);
    }

    /// <summary>
    /// Creates a nested object property schema entry.
    /// The <paramref name="properties"/> are the child property entries
    /// that will be wrapped in an object schema.
    /// </summary>
    /// <param name="name">The property name (camelCase).</param>
    /// <param name="description">Description of the nested object for the LLM.</param>
    /// <param name="required">Whether the property is required.</param>
    /// <param name="properties">The child property entries.</param>
    /// <returns>A dictionary entry for use with <see cref="Object"/>.</returns>
    public static Dictionary<string, object> ObjectProp(string name, string description, bool required = true, params Dictionary<string, object>[] properties)
    {
        var propsDict = new Dictionary<string, object>();
        var requiredChildren = new List<string>();

        foreach (var prop in properties)
        {
            if (prop == null) continue;

            var childName = prop.GetValueOrDefault("__name") as string;
            var isChildRequired = prop.GetValueOrDefault("__required") is true;

            if (childName != null)
            {
                var schema = new Dictionary<string, object>(prop);
                schema.Remove("__name");
                schema.Remove("__required");
                propsDict[childName] = schema;

                if (isChildRequired)
                    requiredChildren.Add(childName);
            }
        }

        var result = new Dictionary<string, object>
        {
            ["__name"] = name,
            ["__required"] = required,
            ["type"] = "object",
            ["description"] = description,
            ["properties"] = propsDict
        };

        if (requiredChildren.Count > 0)
            result["required"] = requiredChildren;

        return result;
    }

    /// <summary>
    /// Creates an array property schema entry.
    /// </summary>
    /// <param name="name">The property name (camelCase).</param>
    /// <param name="description">Description of the array for the LLM.</param>
    /// <param name="itemsType">The JSON Schema type of array items (e.g., "string", "integer", "object").</param>
    /// <param name="required">Whether the property is required.</param>
    /// <param name="itemsSchema">Optional items schema dictionary for complex item types.</param>
    /// <returns>A dictionary entry for use with <see cref="Object"/>.</returns>
    public static Dictionary<string, object> ArrayProp(string name, string description, string itemsType = "string", bool required = false, Dictionary<string, object>? itemsSchema = null)
    {
        var prop = new Dictionary<string, object>
        {
            ["__name"] = name,
            ["__required"] = required,
            ["type"] = "array",
            ["description"] = description
        };

        if (itemsSchema != null)
        {
            prop["items"] = itemsSchema;
        }
        else
        {
            prop["items"] = new Dictionary<string, object>
            {
                ["type"] = itemsType
            };
        }

        return prop;
    }
}
