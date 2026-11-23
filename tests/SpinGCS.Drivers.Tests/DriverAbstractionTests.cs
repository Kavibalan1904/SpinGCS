using FluentAssertions;
using SpinGCS.Drivers.Abstractions;
using Xunit;

namespace SpinGCS.Drivers.Tests;

public class DriverAbstractionTests
{
    [Fact]
    public void RawSample_PreservesValuesAndUtcTimestamp()
    {
        // Arrange
        var utcNow = DateTime.UtcNow;
        var sample = new RawSample(
            InputIndex: 0,
            RawValue: 1.23456,
            RawUnit: "V",
            TimestampUtc: utcNow,
            Quality: SampleQuality.Good);

        // Assert
        sample.InputIndex.Should().Be(0);
        sample.RawValue.Should().Be(1.23456);
        sample.RawUnit.Should().Be("V");
        sample.TimestampUtc.Should().Be(utcNow);
        sample.Quality.Should().Be(SampleQuality.Good);
    }
}
