using Nexus.Core.Agent;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
using Nexus.Core.Logger;
using Nexus.Core.ReAct;
using Nexus.Core.Tools;

namespace DemoConsoleApp.Demos;

/// <summary>
/// DEMO 3: ReActAgent with Tool Calling
/// Registers tools and asks a question that triggers tool use.
/// </summary>
public static class Demo03_ToolCall
{
    public static async Task RunAsync(ILlmProvider provider, string model, ILogger logger)
    {
        Console.WriteLine("+---------------------------------------------+");
        Console.WriteLine("| DEMO 3: ReActAgent with tool calls         |");
        Console.WriteLine("+---------------------------------------------+");
        Console.WriteLine();

        // Create tools collection with demo tools
        var toolCollection = new ToolCollection();
        toolCollection.Register(new GetCurrentTimeTool());
        toolCollection.Register(new CalculateTool());
        toolCollection.Register(new CreateUserTool());

        var toolModelConfig = new ModelConfig
        {
            Model = model,
            MaxTokens = 2048,
            Temperature = 0.7f,
        };

        var toolConfig = new ReActConfig
        {
            LlmProvider = provider,
            ToolCollections = [toolCollection],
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
/// Parameter type for <see cref="GetCurrentTimeTool"/>.
/// No parameters needed — this is an empty marker type.
/// </summary>
internal sealed record class EmptyParameters : IToolParameter;

/// <summary>
/// Tool that returns the current UTC time.
/// </summary>
internal sealed class GetCurrentTimeTool : ToolBase<EmptyParameters>
{
    public override string Name => "get_current_time";
    public override string Description => "Returns the current UTC date and time.";

    public override Task<ToolResult> ExecuteAsync(EmptyParameters parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var result = ToolResult.FromSuccess(now.ToString("yyyy-MM-dd HH:mm:ss UTC"));
        return Task.FromResult(result);
    }
}

/// <summary>
/// Parameter type for <see cref="CalculateTool"/>.
/// </summary>
internal sealed record class CalculateParameters : IToolParameter
{
    [ToolParameter("The arithmetic expression to evaluate (e.g., '2 + 2', '150 * 3.14')")]
    public string Expression { get; init; } = string.Empty;
}

// ════════════════════════════════════════════════════════════════════
// AOT-safe manual tool implementations (no reflection)
// Suitable for IL2CPP / Native AOT environments
// ════════════════════════════════════════════════════════════════════

// ════════════════════════════════════════════════════════════════════
// AOT-safe manual tool implementations (no reflection)
// Suitable for IL2CPP / Native AOT environments
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// Parameter type for <see cref="ManualGetCurrentTimeTool"/>.
/// No parameters — schema is an empty object.
/// Schema stored as a <c>static readonly</c> field for zero-allocation,
/// reflection-free access by the tool.
/// </summary>
internal sealed record class ManualEmptyParameters : IManualToolParameter
{
    public static readonly Dictionary<string, object> Schema = ToolSchema.Object();

    public Dictionary<string, object> BuildSchema() => Schema;
}

/// <summary>
/// AOT-safe tool that returns the current UTC time.
/// Uses <see cref="ManualToolBase{T}"/> — no reflection anywhere.
/// </summary>
internal sealed class ManualGetCurrentTimeTool : ManualToolBase<ManualEmptyParameters>
{
    public override string Name => "manual_get_current_time";
    public override string Description => "Returns the current UTC date and time.";

    public override Task<ToolResult> ExecuteAsync(ManualEmptyParameters parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        return Task.FromResult(ToolResult.FromSuccess(now.ToString("yyyy-MM-dd HH:mm:ss UTC")));
    }

    public override LlmToolDefinition ToToolDefinition() => new()
    {
        Name = Name,
        Description = Description,
        Parameters = ManualEmptyParameters.Schema
    };
}

/// <summary>
/// Parameter type for <see cref="ManualCalculateTool"/>.
/// Schema defined via a <c>static readonly</c> field — no reflection, no instantiation needed.
/// </summary>
internal sealed record ManualCalculateParameters : IManualToolParameter
{
    public static readonly Dictionary<string, object> Schema = ToolSchema.Object(
        ToolSchema.StringProp("expression",
            "The arithmetic expression to evaluate (e.g., '2 + 2', '150 * 3.14')",
            required: true)
    );

    public string Expression { get; init; } = string.Empty;

    public Dictionary<string, object> BuildSchema() => Schema;
}

/// <summary>
/// AOT-safe tool that evaluates arithmetic expressions.
/// Schema from <see cref="ManualCalculateParameters.Schema"/> static field.
/// </summary>
internal sealed class ManualCalculateTool : ManualToolBase<ManualCalculateParameters>
{
    public override string Name => "manual_calculate";
    public override string Description => "Performs arithmetic. Provide an expression like '2 + 2' or '(150 * 3.14) / 100'.";

    public override Task<ToolResult> ExecuteAsync(ManualCalculateParameters parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Expression))
                return Task.FromResult(ToolResult.FromError("No expression provided."));

            var table = new System.Data.DataTable();
            var result = table.Compute(parameters.Expression, null);
            return Task.FromResult(ToolResult.FromSuccess($"{parameters.Expression} = {result}"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Calculation error: {ex.Message}"));
        }
    }

    public override LlmToolDefinition ToToolDefinition() => new()
    {
        Name = Name,
        Description = Description,
        Parameters = ManualCalculateParameters.Schema
    };
}

/// <summary>
/// Tool that evaluates simple arithmetic expressions.
/// </summary>
internal sealed class CalculateTool : ToolBase<CalculateParameters>
{
    public override string Name => "calculate";
    public override string Description => "Performs arithmetic. Provide an expression like '2 + 2' or '(150 * 3.14) / 100'.";

    public override Task<ToolResult> ExecuteAsync(CalculateParameters parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Expression))
            {
                return Task.FromResult(ToolResult.FromError("No expression provided."));
            }

            var table = new System.Data.DataTable();
            var result = table.Compute(parameters.Expression, null);
            return Task.FromResult(ToolResult.FromSuccess($"{parameters.Expression} = {result}"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Calculation error: {ex.Message}"));
        }
    }
}

// ════════════════════════════════════════════════════════════════════
// DEMO: Nested object + array parameters (reflection-based)
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// Nested address parameter — used inside <see cref="CreateUserParams"/>.
/// No attribute needed here because it's a nested property; the recursive
/// schema builder in <see cref="ToolBase{T}.ToToolDefinition"/> handles it.
/// </summary>
internal sealed record class AddressParams
{
    [ToolParameter("Street address")]
    public string Street { get; init; } = string.Empty;

