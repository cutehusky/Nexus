using System;
using System.Threading;
using System.Threading.Tasks;
using Nexus.Core.Agent;

namespace Nexus.Core.Tools.BuiltIn;

/// <summary>
/// Parameters for the calculate tool.
/// The LLM specifies a mathematical expression to evaluate.
/// </summary>
public sealed record CalculateParams : IToolParameter
{
    /// <summary>
    /// The arithmetic expression to evaluate.
    /// </summary>
    [ToolParameter("The mathematical expression to evaluate (e.g., '2 + 2', '(150 * 3.14) / 100', 'sqrt(144)'). Supports basic arithmetic (+, -, *, /), parentheses, and functions like sqrt(), pow(), sin(), cos().")]
    public string Expression { get; init; } = string.Empty;
}

/// <summary>
/// Evaluates mathematical expressions safely using a data table computation engine.
/// Supports basic arithmetic, parentheses, and common mathematical functions.
/// Use this tool whenever you need to perform calculations, conversions, or
/// numeric computations that would be error-prone to do manually.
/// </summary>
public sealed class CalculateTool : ToolBase<CalculateParams>
{
    public override string Name => "calculate";
    public override string Description =>
        "Evaluate a mathematical expression and return the result. " +
        "Supports basic arithmetic (+, -, *, /), parentheses for grouping, " +
        "and common functions like sqrt(), pow(), sin(), cos(), tan(), " +
        "abs(), round(), floor(), ceiling(). " +
        "Use this when you need precise numeric computation, conversions, " +
        "or any calculation that would be unreliable to perform manually.";

    public override Task<ToolResult> ExecuteAsync(
        CalculateParams parameters,
        AgentRuntimeData runtimeData,
        string toolCallId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(parameters.Expression))
                return Task.FromResult(ToolResult.FromError("No expression provided. Please provide a mathematical expression to evaluate."));

            var table = new System.Data.DataTable();
            var result = table.Compute(parameters.Expression, null);
            return Task.FromResult(ToolResult.FromSuccess($"{parameters.Expression} = {result}"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(ToolResult.FromError($"Calculation error: {ex.Message}. Please check the expression syntax and try again."));
        }
    }
}
