using System.Text.Json;
using Microsoft.Extensions.Logging;
using SpinGCS.Application.Acquisition;
using SpinGCS.Application.Common.Interfaces;
using SpinGCS.Domain.Entities;
using SpinGCS.Drivers.Abstractions;

namespace SpinGCS.Application.Devices;

public class DeviceManagementService : IDeviceManagementService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IProbeDriverFactory _driverFactory;
    private readonly ILogger<DeviceManagementService> _logger;

    public DeviceManagementService(
        IUnitOfWork unitOfWork,
        IProbeDriverFactory driverFactory,
        ILogger<DeviceManagementService> logger)
    {
        _unitOfWork = unitOfWork;
        _driverFactory = driverFactory;
        _logger = logger;
    }

    public async Task<IReadOnlyList<Device>> GetDevicesAsync(CancellationToken ct = default)
    {
        return await _unitOfWork.Devices.GetAllAsync(ct);
    }

    public async Task<Device?> GetDeviceByIdAsync(int deviceId, CancellationToken ct = default)
    {
        return await _unitOfWork.Devices.GetByIdAsync(deviceId, ct);
    }

    public async Task<Device> SaveDeviceAsync(Device device, int userId, CancellationToken ct = default)
    {
        Device saved;
        string? beforeJson = null;

        if (device.Id == 0)
        {
            device.CreatedAtUtc = DateTime.UtcNow;
            saved = await _unitOfWork.Devices.AddAsync(device, ct);
        }
        else
        {
            var existing = await _unitOfWork.Devices.GetByIdAsync(device.Id, ct)
                ?? throw new KeyNotFoundException($"Device {device.Id} not found.");
            beforeJson = JsonSerializer.Serialize(new
            {
                existing.Id,
                existing.Name,
                existing.DriverId,
                existing.ConnectionJson,
                existing.Enabled
            });

            existing.Name = device.Name;
            existing.DriverId = device.DriverId;
            existing.ConnectionJson = device.ConnectionJson;
            existing.Enabled = device.Enabled;
            existing.UpdatedAtUtc = DateTime.UtcNow;

            await _unitOfWork.Devices.UpdateAsync(existing, ct);
            saved = existing;
        }

        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = device.Id == 0 ? "DEVICE_CREATED" : "DEVICE_UPDATED",
            EntityType = "Device",
            EntityId = saved.Id,
            BeforeJson = beforeJson,
            AfterJson = JsonSerializer.Serialize(new
            {
                saved.Id,
                saved.Name,
                saved.DriverId,
                saved.ConnectionJson,
                saved.Enabled
            })
        };
        await _unitOfWork.Audit.LogAsync(audit, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Saved device {DeviceId} ({DeviceName}) by user {UserId}.", saved.Id, saved.Name, userId);
        return saved;
    }

    public async Task DeleteDeviceAsync(int deviceId, int userId, CancellationToken ct = default)
    {
        var existing = await _unitOfWork.Devices.GetByIdAsync(deviceId, ct)
            ?? throw new KeyNotFoundException($"Device {deviceId} not found.");

        await _unitOfWork.Devices.SoftDeleteAsync(deviceId, ct);

        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = "DEVICE_DELETED",
            EntityType = "Device",
            EntityId = deviceId,
            BeforeJson = JsonSerializer.Serialize(new
            {
                existing.Id,
                existing.Name,
                existing.DriverId,
                existing.ConnectionJson,
                existing.Enabled
            }),
            AfterJson = null
        };
        await _unitOfWork.Audit.LogAsync(audit, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Soft-deleted device {DeviceId} by user {UserId}.", deviceId, userId);
    }

    public async Task<IReadOnlyList<Channel>> GetChannelsByDeviceIdAsync(int deviceId, CancellationToken ct = default)
    {
        return await _unitOfWork.Channels.GetByDeviceIdAsync(deviceId, ct);
    }

    public async Task<Channel?> GetChannelByIdAsync(int channelId, CancellationToken ct = default)
    {
        return await _unitOfWork.Channels.GetByIdAsync(channelId, ct);
    }

    public async Task<Channel> SaveChannelAsync(Channel channel, int userId, CancellationToken ct = default)
    {
        Channel saved;
        string? beforeJson = null;

        if (channel.Id == 0)
        {
            channel.CreatedAtUtc = DateTime.UtcNow;
            saved = await _unitOfWork.Channels.AddAsync(channel, ct);
        }
        else
        {
            var existing = await _unitOfWork.Channels.GetByIdAsync(channel.Id, ct)
                ?? throw new KeyNotFoundException($"Channel {channel.Id} not found.");
            beforeJson = JsonSerializer.Serialize(existing);

            existing.DeviceId = channel.DeviceId;
            existing.Name = channel.Name;
            existing.InputIndex = channel.InputIndex;
            existing.Units = channel.Units;
            existing.DecimalPlaces = channel.DecimalPlaces;
            existing.FilterType = channel.FilterType;
            existing.FilterWindow = channel.FilterWindow;
            existing.SampleRateHz = channel.SampleRateHz;
            existing.ReadingMode = channel.ReadingMode;
            existing.UpdatedAtUtc = DateTime.UtcNow;

            await _unitOfWork.Channels.UpdateAsync(existing, ct);
            saved = existing;
        }

        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = channel.Id == 0 ? "CHANNEL_CREATED" : "CHANNEL_UPDATED",
            EntityType = "Channel",
            EntityId = saved.Id,
            BeforeJson = beforeJson,
            AfterJson = JsonSerializer.Serialize(new
            {
                saved.Id,
                saved.DeviceId,
                saved.Name,
                saved.InputIndex,
                saved.Units,
                saved.DecimalPlaces
            })
        };
        await _unitOfWork.Audit.LogAsync(audit, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Saved channel {ChannelId} ({ChannelName}) by user {UserId}.", saved.Id, saved.Name, userId);
        return saved;
    }

    public async Task DeleteChannelAsync(int channelId, int userId, CancellationToken ct = default)
    {
        var existing = await _unitOfWork.Channels.GetByIdAsync(channelId, ct)
            ?? throw new KeyNotFoundException($"Channel {channelId} not found.");

        await _unitOfWork.Channels.SoftDeleteAsync(channelId, ct);

        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = "CHANNEL_DELETED",
            EntityType = "Channel",
            EntityId = channelId,
            BeforeJson = JsonSerializer.Serialize(existing),
            AfterJson = null
        };
        await _unitOfWork.Audit.LogAsync(audit, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Soft-deleted channel {ChannelId} by user {UserId}.", channelId, userId);
    }

    public async Task<DeviceSignalTestResult> TestLiveSignalAsync(
        string driverId,
        string connectionJson,
        int inputIndex,
        CancellationToken ct = default)
    {
        IProbeDriver? driver = null;
        try
        {
            driver = _driverFactory.CreateDriver(driverId);
            var config = new DeviceConfig("TEST_DEV", "Live Signal Test", connectionJson);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

            await driver.ConnectAsync(config, timeoutCts.Token);
            var sample = await driver.ReadOnceAsync(inputIndex, timeoutCts.Token);

            return new DeviceSignalTestResult(
                Success: sample.Quality == SampleQuality.Good,
                RawValue: sample.RawValue,
                RawUnit: sample.RawUnit,
                Quality: sample.Quality,
                ErrorMessage: sample.Quality == SampleQuality.Good ? null : $"Sample returned quality: {sample.Quality}",
                TimestampUtc: sample.TimestampUtc);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Live signal test failed for driver {DriverId}, input {InputIndex}.", driverId, inputIndex);
            return new DeviceSignalTestResult(
                Success: false,
                RawValue: 0.0,
                RawUnit: "none",
                Quality: SampleQuality.Fault,
                ErrorMessage: ex.Message,
                TimestampUtc: DateTime.UtcNow);
        }
        finally
        {
            if (driver != null)
            {
                try
                {
                    await driver.DisconnectAsync(CancellationToken.None);
                    await driver.DisposeAsync();
                }
                catch { }
            }
        }
    }
}