    [ToolParameter("City name")]
    public string City { get; init; } = string.Empty;

    [ToolParameter("Postal / ZIP code")]
    public string ZipCode { get; init; } = string.Empty;
}

/// <summary>
/// Parameter type for <see cref="CreateUserTool"/> demonstrating nested objects
/// and array properties. The recursive schema builder in <see cref="ToolBase{T}"/>
/// will automatically generate nested JSON Schema for <see cref="Address"/>
/// and array schema for <see cref="Tags"/>.
/// </summary>
internal sealed record class CreateUserParams : IToolParameter
{
    [ToolParameter("The user's full name")]
    public string Name { get; init; } = string.Empty;

    [ToolParameter("The user's email address")]
    public string Email { get; init; } = string.Empty;

    [ToolParameter("The user's age")]
    public int Age { get; init; }

    /// <summary>
    /// Nested object — schema auto-generated recursively.
    /// </summary>
    public AddressParams? Address { get; init; }

    /// <summary>
    /// Array of strings — schema auto-generated as "type": "array" with "items".
    /// </summary>
    public List<string> Tags { get; init; } = [];
}

/// <summary>
/// Tool that creates a user profile with nested address and tags.
/// Demonstrates automatic recursive schema building for nested objects and arrays.
/// </summary>
internal sealed class CreateUserTool : ToolBase<CreateUserParams>
{
    public override string Name => "create_user";
    public override string Description => "Creates a user profile with name, email, age, nested address, and tags.";

