using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.DynamicTool;

/// <summary>
/// Parameters for executing a dynamic tool by name.
/// </summary>
public sealed record RunDynamicToolParams : IToolParameter
{
    /// <summary>
    /// Name of the dynamic tool to execute (matches the base filename of the script).
    /// </summary>
    [ToolParameter("Name of the dynamic tool to execute. Use list_dynamic_tools to see available tools.")]
    public string ToolName { get; init; } = string.Empty;

    /// <summary>
    /// Command-line arguments to pass to the script.
    /// </summary>
    [ToolParameter("Command-line arguments to pass to the script. These are passed as arguments to the Node.js or Python script.")]
    public string? Args { get; init; }

    /// <summary>
    /// Timeout in seconds for script execution (default: 30).
    /// </summary>
    [ToolParameter("Timeout in seconds for script execution (default: 30).")]
    public int TimeoutSeconds { get; init; } = 30;
}

/// <summary>
/// Executes a specific dynamic tool discovered from the configured folder.
/// The script is run via cmd.exe with input passed as command-line arguments.
/// </summary>
public sealed class RunDynamicToolTool : ToolBase<RunDynamicToolParams>
{
    private readonly DynamicToolCollection _collection;

    /// <summary>
    /// Initializes the tool with the parent collection.
    /// </summary>
    public RunDynamicToolTool(DynamicToolCollection collection)
    {
        _collection = collection;
    }

    /// <inheritdoc />
    public override string Name => "run_dynamic_tool";

    /// <inheritdoc />
    public override string Description =>
        "Executes a dynamic tool by name. The tool's script (.js or .py) is run via cmd.exe " +
        "with the provided arguments passed on the command line. " +
        "Use list_dynamic_tools first to see available tools and their descriptions.";

    /// <inheritdoc />
    public override async Task<ToolResult> ExecuteAsync(
        RunDynamicToolParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        // ── Validate tool name ──
        if (string.IsNullOrWhiteSpace(parameters.ToolName))
        {
            return ToolResult.FromError("Tool name is required. Use list_dynamic_tools to see available tools.");
        }

        // ── Find the tool ──
        var toolInfo = _collection.FindTool(parameters.ToolName);
        if (toolInfo == null)
        {
            return ToolResult.FromError(
                $"Dynamic tool '{parameters.ToolName}' not found. " +
                "Use list_dynamic_tools to see available tools.");
        }

        // ── Validate runtime ──
        var runtime = toolInfo.Runtime;
        if (runtime != "node" && runtime != "py")
        {
            return ToolResult.FromError(
                $"Unsupported runtime '{runtime}' for tool '{parameters.ToolName}'. " +
                "Supported runtimes: node, py");
        }

        // ── Verify script file exists ──
        if (!File.Exists(toolInfo.ScriptPath))
        {
            return ToolResult.FromError(
                $"Script file for tool '{parameters.ToolName}' not found at '{toolInfo.ScriptPath}'. " +
                "The file may have been deleted or moved.");
        }

        var runtimeExe = runtime == "node" ? "node" : "python";

        try
        {
            // ── Build command: cmd.exe /c node "script.js" [args] ──
            var cmdArgs = $"\"{toolInfo.ScriptPath}\"";
            if (!string.IsNullOrWhiteSpace(parameters.Args))
            {
                cmdArgs += " " + parameters.Args;
            }

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c {runtimeExe} {cmdArgs}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            var process = new Process { StartInfo = psi };

            var outputBuilder = new StringBuilder();
            var errorBuilder = new StringBuilder();

            await using (cancellationToken.Register(() => { try { process.Kill(); } catch { /* ignored */ } }))
            {
                process.Start();

                // Read stdout and stderr concurrently
                var readTask = Task.Run(async () =>
                {
                    var stdoutTask = process.StandardOutput.ReadToEndAsync();
                    var stderrTask = process.StandardError.ReadToEndAsync();
                    await Task.WhenAll(stdoutTask, stderrTask);

                    outputBuilder.Append(stdoutTask.Result);
                    errorBuilder.Append(stderrTask.Result);
                }, cancellationToken);

                // Wait for process with timeout
                var timeout = TimeSpan.FromSeconds(Math.Max(1, parameters.TimeoutSeconds));
                var exited = process.WaitForExit((int)timeout.TotalMilliseconds);

                if (!exited)
                {
                    try { process.Kill(); } catch { }
                    return ToolResult.FromError(
                        $"Script execution timed out after {parameters.TimeoutSeconds} seconds.");
                }

                await readTask;
            }

            var stdout = outputBuilder.ToString();
            var stderr = errorBuilder.ToString();

            if (process.ExitCode != 0)
            {
                return ToolResult.FromError(
                    $"Script '{parameters.ToolName}' exited with code {process.ExitCode}.\n" +
                    $"Stdout: {stdout}\nStderr: {stderr}");
            }

            // Return stdout as the result, including any stderr as a warning
            var result = stdout;
            if (!string.IsNullOrWhiteSpace(stderr))
            {
                result = $"{stdout}\n[stderr]: {stderr}";
            }

            return ToolResult.FromSuccess(result);
        }
        catch (OperationCanceledException)
        {
            return ToolResult.FromError("Script execution was cancelled.");
        }
        catch (Exception ex)
        {
            return ToolResult.FromError($"Script execution failed: {ex.Message}");
        }
    }
}
