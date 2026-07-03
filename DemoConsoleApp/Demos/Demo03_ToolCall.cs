using System.Text.Json;
using Nexus.Core.Agent;
using Nexus.Core.Agent.Context;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
using Nexus.Core.ReAct;
using Nexus.Core.Tools;

namespace DemoConsoleApp.Demos;

/// <summary>
/// DEMO 3: ReActAgent with Tool Calling
/// Registers tools and asks a question that triggers tool use.
/// </summary>
public static class Demo03_ToolCall
{
    public static async Task RunAsync(ILlmProvider provider, string model, ILlmLogger logger)
    {
        Console.WriteLine("+---------------------------------------------+");
        Console.WriteLine("| DEMO 3: ReActAgent with tool calls         |");
        Console.WriteLine("+---------------------------------------------+");
        Console.WriteLine();

        // Create tools collection with demo tools
        var toolCollection = new ToolCollection();
        toolCollection.Register(new GetCurrentTimeTool());
        toolCollection.Register(new CalculateTool());

        var toolModelConfig = new ModelConfig
        {
            Model = model,
            MaxTokens = 2048,
            Temperature = 0.7f,
        };

        var toolConfig = new ReActConfig
        {
            LlmProvider = provider,
            Tools = toolCollection,
            ConversationStore = new InMemoryConversation(),
            ModelConfig = toolModelConfig,
            MaxIterations = 5,
            SystemPrompt =
                "You are a helpful assistant with access to tools. When asked questions that require real-time data or computation, use the available tools to get accurate answers.\n" +
                "Available tools:\n" +
                "- get_current_time: Returns the current UTC date and time. Call this when asked about the current time, date, or timestamp.\n" +
                "- calculate: Performs arithmetic. Use this for math operations; provide an 'expression' parameter (e.g., '2 + 2', '150 * 3.14', '(100 - 20) / 4').",
            Logger = logger
        };

        var toolAgent = new ReActAgent<string>("tool-agent", "ToolDemoAgent", toolConfig);

        var toolRunInput = new AgentRunInput
        {
            RunId = Guid.NewGuid().ToString("N"),
            InputMessages = new[]
            {
                new UserTextMessage
                {
                    Content = "What time is it right now in UTC? Also, what is 15% of 3400?"
                }
            }.AsReadOnly()
        };

        Console.Write("Tool-calling agent streaming...");
        Console.WriteLine();
        await Utils.StreamAgentToConsole(toolAgent, "demo-thread-tools", toolRunInput);
    }
}

/// <summary>
/// Tool that returns the current UTC time.
/// </summary>
internal sealed class GetCurrentTimeTool : ITool
{
    public string Name => "get_current_time";
    public string Description => "Returns the current UTC date and time.";

    public Task<ToolResult> ExecuteAsync(string parameters, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var result = ToolResult.FromSuccess(now.ToString("yyyy-MM-dd HH:mm:ss UTC"));
        return Task.FromResult(result);
    }

    public LlmToolDefinition ToToolDefinition()
    {
        return new LlmToolDefinition
        {
            Name = Name,
            Description = Description,
            Parameters = new Dictionary<string, object>
            {
                ["type"] = "object",
                ["properties"] = new Dictionary<string, object>(),
                ["required"] = Array.Empty<string>()
            }
        };
    }
}

/// <summary>
/// Tool that evaluates simple arithmetic expressions.
/// </summary>
internal sealed class CalculateTool : ITool
{
    public string Name => "calculate";
    public string Description => "Performs arithmetic. Provide an expression like '2 + 2' or '(150 * 3.14) / 100'.";

    public Task<ToolResult> ExecuteAsync(string parameters, CancellationToken cancellationToken = default)
    {
        try
        {
            using var doc = JsonDocument.Parse(parameters);
            var expression = doc.RootElement.TryGetProperty("expression", out var exprProp)
                ? exprProp.GetString()
                : parameters.Trim('"');

            if (string.IsNullOrWhiteSpace(expression))
            {
                return Task.FromResult(ToolResult.FromError("No expression provided."));
            }

            var table = new System.Data.DataTable();
            var result = table.Compute(expression, null);
            return Task.FromResult(ToolResult.FromSuccess($"{expression} = {result}"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Calculation error: {ex.Message}"));
        }
    }

    public LlmToolDefinition ToToolDefinition()
    {
        return new LlmToolDefinition
        {
            Name = Name,
            Description = Description,
            Parameters = new Dictionary<string, object>
            {
                ["type"] = "object",
                ["properties"] = new Dictionary<string, object>
                {
                    ["expression"] = new Dictionary<string, object>
                    {
                        ["type"] = "string",
                        ["description"] = "The arithmetic expression to evaluate (e.g., '2 + 2', '150 * 3.14')"
                    }
                },
                ["required"] = new[] { "expression" }
            }
        };
    }
}
