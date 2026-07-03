using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Nexus.Core.LLM;

namespace Nexus.Core.Tools;

/// <summary>
/// A thread-safe registry of tools that can be invoked by an agent.
/// Supports registration, unregistration, lookup, and bulk conversion to LLM tool definitions.
/// </summary>
public class ToolCollection : IEnumerable<ITool>
{
    private readonly ConcurrentDictionary<string, ITool> _tools = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Registers a tool in the collection.
    /// </summary>
    /// <param name="tool">The tool to register.</param>
    /// <returns>true if the tool was added; false if a tool with the same name already exists.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="tool"/> is null.</exception>
    public bool Register(ITool tool)
    {
        if (tool == null) throw new ArgumentNullException(nameof(tool));
        return _tools.TryAdd(tool.Name, tool);
    }

    /// <summary>
    /// Unregisters a tool by name.
    /// </summary>
    /// <param name="name">The name of the tool to unregister.</param>
    /// <returns>true if the tool was found and removed; otherwise, false.</returns>
    public bool Unregister(string name)
    {
        return _tools.TryRemove(name, out _);
    }

    /// <summary>
    /// Gets a registered tool by name.
    /// </summary>
    /// <param name="name">The name of the tool to retrieve.</param>
    /// <returns>The tool if found; otherwise, null.</returns>
    public ITool? Get(string name)
    {
        _tools.TryGetValue(name, out var tool);
        return tool;
    }

    /// <summary>
    /// Checks whether a tool with the given name is registered.
    /// </summary>
    public bool Contains(string name) => _tools.ContainsKey(name);

    /// <summary>
    /// Gets the number of registered tools.
    /// </summary>
    public int Count => _tools.Count;

    /// <summary>
    /// Converts all registered tools to their LLM tool definitions.
    /// Used to provide the LLM with available tool schemas.
    /// </summary>
    /// <returns>A read-only list of <see cref="LlmToolDefinition"/> instances.</returns>
    public IReadOnlyList<LlmToolDefinition> ToToolDefinitions()
    {
        var definitions = new List<LlmToolDefinition>(_tools.Count);
        foreach (var tool in _tools.Values)
        {
            definitions.Add(tool.ToToolDefinition());
        }
        return definitions;
    }

    /// <summary>
    /// Returns an enumerator that iterates through the registered tools.
    /// </summary>
    public IEnumerator<ITool> GetEnumerator() => _tools.Values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