    public override Task<ToolResult> ExecuteAsync(CreateUserParams parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        var lines = new List<string>
        {
            $"User created:",
            $"  Name:  {parameters.Name}",
            $"  Email: {parameters.Email}",
            $"  Age:   {parameters.Age}"
        };

        if (parameters.Address != null)
        {
            lines.Add($"  Address:");
            lines.Add($"    Street:  {parameters.Address.Street}");
            lines.Add($"    City:    {parameters.Address.City}");
            lines.Add($"    ZipCode: {parameters.Address.ZipCode}");
        }

        if (parameters.Tags is { Count: > 0 })
        {
            lines.Add($"  Tags: [{string.Join(", ", parameters.Tags)}]");
        }

        return Task.FromResult(ToolResult.FromSuccess(string.Join("\n", lines)));
    }
}

// ════════════════════════════════════════════════════════════════════
// DEMO: AOT-safe nested object + array parameters (ManualToolBase)
// ════════════════════════════════════════════════════════════════════

/// <summary>
/// Nested address parameters for AOT-safe <see cref="ManualCreateUserTool"/>.
/// Schema defined via a <c>static readonly</c> field — no reflection.
/// </summary>
internal sealed record class ManualAddressParams : IManualToolParameter
{
    public static readonly Dictionary<string, object> Schema = ToolSchema.Object(
        ToolSchema.StringProp("street", "Street address", required: true),
        ToolSchema.StringProp("city", "City name", required: true),
        ToolSchema.StringProp("zipCode", "Postal / ZIP code", required: true)
    );

    public string Street { get; init; } = string.Empty;
    public string City { get; init; } = string.Empty;
    public string ZipCode { get; init; } = string.Empty;

    public Dictionary<string, object> BuildSchema() => Schema;
}

/// <summary>
/// Parameters for AOT-safe <see cref="ManualCreateUserTool"/>.
/// Schema includes nested object and array properties built with
/// <see cref="ToolSchema.ObjectProp"/> and <see cref="ToolSchema.ArrayProp"/>.
/// </summary>
internal sealed record class ManualCreateUserParams : IManualToolParameter
{
    public static readonly Dictionary<string, object> Schema = ToolSchema.Object(
        ToolSchema.StringProp("name", "The user's full name", required: true),
        ToolSchema.StringProp("email", "The user's email address", required: true),
        ToolSchema.IntegerProp("age", "The user's age", required: false),
        ToolSchema.ObjectProp("address", "The user's address", required: false,
            ToolSchema.StringProp("street", "Street address", required: true),
            ToolSchema.StringProp("city", "City name", required: true),
            ToolSchema.StringProp("zipCode", "Postal / ZIP code", required: true)
        ),
        ToolSchema.ArrayProp("tags", "Tags for the user", itemsType: "string", required: false)
    );

    public string Name { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public int Age { get; init; }
    public ManualAddressParams? Address { get; init; }
    public List<string> Tags { get; init; } = [];

    public Dictionary<string, object> BuildSchema() => Schema;
}

/// <summary>
/// AOT-safe tool that creates a user profile with nested address and tags.
/// Schema from <see cref="ManualCreateUserParams.Schema"/> static field.
/// </summary>
internal sealed class ManualCreateUserTool : ManualToolBase<ManualCreateUserParams>
{
    public override string Name => "manual_create_user";
    public override string Description => "Creates a user profile with name, email, age, nested address, and tags.";

    public override Task<ToolResult> ExecuteAsync(ManualCreateUserParams parameters, AgentRuntimeData runtimeData, string toolCallId, CancellationToken cancellationToken = default)
    {
        var lines = new List<string>
        {
            $"User created:",
            $"  Name:  {parameters.Name}",
            $"  Email: {parameters.Email}",
            $"  Age:   {parameters.Age}"
        };

        if (parameters.Address != null)
        {
            lines.Add($"  Address:");
            lines.Add($"    Street:  {parameters.Address.Street}");
            lines.Add($"    City:    {parameters.Address.City}");
            lines.Add($"    ZipCode: {parameters.Address.ZipCode}");
        }

        if (parameters.Tags is { Count: > 0 })
        {
            lines.Add($"  Tags: [{string.Join(", ", parameters.Tags)}]");
        }

        return Task.FromResult(ToolResult.FromSuccess(string.Join("\n", lines)));
    }

    public override LlmToolDefinition ToToolDefinition() => new()
    {
        Name = Name,
        Description = Description,
        Parameters = ManualCreateUserParams.Schema
    };
}
