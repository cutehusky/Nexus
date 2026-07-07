using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;
using Nexus.Core.LLM;

namespace Nexus.Core.Tools.ExternalTool;

/// <summary>
/// Parameters for executing an external tool script.
/// </summary>
public sealed record ExternalToolParams : IToolParameter
{
    /// <summary>
    /// The runtime to use: "node" for Node.js or "py" for Python.
    /// </summary>
    [ToolParameter("The script runtime: 'node' for Node.js or 'py' for Python.")]
    public string Runtime { get; init; } = "node";

    /// <summary>
    /// Absolute or relative path to the script file, or inline script content
    /// when <see cref="UseInlineScript"/> is true.
    /// </summary>
    [ToolParameter("Absolute or relative path to the script file. Used when useInlineScript is false.")]
    public string? ScriptPath { get; init; }

    /// <summary>
    /// Inline script content to execute. Used when <see cref="UseInlineScript"/> is true.
    /// The script is written to a temporary file before execution.
    /// </summary>
    [ToolParameter("Inline script content to execute when useInlineScript is true.")]
    public string? ScriptContent { get; init; }

    /// <summary>
    /// Whether to treat <see cref="ScriptContent"/> as inline script content
    /// instead of using <see cref="ScriptPath"/>.
    /// </summary>
    [ToolParameter("If true, scriptContent is treated as inline script; otherwise scriptPath is used.")]
    public bool UseInlineScript { get; init; }

    /// <summary>
    /// JSON-serialized input arguments passed to the script via stdin.
    /// </summary>
    [ToolParameter("JSON-serialized input arguments passed to the script via stdin.")]
    public string Input { get; init; } = "{}";

    /// <summary>
    /// Timeout in seconds for script execution (default: 30).
    /// </summary>
    [ToolParameter("Timeout in seconds for script execution (default: 30).")]
    public int TimeoutSeconds { get; init; } = 30;
}

/// <summary>
/// A tool that executes user-defined scripts using Node.js or Python.
/// Supports both file-based scripts and inline script content.
/// The script receives input via stdin (JSON) and should output results via stdout (JSON).
/// </summary>
/// <remarks>
/// This tool is designed to be registered within an <see cref="ExternalToolCollection"/>
/// which provides a managed environment for user-created external tools.
///
/// Scripts follow a simple protocol:
/// <list type="bullet">
///   <item>Input is passed via stdin as a JSON string.</item>
///   <item>The script should output its result to stdout as a JSON object with at least a "content" field.</item>
///   <item>Errors should be written to stderr.</item>
///   <item>The script should exit with code 0 on success, non-zero on failure.</item>
/// </list>
/// </remarks>
public sealed class ExternalToolTool : ToolBase<ExternalToolParams>
{
    private static readonly string[] SupportedRuntimes = ["node", "py"];

    /// <summary>
    /// Initializes a new instance with custom name and description.
    /// </summary>
    /// <param name="name">The tool name (will be validated for bracket characters by the collection).</param>
    /// <param name="description">Description of what this external tool does.</param>
    public ExternalToolTool(string name, string description)
    {
        ToolName = name;
        ToolDescription = description;
    }

    /// <summary>
    /// Default constructor for <see cref="ToolBase{T}"/> infrastructure.
    /// Uses a generic name and description.
    /// </summary>
    public ExternalToolTool()
    {
        ToolName = "external_tool";
        ToolDescription = "Executes a user-defined script (Node.js or Python) and returns the result.";
    }

    private string ToolName { get; }
    private string ToolDescription { get; }

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => ToolDescription;

    /// <inheritdoc />
    public override async Task<ToolResult> ExecuteAsync(
        ExternalToolParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        // ── Validate runtime ──
        var runtime = parameters.Runtime?.Trim().ToLowerInvariant() ?? "node";
        if (runtime != "node" && runtime != "py")
        {
            return ToolResult.FromError(
                $"Unsupported runtime '{parameters.Runtime}'. Supported runtimes: {string.Join(", ", SupportedRuntimes)}");
        }

        // ── Resolve script source ──
        string scriptPath;
        bool isTempFile = false;

        if (parameters.UseInlineScript && !string.IsNullOrWhiteSpace(parameters.ScriptContent))
        {
            // Write inline script to a temporary file
            var extension = runtime == "node" ? ".js" : ".py";
            scriptPath = Path.GetTempFileName() + extension;
            try
            {
                await File.WriteAllTextAsync(scriptPath, parameters.ScriptContent, cancellationToken);
            }
            catch (Exception ex)
            {
                return ToolResult.FromError($"Failed to write temporary script: {ex.Message}");
            }
            isTempFile = true;
        }
        else if (!string.IsNullOrWhiteSpace(parameters.ScriptPath))
        {
            scriptPath = parameters.ScriptPath;
        }
        else
        {
            return ToolResult.FromError("Either scriptPath or scriptContent must be provided.");
        }

        try
        {
            // ── Prepare command ──
            var command = runtime == "node" ? "node" : "python";
            var args = $"\"{scriptPath}\"";

            var psi = new ProcessStartInfo
            {
                FileName = command,
                Arguments = args,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardInputEncoding = Encoding.UTF8,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            var process = new Process { StartInfo = psi };

            var outputBuilder = new StringBuilder();
            var errorBuilder = new StringBuilder();

            using (cancellationToken.Register(() => { try { process.Kill(); } catch { } }))
            {
                process.Start();

                // Write input to stdin
                await process.StandardInput.WriteAsync(parameters.Input);
                await process.StandardInput.FlushAsync();
                process.StandardInput.Close();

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
                    $"Script exited with code {process.ExitCode}.\nStdout: {stdout}\nStderr: {stderr}");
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
        finally
        {
            // Clean up temporary file
            if (isTempFile && File.Exists(scriptPath))
            {
                try { File.Delete(scriptPath); } catch { }
            }
        }
    }
}
