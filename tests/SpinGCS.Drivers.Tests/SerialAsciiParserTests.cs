using FluentAssertions;
using SpinGCS.Drivers.SerialAscii;
using Xunit;

namespace SpinGCS.Drivers.Tests;

public class SerialAsciiParserTests
{
    [Fact]
    public void TryParse_RegexWithNamedCapture_ExtractsValueCorrectly()
    {
        // Arrange
        var cfg = new SerialChannelConfig
        {
            RegexPattern = @"P1:\s*(?<val>[-+]?\d*\.?\d+)\s*mm",
            Scale = 1.0,
            Offset = 0.0
        };

        // Act
        bool success = SerialAsciiParser.TryParse("P1: +12.3456 mm\r\n", cfg, out double val);

        // Assert
        success.Should().BeTrue();
        val.Should().Be(12.3456);
    }

    [Fact]
    public void TryParse_FixedSubstringOffset_ExtractsValueCorrectly()
    {
        // Arrange: "MEAS 001 +014.2500 OK" -> Start at index 9, length 9 -> "+014.2500"
        var cfg = new SerialChannelConfig
        {
            SubstringStart = 9,
            SubstringLength = 9,
            Scale = 2.0, // Scale by 2
            Offset = 1.0
        };

        // Act
        bool success = SerialAsciiParser.TryParse("MEAS 001 +014.2500 OK", cfg, out double val);

        // Assert: 14.25 * 2.0 + 1.0 = 29.5
        success.Should().BeTrue();
        val.Should().Be(29.5);
    }
}
