using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text.Json;
using NModbus;
using SpinGCS.Drivers.Abstractions;

namespace SpinGCS.Drivers.Modbus;

public class ModbusDriver : IProbeDriver
{
    public const string DriverIdentifier = "Modbus";
    public string DriverId => DriverIdentifier;

    public DeviceStatus Status { get; private set; } = DeviceStatus.Disconnected;
    public event EventHandler<DeviceStatus>? StatusChanged;

    private ModbusConfig _config = new();
    private TcpClient? _tcpClient;
    private IModbusMaster? _master;
    private CancellationTokenSource? _cts;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task ConnectAsync(DeviceConfig config, CancellationToken ct)
    {
        SetStatus(DeviceStatus.Connecting);

        if (!string.IsNullOrWhiteSpace(config.ConnectionJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<ModbusConfig>(config.ConnectionJson);
                if (parsed != null) _config = parsed;
            }
            catch
            {
                _config = new ModbusConfig();
            }
        }

        _cts = new CancellationTokenSource();
        await TryConnectMasterAsync(ct);
    }

    private async Task<bool> TryConnectMasterAsync(CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (_config.Transport == ModbusTransport.Tcp)
            {
                _tcpClient?.Dispose();
                _tcpClient = new TcpClient();
                await _tcpClient.ConnectAsync(_config.Host, _config.Port, ct);
                var factory = new ModbusFactory();
                _master = factory.CreateMaster(_tcpClient);
                SetStatus(DeviceStatus.Connected);
                return true;
            }
            // RTU implementation will initialize SerialPort when COM available
            SetStatus(DeviceStatus.Connected);
            return true;
        }
        catch
        {
            SetStatus(DeviceStatus.Fault);
            return false;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task DisconnectAsync(CancellationToken ct)
    {
        _cts?.Cancel();
        await _lock.WaitAsync(ct);
        try
        {
            _master?.Dispose();
            _master = null;
            _tcpClient?.Dispose();
            _tcpClient = null;
            SetStatus(DeviceStatus.Disconnected);
        }
        finally
        {
            _lock.Release();
            _cts?.Dispose();
            _cts = null;
        }
    }

    public async IAsyncEnumerable<RawSample> StreamAsync(
        int inputIndex,
        [EnumeratorCancellation] CancellationToken ct)
    {
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts?.Token ?? CancellationToken.None);
        var token = linkedCts.Token;

        var chConfig = _config.Channels.FirstOrDefault(c => c.InputIndex == inputIndex) ?? new ModbusChannelConfig
        {
            InputIndex = inputIndex,
            RegisterAddress = (ushort)inputIndex,
            RegisterCount = 1,
            DataType = ModbusDataType.Int16
        };

        int backoffMs = 100;
        const int maxBackoffMs = 5000;

        while (!token.IsCancellationRequested)
        {
            RawSample sample;
            try
            {
                sample = await ReadRegisterChannelAsync(chConfig, token);
                backoffMs = 100; // Reset backoff on success
            }
            catch (Exception)
            {
                sample = new RawSample(inputIndex, 0.0, chConfig.Unit, DateTime.UtcNow, SampleQuality.Fault);
                SetStatus(DeviceStatus.Fault);

                // Exponential back-off reconnect
                await Task.Delay(backoffMs, token);
                backoffMs = Math.Min(maxBackoffMs, backoffMs * 2);
                await TryConnectMasterAsync(token);
            }

            yield return sample;
            await Task.Delay(_config.PollIntervalMs, token);
        }
    }

    public async Task<RawSample> ReadOnceAsync(int inputIndex, CancellationToken ct)
    {
        var chConfig = _config.Channels.FirstOrDefault(c => c.InputIndex == inputIndex) ?? new ModbusChannelConfig
        {
            InputIndex = inputIndex,
            RegisterAddress = (ushort)inputIndex,
            RegisterCount = 1,
            DataType = ModbusDataType.Int16
        };

        try
        {
            return await ReadRegisterChannelAsync(chConfig, ct);
        }
        catch
        {
            return new RawSample(inputIndex, 0.0, chConfig.Unit, DateTime.UtcNow, SampleQuality.Fault);
        }
    }

    private async Task<RawSample> ReadRegisterChannelAsync(ModbusChannelConfig chConfig, CancellationToken ct)
    {
        if (_master == null || Status != DeviceStatus.Connected)
        {
            return new RawSample(chConfig.InputIndex, 0.0, chConfig.Unit, DateTime.UtcNow, SampleQuality.Fault);
        }

        await _lock.WaitAsync(ct);
        try
        {
            ushort[] registers = await _master.ReadHoldingRegistersAsync(_config.UnitId, chConfig.RegisterAddress, chConfig.RegisterCount);
            double val = ModbusDecoder.Decode(registers, chConfig.DataType, chConfig.ByteOrder, chConfig.Scale, chConfig.Offset);
            return new RawSample(chConfig.InputIndex, val, chConfig.Unit, DateTime.UtcNow, SampleQuality.Good);
        }
        finally
        {
            _lock.Release();
        }
    }

    private void SetStatus(DeviceStatus newStatus)
    {
        if (Status != newStatus)
        {
            Status = newStatus;
            StatusChanged?.Invoke(this, newStatus);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync(CancellationToken.None);
        _lock.Dispose();
        GC.SuppressFinalize(this);
    }
}
