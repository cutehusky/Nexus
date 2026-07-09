using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the execute_command tool.
/// The LLM specifies a shell command and optional working directory.
/// </summary>
public sealed record CommandExecuteParams : IToolParameter
{
    /// <summary>
    /// The shell command to execute.
    /// </summary>
    [ToolParameter("The shell command to execute. Use appropriate shell syntax for the target OS (cmd for Windows, bash for Linux/Mac).")]
    public string Command { get; init; } = string.Empty;

    /// <summary>
    /// Optional working directory for the command.
    /// </summary>
    [ToolParameter("Optional working directory for the command. If not specified, uses the workspace root.")]
    public string? WorkingDirectory { get; init; }

    /// <summary>
    /// Timeout in seconds for the command execution.
    /// </summary>
    [ToolParameter("Timeout in seconds for the command execution (default: 30, max: 300). Use for long-running commands.")]
    public int TimeoutSeconds { get; init; } = 30;
}

/// <summary>
/// Executes a shell command on the local system and returns the output.
/// Useful for running build commands, git operations, scripts, tests,
/// or any CLI tool the agent needs to invoke.
/// Captures both standard output and standard error.
/// Includes configurable timeout to prevent hung processes.
/// </summary>
public sealed class CommandExecuteTool : ToolBase<CommandExecuteParams>
{
    public override string Name => "execute_command";
    public override string Description =>
        "Execute a shell command on the local system and return the output. " +
        "Use this to run build commands, git operations, scripts, tests, " +
        "package installations, or any CLI tool. " +
        "Captures both standard output and standard error. " +
        "Includes a configurable timeout. " +
        "For interactive or long-running commands, consider running them in a background terminal.";

    public override Task<ToolResult> ExecuteAsync(
        CommandExecuteParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Command))
                return Task.FromResult(ToolResult.FromError("Command is required. Please provide a shell command to execute."));

            var timeout = Math.Clamp(parameters.TimeoutSeconds, 1, 300);

            var startInfo = new ProcessStartInfo
            {
                FileName = GetShell(),
                Arguments = GetShellArguments(parameters.Command),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            if (!string.IsNullOrWhiteSpace(parameters.WorkingDirectory))
                startInfo.WorkingDirectory = parameters.WorkingDirectory;

            using var process = new Process { StartInfo = startInfo };
            var outputBuilder = new StringBuilder();
            var errorBuilder = new StringBuilder();

            process.Start();

            // Read output asynchronously
            var outputTask = Task.Run(() =>
            {
                char[] buffer = new char[4096];
                int len;
                while ((len = process.StandardOutput.Read(buffer, 0, buffer.Length)) > 0)
                    outputBuilder.Append(buffer, 0, len);
            }, cancellationToken);

            var errorTask = Task.Run(() =>
            {
                char[] buffer = new char[4096];
                int len;
                while ((len = process.StandardError.Read(buffer, 0, buffer.Length)) > 0)
                    errorBuilder.Append(buffer, 0, len);
            }, cancellationToken);

            // Wait for process with timeout
            var completed = process.WaitForExit(timeout * 1000);

            if (!completed)
            {
                try
                {
                    process.Kill();
                }
                catch
                {
                    // Best-effort kill
                }

                return Task.FromResult(ToolResult.FromError(
                    $"Command timed out after {timeout} seconds and was terminated.\n" +
                    $"Partial output:\n{outputBuilder}"));
            }

            // Wait for async readers to finish
            Task.WhenAll(outputTask, errorTask).Wait(5000);

            var exitCode = process.ExitCode;
            var output = outputBuilder.ToString().TrimEnd();
            var error = errorBuilder.ToString().TrimEnd();

            var result = new StringBuilder();
            result.AppendLine($"Command: {parameters.Command}");
            if (!string.IsNullOrWhiteSpace(parameters.WorkingDirectory))
                result.AppendLine($"Directory: {parameters.WorkingDirectory}");
            result.AppendLine($"Exit code: {exitCode}");
            result.AppendLine();

            if (!string.IsNullOrEmpty(output))
            {
                result.AppendLine("─── Output ───");
                result.AppendLine(output);
            }

            if (!string.IsNullOrEmpty(error))
            {
                result.AppendLine("─── Error ───");
                result.AppendLine(error);
            }

            if (exitCode == 0)
                return Task.FromResult(ToolResult.FromSuccess(result.ToString()));
            else
                return Task.FromResult(ToolResult.FromSuccess(
                    $"{result}\n(Command completed with non-zero exit code: {exitCode})"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Failed to execute command: {ex.Message}"));
        }
    }

    private static string GetShell()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return "cmd.exe";
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            return "/bin/bash";
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return "/bin/zsh";
        return "/bin/sh";
    }

    private static string GetShellArguments(string command)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return $"/c \"{command.Replace("\"", "\\\"")}\"";
        return $"-c \"{command.Replace("\"", "\\\"")}\"";
    }
}
