using FluentAssertions;
using SpinGCS.Spc;
using Xunit;

namespace SpinGCS.Spc.Tests;

public class SpcConstantsTests
{
    [Theory]
    [InlineData(2, 1.880, 0.000, 3.267, 1.128)]
    [InlineData(3, 1.023, 0.000, 2.574, 1.693)]
    [InlineData(4, 0.729, 0.000, 2.282, 2.059)]
    [InlineData(5, 0.577, 0.000, 2.114, 2.326)]
    [InlineData(6, 0.483, 0.000, 2.004, 2.534)]
    [InlineData(7, 0.419, 0.076, 1.924, 2.704)]
    [InlineData(8, 0.373, 0.136, 1.864, 2.847)]
    [InlineData(9, 0.337, 0.184, 1.816, 2.970)]
    [InlineData(10, 0.308, 0.223, 1.777, 3.078)]
    public void GetFactors_ValidSubgroupSize_ReturnsExactStandardCoefficients(
        int n, double expectedA2, double expectedD3, double expectedD4, double expectedD2)
    {
        // Act
        var factors = SpcConstants.GetFactors(n);

        // Assert
        factors.A2.Should().Be(expectedA2);
        factors.D3.Should().Be(expectedD3);
        factors.D4.Should().Be(expectedD4);
        factors.D2.Should().Be(expectedD2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(11)]
    [InlineData(25)]
    public void GetFactors_OutOfRangeSubgroupSize_ThrowsArgumentOutOfRangeException(int n)
    {
        // Act & Assert
        FluentActions.Invoking(() => SpcConstants.GetFactors(n))
            .Should().Throw<ArgumentOutOfRangeException>();
    }
}
