namespace SpinGCS.Drivers.Abstractions;

public enum SampleQuality
{
    Good,
    OutOfRange,
    Timeout,
    Stale,
    Fault
}

public enum DeviceStatus
{
    Disconnected,
    Connecting,
    Connected,
    Fault
}

public readonly record struct RawSample(
    int InputIndex,
    double RawValue,
    string RawUnit,
    DateTime TimestampUtc,
    SampleQuality Quality);

public record DeviceConfig(
    string DeviceId,
    string Name,
    string ConnectionJson);

public interface IProbeDriver : IAsyncDisposable
{
    string DriverId { get; }
    DeviceStatus Status { get; }
    event EventHandler<DeviceStatus> StatusChanged;
    Task ConnectAsync(DeviceConfig config, CancellationToken ct);
    Task DisconnectAsync(CancellationToken ct);
    IAsyncEnumerable<RawSample> StreamAsync(int inputIndex, CancellationToken ct);
    Task<RawSample> ReadOnceAsync(int inputIndex, CancellationToken ct);
}
