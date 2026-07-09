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
    public static void RegisterAll(ToolCollection collection)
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
        collection.Register(new FileListTool());
        collection.Register(new FileFindTool());
        collection.Register(new FileSearchTool());
        collection.Register(new FileEditTool());
        collection.Register(new FileApplyDiffTool());
        collection.Register(new FileInsertTool());
        collection.Register(new FileDeleteLinesTool());
        collection.Register(new FileDeleteTool());
        collection.Register(new FileRenameTool());
        collection.Register(new FileCopyTool());
        collection.Register(new DirectoryCreateTool());

        // ── Command execution ──
        collection.Register(new CommandExecuteTool());

        // ── Utility tools ──
        collection.Register(new CalculateTool());

        // ── User interaction (interrupt-based) ──
        collection.Register(new AskUserTool());
        collection.Register(new SelectOptionTool());
        collection.Register(new UserConfirmTool());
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
