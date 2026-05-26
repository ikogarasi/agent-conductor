using AgentConductor.Application.Plugins.Attributes;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using System.ComponentModel;
using System.Globalization;

namespace AgentConductor.Application.Plugins.Implementations;

/// <summary>
/// FYI: I know it seems ridiculous, but I believe that Ollama and other weak models are very bad in math
/// </summary>
[Plugin("Calculator")]
[Description("Performs mathematical calculations.")]
public class CalculatorPlugin(ILogger<CalculatorPlugin> _logger)
{
    [KernelFunction("Calculate")]
    [Description("Evaluates a mathematical expression and returns the result. Supports +, -, *, / and parentheses.")]
    public string Calculate(
        [Description("The math expression to evaluate, e.g. '(150 + 230) * 3'")] string expression)
    {
        _logger.LogInformation("[Calculator] Evaluating expression: '{Expression}'.", expression);
        try
        {
            double result = EvaluateExpression(expression);
            _logger.LogInformation("[Calculator] Result: {Result}.", result);
            return result.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Calculator] Failed to evaluate expression: '{Expression}'.", expression);
            return $"Error: {ex.Message}";
        }
    }

    [KernelFunction("Add")]
    [Description("Adds two numbers together.")]
    public double Add(
        [Description("First number")] double a,
        [Description("Second number")] double b) => a + b;

    [KernelFunction("Subtract")]
    [Description("Subtracts the second number from the first.")]
    public double Subtract(
        [Description("First number")] double a,
        [Description("Second number")] double b) => a - b;

    [KernelFunction("Multiply")]
    [Description("Multiplies two numbers.")]
    public double Multiply(
        [Description("First number")] double a,
        [Description("Second number")] double b) => a * b;

    [KernelFunction("Divide")]
    [Description("Divides the first number by the second.")]
    public string Divide(
        [Description("Dividend")] double a,
        [Description("Divisor")] double b)
    {
        if (b == 0) return "Error: Division by zero.";
        return (a / b).ToString(CultureInfo.InvariantCulture);
    }

    private static double EvaluateExpression(string expression)
    {
        string sanitized = new(expression.Where(c => char.IsDigit(c) || "+-*/().  ".Contains(c)).ToArray());
        var table = new System.Data.DataTable();
        object result = table.Compute(sanitized, string.Empty);
        return Convert.ToDouble(result, CultureInfo.InvariantCulture);
    }
}
