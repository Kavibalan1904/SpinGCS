using SpinGCS.Application.Acquisition;
using SpinGCS.Domain.Entities;
using SpinGCS.Drivers.Abstractions;

namespace SpinGCS.Application.Devices;

public record DeviceSignalTestResult(
    bool Success,
    double RawValue,
    string RawUnit,
    SampleQuality Quality,
    string? ErrorMessage,
    DateTime TimestampUtc);

public interface IDeviceManagementService
{
    Task<IReadOnlyList<Device>> GetDevicesAsync(CancellationToken ct = default);
    Task<Device?> GetDeviceByIdAsync(int deviceId, CancellationToken ct = default);
    Task<Device> SaveDeviceAsync(Device device, int userId, CancellationToken ct = default);
    Task DeleteDeviceAsync(int deviceId, int userId, CancellationToken ct = default);

    Task<IReadOnlyList<Channel>> GetChannelsByDeviceIdAsync(int deviceId, CancellationToken ct = default);
    Task<Channel?> GetChannelByIdAsync(int channelId, CancellationToken ct = default);
    Task<Channel> SaveChannelAsync(Channel channel, int userId, CancellationToken ct = default);
    Task DeleteChannelAsync(int channelId, int userId, CancellationToken ct = default);

    /// <summary>
    /// Performs live signal probe test on a device channel without needing to save to DB first.
    /// </summary>
    Task<DeviceSignalTestResult> TestLiveSignalAsync(
        string driverId,
        string connectionJson,
        int inputIndex,
        CancellationToken ct = default);
}
