using FluentAssertions;
using SpinGCS.Drivers.Abstractions;
using SpinGCS.Drivers.InterfaceBox;
using Xunit;

namespace SpinGCS.Drivers.Tests;

public class InterfaceBoxDriverTests
{
    [Fact]
    public void ChecksumHelper_XorAndLrc_CalculateExpectedValues()
    {
        byte[] data = [0x01, 0x02, 0x03, 0x04];

        // 1 ^ 2 ^ 3 ^ 4 = 4
        ChecksumHelper.CalculateXor(data).Should().Be(4);

        // Sum = 10 (0x0A) -> Two's complement = 0xF6
        ChecksumHelper.CalculateLrc(data).Should().Be(0xF6);
    }

    [Fact]
    public void TryParseLine_PlaceholderProfile_ParsesChannelAndValue()
    {
        // Arrange
        var profile = new InterfaceBoxProfile();
        string input = "CH02:+12.4567\r\n";

        // Act
        bool success = InterfaceBoxDriver.TryParseLine(input, profile, out double val);

        // Assert
        success.Should().BeTrue();
        val.Should().Be(12.4567);
    }

    [Fact]
    public async Task InterfaceBoxDriver_WithMockInterfaceBox_ConnectsAndReadsChannel()
    {
        // Arrange: Start MockInterfaceBox on an ephemeral TCP port
        var profile = new InterfaceBoxProfile();
        await using var mockBox = new MockInterfaceBox(profile);
        await mockBox.StartAsync(0);

        profile.Port = mockBox.BoundPort;
        profile.Host = "127.0.0.1";

        await using var driver = new InterfaceBoxDriver();
        var config = new DeviceConfig("1", "Mock Box Device", System.Text.Json.JsonSerializer.Serialize(profile));

        // Act
        await driver.ConnectAsync(config, CancellationToken.None);
        var sample = await driver.ReadOnceAsync(0, CancellationToken.None);

        // Assert
        driver.Status.Should().Be(DeviceStatus.Connected);
        sample.Quality.Should().Be(SampleQuality.Good);
        sample.InputIndex.Should().Be(0);
        // Base is 10.0 + 0.1234 = 10.1234
        sample.RawValue.Should().Be(10.1234);

        await driver.DisconnectAsync(CancellationToken.None);
        driver.Status.Should().Be(DeviceStatus.Disconnected);
    }
}
