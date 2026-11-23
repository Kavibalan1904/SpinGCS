using FluentAssertions;
using SpinGCS.Application.Processing;
using SpinGCS.Domain.Enums;
using Xunit;

namespace SpinGCS.Application.Tests;

public class ReadingModeTests
{
    [Fact]
    public void ReadingModeProcessor_MinMaxTir_TracksExtremesAccurately()
    {
        // Arrange
        var minProcessor = new ReadingModeProcessor(ReadingMode.Min);
        var maxProcessor = new ReadingModeProcessor(ReadingMode.Max);
        var tirProcessor = new ReadingModeProcessor(ReadingMode.Tir);

        minProcessor.StartCycle();
        maxProcessor.StartCycle();
        tirProcessor.StartCycle();

        var time = DateTime.UtcNow;
        var readings = new double[] { 12.50, 12.45, 12.58, 12.42, 12.55 };

        // Act
        foreach (var r in readings)
        {
            minProcessor.Process(r, time);
            maxProcessor.Process(r, time);
            tirProcessor.Process(r, time);
        }

        // Assert
        // Min = 12.42
        minProcessor.Process(12.50, time).Should().Be(12.42);

        // Max = 12.58
        maxProcessor.Process(12.50, time).Should().Be(12.58);

        // TIR = 12.58 - 12.42 = 0.16
        Math.Round(tirProcessor.Process(12.50, time), 4).Should().Be(0.16);
    }

    [Fact]
    public void ReadingModeProcessor_HoldWithStabilityGate_LatchesWhenStable()
    {
        // Arrange: Stability band = 0.005 mm for 100 ms duration
        var gate = new StabilityGate(stabilityBand: 0.005, requiredDuration: TimeSpan.FromMilliseconds(100));
        var processor = new ReadingModeProcessor(ReadingMode.Hold, gate);
        processor.StartCycle();

        var t0 = DateTime.UtcNow;

        // Act & Assert
        // First reading: not yet stable
        processor.Process(10.000, t0);
        processor.IsHoldLatched.Should().BeFalse();

        // 50ms later within band: not yet 100ms
        processor.Process(10.002, t0.AddMilliseconds(50));
        processor.IsHoldLatched.Should().BeFalse();

        // 120ms later within band: latches!
        double latched = processor.Process(10.003, t0.AddMilliseconds(120));
        processor.IsHoldLatched.Should().BeTrue();
        latched.Should().Be(10.003);

        // Subsequent readings outside band do not overwrite latched value
        double after = processor.Process(15.999, t0.AddMilliseconds(200));
        after.Should().Be(10.003);
    }
}
