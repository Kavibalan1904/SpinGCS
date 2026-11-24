#pragma warning disable CA1861 // Prefer 'static readonly' fields over constant array arguments

using FluentAssertions;
using SpinGCS.Spc;
using Xunit;

namespace SpinGCS.Spc.Tests;

public class SpcEngineTests
{
    [Fact]
    public void ComputeXBarRChart_HandWorkedSubgroups_CalculatesExactLimitsAndAverages()
    {
        // 3 subgroups of size n = 3:
        // Factors for n = 3: A2 = 1.023, D3 = 0, D4 = 2.574, d2 = 1.693
        // Subgroup 1: [10.0, 11.0, 12.0] -> Mean = 11.0, Range = 2.0
        // Subgroup 2: [13.0, 14.0, 15.0] -> Mean = 14.0, Range = 2.0
        // Subgroup 3: [10.0, 12.0, 14.0] -> Mean = 12.0, Range = 4.0
        // X-double-bar = (11.0 + 14.0 + 12.0) / 3 = 37.0 / 3 = 12.333333...
        // R-bar = (2.0 + 2.0 + 4.0) / 3 = 8.0 / 3 = 2.666666...
        // X-bar UCL = 12.333333 + 1.023 * 2.666666 = 12.333333 + 2.728 = 15.061333...
        // X-bar LCL = 12.333333 - 2.728 = 9.605333...
        // R UCL = 2.574 * 2.666666 = 6.864
        // R LCL = 0.0 * 2.666666 = 0.0

        var subgroups = new List<IReadOnlyList<double>>
        {
            new double[] { 10.0, 11.0, 12.0 },
            new double[] { 13.0, 14.0, 15.0 },
            new double[] { 10.0, 12.0, 14.0 }
        };

        var chart = SpcEngine.ComputeXBarRChart(subgroups);

        chart.XDoubleBar.Should().BeApproximately(12.333333, 1e-5);
        chart.RBar.Should().BeApproximately(2.666667, 1e-5);
        chart.XBarUcl.Should().BeApproximately(15.061333, 1e-4);
        chart.XBarLcl.Should().BeApproximately(9.605333, 1e-4);
        chart.RUcl.Should().BeApproximately(6.864, 1e-4);
        chart.RLcl.Should().Be(0.0);
    }

    [Fact]
    public void ComputeIMrChart_HandWorkedSeries_CalculatesMovingRangesAndLimits()
    {
        // Series of 4 readings (n = 1): [10.0, 12.0, 11.0, 15.0]
        // Mean = (10 + 12 + 11 + 15) / 4 = 48 / 4 = 12.0
        // Moving ranges: |12 - 10| = 2.0, |11 - 12| = 1.0, |15 - 11| = 4.0
        // MR-bar = (2.0 + 1.0 + 4.0) / 3 = 7.0 / 3 = 2.333333...
        // d2 = 1.128, D4 = 3.267, D3 = 0.0
        // Sigma = 2.333333 / 1.128 = 2.068557...
        // Ind UCL = 12.0 + 3 * 2.068557 = 18.20567
        // Ind LCL = 12.0 - 3 * 2.068557 = 5.794328
        // MR UCL = 3.267 * 2.333333 = 7.623

        var values = new double[] { 10.0, 12.0, 11.0, 15.0 };

        var chart = SpcEngine.ComputeIMrChart(values);

        chart.Mean.Should().Be(12.0);
        chart.MrBar.Should().BeApproximately(2.333333, 1e-5);
        chart.IndividualUcl.Should().BeApproximately(18.2057, 1e-3);
        chart.IndividualLcl.Should().BeApproximately(5.7943, 1e-3);
        chart.MrUcl.Should().BeApproximately(7.623, 1e-3);
        chart.MrLcl.Should().Be(0.0);
    }

    [Fact]
    public void ComputeCapability_CenteredAndOffsetProcess_MatchesCalculatedCpAndCpk()
    {
        // 1. Centered process with known sample std dev:
        // USL = 16.0, LSL = 4.0, Nominal = 10.0. Tolerance = 12.0
        // Dataset with Mean = 10.0, StdDev = 2.0
        // Cp = 12.0 / (6 * 2.0) = 1.00
        // Cpk = min((16 - 10)/6, (10 - 4)/6) = min(1.0, 1.0) = 1.00
        var centeredValues = new double[] { 6.0, 8.0, 10.0, 12.0, 14.0 };
        double s = SpcCalculations.CalculateSampleStdDev(centeredValues); // sqrt(40/4) = sqrt(10) = 3.162277

        var cap1 = SpcEngine.ComputeCapability(centeredValues, usl: 19.4868, lsl: 0.5132, target: 10.0);
        // Tol = 18.9736; 6 * s = 6 * 3.162277 = 18.9736 => Cp = 1.0, Cpk = 1.0
        cap1.Pp.Should().BeApproximately(1.0, 1e-3);
        cap1.Ppk.Should().BeApproximately(1.0, 1e-3);

        // 2. Off-center process: Mean shifted toward USL
        // Mean = 13.0, USL = 16.0, LSL = 4.0
        // Ppu = (16 - 13) / (3 * s) = 3 / (3 * s) = 1 / s
        // Ppl = (13 - 4) / (3 * s) = 9 / (3 * s) = 3 / s
        // Ppk = min(Ppu, Ppl) = Ppu < Pp
        var shiftedValues = new double[] { 9.0, 11.0, 13.0, 15.0, 17.0 };
        var cap2 = SpcEngine.ComputeCapability(shiftedValues, usl: 19.4868, lsl: 0.5132, target: 10.0);
        cap2.Ppk.Should().BeLessThan(cap2.Pp);
    }

    [Fact]
    public void EvaluateRunRules_NelsonAndWesternElectricViolations_DetectedAccurately()
    {
        double center = 10.0;
        double sigma = 1.0;

        // Rule 1: Point beyond 3 sigma (> 13.0)
        var rule1Data = new double[] { 10.0, 10.2, 13.5, 9.8 };
        var v1 = SpcEngine.EvaluateRunRules(rule1Data, center, sigma);
        v1.Should().Contain(v => v.Rule == RunRuleType.Rule1_PointBeyond3Sigma && v.PointIndex == 2);

        // Rule 2: 9 points on one side of center line
        var rule2Data = new double[] { 10.5, 10.6, 10.8, 10.2, 10.4, 10.9, 10.3, 10.7, 10.5 };
        var v2 = SpcEngine.EvaluateRunRules(rule2Data, center, sigma);
        v2.Should().Contain(v => v.Rule == RunRuleType.Rule2_NinePointsOnOneSideOfCenter && v.PointIndex == 8);

        // Rule 3: 6 points in a row steadily increasing
        var rule3Data = new double[] { 8.0, 8.5, 9.0, 9.5, 10.0, 10.5 };
        var v3 = SpcEngine.EvaluateRunRules(rule3Data, center, sigma);
        v3.Should().Contain(v => v.Rule == RunRuleType.Rule3_SixPointsConsecutivelyIncreasingOrDecreasing && v.PointIndex == 5);

        // Rule 5: 2 out of 3 points in Zone A (> 2 sigma, i.e. > 12.0)
        var rule5Data = new double[] { 10.0, 12.2, 10.1, 12.3 }; // at index 3: points 12.2 and 12.3 are in Zone A
        var v5 = SpcEngine.EvaluateRunRules(rule5Data, center, sigma);
        v5.Should().Contain(v => v.Rule == RunRuleType.Rule5_TwoOutOfThreeInZoneAOrBeyond);
    }
}
