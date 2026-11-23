using FluentAssertions;
using SpinGCS.Application.Processing;
using SpinGCS.Domain.Enums;
using Xunit;

namespace SpinGCS.Application.Tests;

public class FilterTests
{
    [Fact]
    public void MovingAverageFilter_WindowOf3_ComputesExactRunningAverage()
    {
        // Arrange
        var filter = new MovingAverageFilter(3);

        // Act & Assert
        // Sample 1: [10] -> 10.0
        filter.Process(10.0).Should().Be(10.0);

        // Sample 2: [10, 20] -> 15.0
        filter.Process(20.0).Should().Be(15.0);

        // Sample 3: [10, 20, 30] -> 20.0
        filter.Process(30.0).Should().Be(20.0);

        // Sample 4: [20, 30, 40] -> 30.0
        filter.Process(40.0).Should().Be(30.0);

        // Sample 5: [30, 40, 50] -> 40.0
        filter.Process(50.0).Should().Be(40.0);
    }

    [Fact]
    public void MedianFilter_WindowOf5_RemovesImpulseNoise()
    {
        // Arrange
        var filter = new MedianFilter(5);

        // Act: Feed sequence with a sharp spike: 10, 10, 999 (spike), 10, 10
        filter.Process(10.0);
        filter.Process(10.0);
        filter.Process(999.0);
        filter.Process(10.0);
        double output = filter.Process(10.0);

        // Assert: sorted [10, 10, 10, 10, 999] -> median is 10.0
        output.Should().Be(10.0);
    }

    [Fact]
    public void LinearityInterpolator_TwoPoints_InterpolatesLinearly()
    {
        // Arrange: (0.0 V -> 0.0 mm), (10.0 V -> 20.0 mm) -> Slope = 2.0
        var points = new[]
        {
            new LinearityPoint(0.0, 0.0),
            new LinearityPoint(10.0, 20.0)
        };
        var interpolator = new LinearityInterpolator(points);

        // Act & Assert
        interpolator.Interpolate(0.0).Should().Be(0.0);
        interpolator.Interpolate(5.0).Should().Be(10.0);
        interpolator.Interpolate(10.0).Should().Be(20.0);
        interpolator.Interpolate(15.0).Should().Be(30.0); // Extrapolation
    }
}
