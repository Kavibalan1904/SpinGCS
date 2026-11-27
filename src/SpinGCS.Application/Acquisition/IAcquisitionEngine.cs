using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Drivers.Abstractions;

namespace SpinGCS.Application.Acquisition;

public interface IProbeDriverFactory
{
    IProbeDriver CreateDriver(string driverId);
    IReadOnlyList<string> AvailableDriverIds { get; }
}

public readonly record struct ChannelReading(
    int ChannelId,
    int DeviceId,
    int InputIndex,
    string ChannelName,
    double RawValue,
    double ConvertedValue,
    decimal DisplayValue,
    string Units,
    DateTime TimestampUtc,
    SampleQuality Quality,
    bool IsFaulted,
    double? LastGoodValue);

public interface IAcquisitionEngine : IAsyncDisposable
{
    bool IsRunning { get; }
    Task StartAsync(IEnumerable<Device> devices, IEnumerable<Channel> channels, IEnumerable<Calibration> calibrations, CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
    ChannelReading GetLatestReading(int channelId);
    IReadOnlyList<ChannelReading> GetAllLatestReadings();
    IAsyncEnumerable<ChannelReading> StreamChannelAsync(int channelId, CancellationToken ct);
    void TriggerHold(int channelId);
    void ResetReadingCycle(int channelId);
    void ResetAllCycles();
    void UpdateChannelCalibration(int channelId, double gain, double offset, string? linearityTableJson = null);
}
