using Nexus.Core.Tools.BuiltIn;

namespace Nexus.Core.Tools;

/// <summary>
/// Provides a convenient way to register all built-in tools into a <see cref="ToolCollection"/>.
/// Each tool is defined in its own file under the <c>BuiltIn/</c> directory.
/// </summary>
public static class BuiltInTools
{
    /// <summary>
    /// Registers all built-in tools into the given <paramref name="collection"/>.
    /// Skips tools that are already registered (no duplicates).
    /// </summary>
    /// <param name="collection">The tool collection to register into.</param>
    /// <returns>The same collection for chaining.</returns>
    public static ToolCollection RegisterAll(ToolCollection collection)
    {
        // ── Information retrieval ──
        collection.Register(new WebSearchTool());
        collection.Register(new WebFetchTool());
        collection.Register(new RagSearchTool());

        // ── Memory & persistence ──
        collection.Register(new MemorySearchTool());
        collection.Register(new MemoryStoreTool());

        // ── File system operations ──
        collection.Register(new FileReadTool());
        collection.Register(new FileWriteTool());

        // ── Skill execution ──
        collection.Register(new SkillExecuteTool());

        // ── Utility tools ──
        collection.Register(new CalculateTool());
        collection.Register(new DateTimeTool());

        // ── User interaction (interrupt-based) ──
        collection.Register(new AskUserTool());
        collection.Register(new SelectOptionTool());
        collection.Register(new UserConfirmTool());

        return collection;
    }

    /// <summary>
    /// Creates a new <see cref="ToolCollection"/> pre-populated with all built-in tools.
    /// </summary>
    public static ToolCollection CreateCollection()
    {
        var collection = new ToolCollection();
        RegisterAll(collection);
        return collection;
    }
}
