using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nexus.Core.Tools.DynamicTool;

/// <summary>
/// A <see cref="ToolCollection"/> that discovers dynamic tools from user-specified folder(s).
/// Each dynamic tool consists of a script file (.js or .py) and a matching .md file with
/// the same base name providing the tool description for the LLM.
///
/// Supports two tool locations:
/// <list type="bullet">
///   <item><b>Main tools folder</b> (<see cref="ToolsFolderPath"/>) — User-managed scripts placed manually.</item>
///   <item><b>Agent tools folder</b> (<see cref="AgentToolsFolderPath"/>) — Optional temp folder for agent-created tools.
///        When set, cleaned on initialization. When null, agent-created tools go to the main folder.</item>
/// </list>
///
/// Exposes management tools to the agent:
/// <list type="bullet">
///   <item><c>list_dynamic_tools</c> — Lists all available dynamic tools with their descriptions.</item>
///   <item><c>run_dynamic_tool</c> — Executes a specific dynamic tool by name, passing input via command-line arguments.</item>
///   <item><c>create_dynamic_tool</c> — (Optional) Creates a new tool script + .md description file.
///        Only registered when <see cref="AllowAgentCreateTool"/> is true.</item>
/// </list>
/// </summary>
public class DynamicToolCollection : ToolCollection
{
    private string _toolsFolderPath;
    private DynamicToolDiscovery? _cachedDiscovery;

    /// <summary>
    /// Initializes a new <see cref="DynamicToolCollection"/> with the specified main folder path
    /// and an optional agent tools folder.
    /// </summary>
    /// <param name="toolsFolderPath">
    /// Path to the main folder containing .js/.py scripts and their matching .md description files.
    /// </param>
    /// <param name="allowAgentCreateTool">
    /// Whether the agent is allowed to create new dynamic tools via the <c>create_dynamic_tool</c> tool.
    /// When true, <paramref name="agentToolsFolderPath"/> must be provided.
    /// </param>
    /// <param name="agentToolsFolderPath">
    /// Path to a separate folder for agent-created tools. Required when <paramref name="allowAgentCreateTool"/>
    /// is true. Tools in this folder are scanned like user tools but marked as agent-created in discovery.
    /// </param>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="allowAgentCreateTool"/> is true but <paramref name="agentToolsFolderPath"/> is null.
    /// </exception>
    public DynamicToolCollection(
        string toolsFolderPath,
        bool allowAgentCreateTool = false,
        string? agentToolsFolderPath = null)
    {
        if (allowAgentCreateTool && string.IsNullOrWhiteSpace(agentToolsFolderPath))
        {
            throw new ArgumentException(
                "agentToolsFolderPath must be provided when allowAgentCreateTool is true. " +
                "Agent-created tools require a dedicated folder separate from the main tools folder.",
                nameof(agentToolsFolderPath));
        }

        _toolsFolderPath = toolsFolderPath;
        
        AllowAgentCreateTool = allowAgentCreateTool;
        AgentToolsFolderPath = agentToolsFolderPath;
        InitializeAgentToolsFolder();
        
        // Ensure the agent tools folder exists
        if (AgentToolsFolderPath != null)
        {
            try { Directory.CreateDirectory(AgentToolsFolderPath); }
            catch { /* best effort */ }
        }

        // Register management tools
        Register(new ListDynamicToolsTool(this));
        Register(new RunDynamicToolTool(this));

        if (allowAgentCreateTool)
        {
            Register(new CreateDynamicToolTool(this));
        }
    }

    /// <summary>
    /// Whether the agent is allowed to create new dynamic tools.
    /// </summary>
    public bool AllowAgentCreateTool { get; private init; }

    /// <summary>
    /// The main folder path where user-managed dynamic tool scripts and descriptions are stored.
    /// </summary>
    public string ToolsFolderPath
    {
        get => _toolsFolderPath;
        set
        {
            _toolsFolderPath = value;
            _cachedDiscovery = null;
        }
    }

    public string? AgentToolsFolderPath { get; private init; }

    /// <summary>
    /// Ensures the agent tools folder exists. Tools in this folder are marked
    /// as agent-created during discovery but are NOT cleaned on initialization —
    /// they persist and are scanned like user tools.
    /// </summary>
    private void InitializeAgentToolsFolder()
    {
        if (AgentToolsFolderPath == null)
            return;
        Directory.CreateDirectory(AgentToolsFolderPath);
    }

