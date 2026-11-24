using FluentAssertions;
using SpinGCS.Application.Formulas;
using Xunit;

namespace SpinGCS.Application.Tests;

public class FormulaEngineTests
{
    [Fact]
    public void Evaluate_SingleProbe_ReturnsParameterValue()
    {
        var parameters = new Dictionary<string, double> { ["A"] = 12.3456 };
        double result = FormulaEngine.Evaluate("A", parameters);
        result.Should().BeApproximately(12.3456, 1e-4);
    }

    [Fact]
    public void Evaluate_DiameterOpposedProbes_ReturnsSum()
    {
        var parameters = new Dictionary<string, double> { ["A"] = 10.25, ["B"] = 14.75 };
        double result = FormulaEngine.Evaluate("A + B", parameters);
        result.Should().BeApproximately(25.0, 1e-4);
    }

    [Fact]
    public void Evaluate_StepHeight_ReturnsDifference()
    {
        var parameters = new Dictionary<string, double> { ["A"] = 28.5, ["B"] = 20.0 };
        double result = FormulaEngine.Evaluate("A - B", parameters);
        result.Should().BeApproximately(8.5, 1e-4);
    }

    [Fact]
    public void Evaluate_Midpoint_ReturnsHalfSum()
    {
        var parameters = new Dictionary<string, double> { ["A"] = 10.0, ["B"] = 20.0 };
        double result = FormulaEngine.Evaluate("(A + B) / 2", parameters);
        result.Should().BeApproximately(15.0, 1e-4);
    }

    [Fact]
    public void Evaluate_CrownConvexity_ReturnsThreeProbeForm()
    {
        // Formula: B - (A + C) / 2
        var parameters = new Dictionary<string, double> { ["A"] = 2.0, ["B"] = 6.0, ["C"] = 4.0 };
        double result = FormulaEngine.Evaluate("B - (A + C) / 2", parameters);
        result.Should().BeApproximately(3.0, 1e-4);
    }

    [Fact]
    public void Evaluate_Concentricity_ReturnsTrueValue()
    {
        // 2 * sqrt(A^2 + B^2) where A=3, B=4 -> 2 * 5 = 10
        var parameters = new Dictionary<string, double> { ["A"] = 3.0, ["B"] = 4.0 };
        double result = FormulaEngine.Evaluate("2 * sqrt(A^2 + B^2)", parameters);
        result.Should().BeApproximately(10.0, 1e-4);
    }

    [Fact]
    public void Evaluate_FourPointAverage_ReturnsMean()
    {
        var parameters = new Dictionary<string, double> { ["A"] = 10.0, ["B"] = 20.0, ["C"] = 30.0, ["D"] = 40.0 };
        double result = FormulaEngine.Evaluate("(A + B + C + D) / 4", parameters);
        result.Should().BeApproximately(25.0, 1e-4);
    }

    [Fact]
    public void Evaluate_Flatness_ReturnsPeakToValley()
    {
        // Max(A, B, C) - Min(A, B, C) where A=10.2, B=14.5, C=11.1 -> 14.5 - 10.2 = 4.3
        var parameters = new Dictionary<string, double> { ["A"] = 10.2, ["B"] = 14.5, ["C"] = 11.1 };
        double result = FormulaEngine.Evaluate("Max(A, B, C) - Min(A, B, C)", parameters);
        result.Should().BeApproximately(4.3, 1e-4);
    }

    [Fact]
    public void Evaluate_MedianAndSqr_CalculatesCorrectly()
    {
        var parameters = new Dictionary<string, double> { ["A"] = 3.0, ["B"] = 7.0, ["C"] = 5.0 };
        double med = FormulaEngine.Evaluate("Med(A, B, C)", parameters);
        med.Should().BeApproximately(5.0, 1e-4);

        double sqr = FormulaEngine.Evaluate("Sqr(A)", parameters);
        sqr.Should().BeApproximately(9.0, 1e-4);
    }

    private static readonly string[] ExpectedParameters = ["A", "B", "C", "D"];

    [Fact]
    public void ExtractParameters_ReturnsExpectedParameterList()
    {
        var parameters = FormulaEngine.ExtractParameters("B - (A + C) / 2 + sqrt(D^2)");
        parameters.Should().BeEquivalentTo(ExpectedParameters);
    }
}
