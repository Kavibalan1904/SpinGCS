using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SpinGCS.Application.Acquisition;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Drivers.Abstractions;
using SpinGCS.Drivers.Simulator;
using SpinGCS.Infrastructure.Drivers;
using Xunit;

namespace SpinGCS.Integration.Tests;

public class SoakAndFaultIntegrationTests
{
    [Fact]
    public async Task MultiChannelAcquisition_EightChannels_CompressedSoakRunsWithZeroLoss()
    {
        // Arrange: 8 channels at high frequency
        var driverFactory = new ProbeDriverFactory();
        var logger = NullLogger<AcquisitionEngine>.Instance;
        await using var engine = new AcquisitionEngine(driverFactory, logger);

        var device = new Device
        {
            Id = 1,
            Name = "Soak Rig Simulator",
            DriverId = SimulatorDriver.DriverIdentifier,
            ConnectionJson = "{\"SampleRateHz\":500,\"ChannelCount\":8,\"Seed\":12345}",
            Enabled = true
        };

        var channels = new List<Channel>();
        for (int i = 0; i < 8; i++)
        {
            channels.Add(new Channel
            {
                Id = 100 + i,
                DeviceId = 1,
                Name = $"Probe {i + 1:D2}",
                InputIndex = i,
                Units = ChannelUnit.Mm,
                DecimalPlaces = 4,
                FilterType = FilterType.MovingAverage,
                FilterWindow = 3,
                SampleRateHz = 500.0,
                ReadingMode = ReadingMode.Instant
            });
        }

        var calibrations = channels.Select(c => new Calibration
        {
            Id = c.Id,
            ChannelId = c.Id,
            Gain = 1.0,
            Offset = 0.0,
            IsActive = true
        }).ToList();

        // Act: Start engine and consume samples across all 8 channels concurrently
        await engine.StartAsync([device], channels, calibrations);
        engine.IsRunning.Should().BeTrue();

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var channelTasks = channels.Select(async ch =>
        {
            int receivedCount = 0;
            try
            {
                await foreach (var sample in engine.StreamChannelAsync(ch.Id, cts.Token))
                {
                    receivedCount++;
                    sample.Quality.Should().Be(SampleQuality.Good);
                    sample.DisplayValue.Should().BeGreaterThanOrEqualTo(0);
                    if (receivedCount >= 100) break; // Collect 100 samples per channel
                }
            }
            catch (OperationCanceledException) { }
            return receivedCount;
        }).ToList();

        var counts = await Task.WhenAll(channelTasks);

        // Assert: All 8 channels received 100 samples with 0 loss and 100% Good quality
        counts.Should().HaveCount(8);
        foreach (var count in counts)
        {
            count.Should().Be(100);
        }

        await engine.StopAsync();
        engine.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task MultiChannelAcquisition_FaultInjectionOnOneChannel_DoesNotAffectOtherChannels()
    {
        // Arrange: Simulator with fault injection capability
        var simulatorDriver = new SimulatorDriver();
        var simConfig = new DeviceConfig("1", "Fault Test Rig", "{\"SampleRateHz\":200,\"ChannelCount\":8}");
        await simulatorDriver.ConnectAsync(simConfig, CancellationToken.None);

        // Channel 3 will be injected with CableBreak fault
        simulatorDriver.InjectFault(inputIndex: 3, FaultType.CableBreak);

        // Act & Read Channel 0 (Healthy) vs Channel 3 (Faulted)
        var sample0 = await simulatorDriver.ReadOnceAsync(0, CancellationToken.None);
        var sample3 = await simulatorDriver.ReadOnceAsync(3, CancellationToken.None);

        // Assert
        // Channel 0 is completely unaffected: Good quality
        sample0.Quality.Should().Be(SampleQuality.Good);
        sample0.InputIndex.Should().Be(0);

        // Channel 3 is isolated and faulted: Fault quality
        sample3.Quality.Should().Be(SampleQuality.Fault);
        sample3.InputIndex.Should().Be(3);

        // Clear the fault on Channel 3 and verify recovery
        simulatorDriver.ClearFault(3);
        var recoveredSample3 = await simulatorDriver.ReadOnceAsync(3, CancellationToken.None);
        recoveredSample3.Quality.Should().Be(SampleQuality.Good);

        await simulatorDriver.DisconnectAsync(CancellationToken.None);
    }
}