    /// <summary>
    /// Discovers available dynamic tools from the configured folder(s).
    /// Scans both the main folder and the agent tools folder (if different).
    /// </summary>
    public DynamicToolDiscovery DiscoverTools()
    {
        if (_cachedDiscovery != null)
            return _cachedDiscovery;

        var allTools = new List<DynamicToolInfo>();
        var errors = new List<string>();

        // Scan main folder
        if (Directory.Exists(_toolsFolderPath))
        {
            allTools.AddRange(ScanFolder(_toolsFolderPath, isAgentCreated: false));
        }
        else
        {
            errors.Add($"Main dynamic tools folder not found: {_toolsFolderPath}");
        }

        // Scan agent tools folder (if separate from main)
        if (AgentToolsFolderPath != null && AgentToolsFolderPath != _toolsFolderPath)
        {
            if (Directory.Exists(AgentToolsFolderPath))
            {
                var agentTools = ScanFolder(AgentToolsFolderPath, isAgentCreated: true);
                MergeTools(allTools, agentTools);
            }
        }

        allTools = allTools.OrderBy(t => t.Name).ToList();

        _cachedDiscovery = new DynamicToolDiscovery(
            allTools.AsReadOnly(),
            errors.Count > 0 ? string.Join("; ", errors) : null);
        return _cachedDiscovery;
    }

    /// <summary>
    /// Merges source tools into target, with source overriding same-named entries.
    /// </summary>
    private static void MergeTools(List<DynamicToolInfo> target, IEnumerable<DynamicToolInfo> source)
    {
        foreach (var tool in source)
        {
            var existingIndex = target.FindIndex(t =>
                t.Name.Equals(tool.Name, StringComparison.OrdinalIgnoreCase));
            if (existingIndex >= 0)
                target[existingIndex] = tool;
            else
                target.Add(tool);
        }
    }

    /// <summary>
    /// Scans a single folder for .js/.py scripts with matching .md description files.
    /// </summary>
    private static List<DynamicToolInfo> ScanFolder(string folderPath, bool isAgentCreated)
    {
        return Directory
            .GetFiles(folderPath)
            .Where(file =>
            {
                var ext = Path.GetExtension(file).ToLowerInvariant();
                return ext is ".js" or ".py";
            })
            .Select(scriptFile =>
            {
                var baseName = Path.GetFileNameWithoutExtension(scriptFile);
                var ext = Path.GetExtension(scriptFile).ToLowerInvariant();
                var scriptFolder = Path.GetDirectoryName(scriptFile)!;
                var mdFile = Path.Combine(scriptFolder, baseName + ".md");
                var description = File.Exists(mdFile)
                    ? File.ReadAllText(mdFile)
                    : $"Dynamic tool '{baseName}' ({ext} script).";
                var runtime = ext == ".js" ? "node" : "py";
                return new DynamicToolInfo(
                    baseName, description, runtime, scriptFile,
                    isAgentCreated);
            })
            .ToList();
    }

    /// <summary>
    /// Finds a specific dynamic tool by name.
    /// </summary>
    public DynamicToolInfo? FindTool(string toolName)
    {
        var discovery = DiscoverTools();
        return discovery.Tools.FirstOrDefault(t =>
            t.Name.Equals(toolName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Invalidates the cached tool discovery.
    /// </summary>
    public void Refresh()
    {
        _cachedDiscovery = null;
    }
}

/// <summary>
/// Describes a single discovered dynamic tool.
/// </summary>
/// <param name="Name">The tool name (base filename without extension).</param>
/// <param name="Description">The full content of the matching .md file.</param>
/// <param name="Runtime">Script runtime: "node" or "py".</param>
/// <param name="ScriptPath">Full path to the script file on disk.</param>
/// <param name="IsAgentCreated">Whether this tool was created by the agent.</param>
public sealed record DynamicToolInfo(
    string Name,
    string Description,
    string Runtime,
    string ScriptPath,
    bool IsAgentCreated
);

/// <summary>
/// Contains the result of scanning the dynamic tools folder(s).
/// </summary>
public sealed record DynamicToolDiscovery(
    IReadOnlyList<DynamicToolInfo> Tools,
    string? Error
);
