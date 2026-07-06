using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nexus.Core.Tools.Mcp;

/// <summary>
/// JSON-RPC message used in the MCP protocol.
/// </summary>
internal sealed record JsonRpcMessage
{
    public string Jsonrpc { get; init; } = "2.0";
    public int? Id { get; init; }
    public string? Method { get; init; }
    public JsonElement? Params { get; init; }
    public JsonElement? Result { get; init; }
    public JsonRpcError? Error { get; init; }
}

internal sealed record JsonRpcError
{
    public int Code { get; init; }
    public string? Message { get; init; }
}

/// <summary>
/// Represents a transport connection to an MCP server.
/// Supports both stdio (local process) and SSE (remote HTTP) transports.
/// </summary>
public sealed class McpTransport : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly McpServerConfig _config;
    private readonly HttpClient _httpClient;
    private Process? _process;
    private StreamWriter? _stdinWriter;
    private StreamReader? _stdoutReader;
    private int _nextId = 1;
    private bool _disposed;

    private readonly Dictionary<int, TaskCompletionSource<string>> _pendingRequests = new();

    private McpTransport(McpServerConfig config, HttpClient? httpClient = null)
    {
        _config = config;
        _httpClient = httpClient ?? new HttpClient();
    }

    /// <summary>
    /// Creates and connects an MCP transport for the given server configuration.
    /// </summary>
    public static async Task<McpTransport> ConnectAsync(McpServerConfig config, CancellationToken ct = default)
    {
        var transport = new McpTransport(config);

        if (config.IsStdio)
        {
            await transport.ConnectStdioAsync(ct);
        }
        else if (config.IsSse)
        {
            await transport.ConnectSseAsync(ct);
        }
        else
        {
            throw new InvalidOperationException("MCP server config must specify either Command (stdio) or Url (SSE).");
        }

        await transport.InitializeAsync(ct);
        return transport;
    }

    // ── Stdio transport ──

    private async Task ConnectStdioAsync(CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = _config.Command!,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (var arg in _config.Args)
            psi.ArgumentList.Add(arg);

        if (_config.Env != null)
        {
            foreach (var kvp in _config.Env)
                psi.EnvironmentVariables[kvp.Key] = kvp.Value;
        }

        _process = new Process { StartInfo = psi };
        _process.Start();

        _stdinWriter = new StreamWriter(_process.StandardInput.BaseStream, Encoding.UTF8) { AutoFlush = true };
        _stdoutReader = new StreamReader(_process.StandardOutput.BaseStream, Encoding.UTF8);

        // Read stderr in background (MCP servers log there)
        _ = Task.Run(() =>
        {
            try
            {
                var errorReader = new StreamReader(_process.StandardError.BaseStream, Encoding.UTF8);
                while (!ct.IsCancellationRequested)
                {
                    var line = errorReader.ReadLine();
                    if (line == null) break;
                    // stderr output — could log or ignore
                }
            }
            catch { /* process exited */ }
        }, ct);

        // Start background reader for JSON-RPC responses
        _ = Task.Run(() => ReadStdioLoopAsync(ct), ct);

        // Wait briefly for the process to start
        await Task.Delay(200, ct);
    }

    private async Task ReadStdioLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && _stdoutReader != null)
            {
                var line = await _stdoutReader.ReadLineAsync();
                if (line == null) break;

                // MCP uses newline-delimited JSON
                if (string.IsNullOrWhiteSpace(line)) continue;

                ProcessResponse(line);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* connection lost */ }
    }

    // ── SSE transport ──

    private async Task ConnectSseAsync(CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, _config.Url);

        if (_config.Headers != null)
        {
            foreach (var kvp in _config.Headers)
                request.Headers.TryAddWithoutValidation(kvp.Key, kvp.Value);
        }

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        var stream = await response.Content.ReadAsStreamAsync();

        // Start reading SSE events in background
        _ = Task.Run(() => ReadSseLoopAsync(stream, ct), ct);
    }

    private async Task ReadSseLoopAsync(Stream stream, CancellationToken ct)
    {
        try
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var dataBuilder = new StringBuilder();

            while (!ct.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync();
                if (line == null) break;

                if (line.StartsWith("data: ", StringComparison.Ordinal))
                {
                    dataBuilder.Append(line.AsSpan(6));
                }
                else if (line.Length == 0 && dataBuilder.Length > 0)
                {
                    // Empty line = end of event
                    var json = dataBuilder.ToString();
                    dataBuilder.Clear();
                    ProcessResponse(json);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* connection lost */ }
    }

    // ── JSON-RPC protocol ──

    private void ProcessResponse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.Number)
            {
                var id = idProp.GetInt32();
                if (_pendingRequests.Remove(id, out var tcs))
                {
                    if (root.TryGetProperty("result", out var result))
                    {
                        tcs.TrySetResult(result.GetRawText());
                    }
                    else if (root.TryGetProperty("error", out var error))
                    {
                        var msg = error.TryGetProperty("message", out var m) ? m.GetString() : "unknown error";
                        tcs.TrySetException(new McpException(msg ?? "unknown error", error.GetRawText()));
                    }
                    else
                    {
                        tcs.TrySetResult("null");
                    }
                }
            }
            // Ignore notifications (no id)
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"MCP parse error: {ex.Message}");
        }
    }

    /// <summary>
    /// Sends a JSON-RPC request and waits for the response.
    /// </summary>
    public async Task<JsonElement> SendRequestAsync(string method, JsonElement? paramsElement = null, CancellationToken ct = default)
    {
        var id = Interlocked.Increment(ref _nextId);
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingRequests[id] = tcs;

        var request = new JsonRpcMessage
        {
            Id = id,
            Method = method,
            Params = paramsElement,
        };

        var json = JsonSerializer.Serialize(request, JsonOptions);

        if (_config.IsStdio)
        {
            await (_stdinWriter?.WriteLineAsync(json) ?? Task.CompletedTask);
        }
        else if (_config.IsSse)
        {
            // SSE transport: POST to the endpoint
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            var requestMsg = new HttpRequestMessage(HttpMethod.Post, _config.Url)
            {
                Content = content
            };
            if (_config.Headers != null)
            {
                foreach (var kvp in _config.Headers)
                    requestMsg.Headers.TryAddWithoutValidation(kvp.Key, kvp.Value);
            }
            var response = await _httpClient.SendAsync(requestMsg, ct);
            response.EnsureSuccessStatusCode();
            var responseJson = await response.Content.ReadAsStringAsync();
            tcs.TrySetResult(responseJson);
        }

        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(_config.TimeoutSeconds));
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

        try
        {
            // Use Task.WhenAny instead of WaitAsync (not available in netstandard2.1)
            var completedTask = await Task.WhenAny(tcs.Task, Task.Delay(Timeout.Infinite, linkedCts.Token));

            if (completedTask != tcs.Task)
            {
                // The delay task completed first = timeout or user cancellation
                ct.ThrowIfCancellationRequested();
                throw new McpException($"MCP request '{method}' timed out after {_config.TimeoutSeconds}s.", "timeout");
            }

            var resultJson = await tcs.Task;
            using var doc = JsonDocument.Parse(resultJson);
            return doc.RootElement.Clone();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new McpException($"MCP request '{method}' timed out after {_config.TimeoutSeconds}s.", "timeout");
        }
    }

    /// <summary>
    /// Sends the MCP initialize handshake.
    /// </summary>
    private async Task InitializeAsync(CancellationToken ct)
    {
        var initParams = JsonSerializer.SerializeToDocument(new
        {
            protocolVersion = "2024-11-05",
            capabilities = new { },
            clientInfo = new { name = "nexus-agent", version = "1.0.0" }
        }).RootElement;

        await SendRequestAsync("initialize", initParams, ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        if (_process != null && !_process.HasExited)
        {
            try { _process.Kill(); } catch { }
            _process.Dispose();
        }

        _stdinWriter?.Dispose();
        _httpClient.Dispose();

        foreach (var kvp in _pendingRequests)
            kvp.Value.TrySetCanceled();
        _pendingRequests.Clear();

        await Task.CompletedTask;
    }
}

/// <summary>
/// Exception thrown by MCP operations.
/// </summary>
public sealed class McpException : Exception
{
    public string? ErrorCode { get; }

    public McpException(string message, string? errorCode = null)
        : base(message)
    {
        ErrorCode = errorCode;
    }
}
