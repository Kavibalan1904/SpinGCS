using FluentAssertions;
using SpinGCS.Spc;
using Xunit;

namespace SpinGCS.Spc.Tests;

public class SpcCalculationsTests
{
    [Fact]
    public void CalculateMean_ValidDataset_ComputesCorrectArithmeticMean()
    {
        // Arrange: Hand-worked reference dataset
        var values = new double[] { 10.0, 12.0, 14.0, 16.0, 18.0 };

        // Act
        double mean = SpcCalculations.CalculateMean(values);

        // Assert: (10 + 12 + 14 + 16 + 18) / 5 = 14.0
        mean.Should().Be(14.0);
    }

    [Fact]
    public void CalculateRange_ValidDataset_ComputesMaxMinusMin()
    {
        // Arrange
        var values = new double[] { 12.3, 10.1, 14.7, 11.0, 13.5 };

        // Act
        double range = SpcCalculations.CalculateRange(values);

        // Assert: 14.7 - 10.1 = 4.6
        Math.Round(range, 4).Should().Be(4.6);
    }

    [Fact]
    public void CalculateSampleStdDev_HandCalculatedDataset_MatchesExpectedVariance()
    {
        // Arrange: Hand calculated: [2, 4, 4, 4, 5, 5, 7, 9] -> Mean = 5, Variance = 4.571428..., StdDev = 2.1380899...
        var values = new double[] { 2.0, 4.0, 4.0, 4.0, 5.0, 5.0, 7.0, 9.0 };

        // Act
        double stdDev = SpcCalculations.CalculateSampleStdDev(values);

        // Assert
        Math.Round(stdDev, 4).Should().Be(2.1381);
    }
}
