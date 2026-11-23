using System.IO.Ports;
using System.Runtime.CompilerServices;
using System.Text.Json;
using SpinGCS.Drivers.Abstractions;

namespace SpinGCS.Drivers.SerialAscii;

public class SerialAsciiDriver : IProbeDriver
{
    public const string DriverIdentifier = "SerialAscii";
    public string DriverId => DriverIdentifier;

    public DeviceStatus Status { get; private set; } = DeviceStatus.Disconnected;
    public event EventHandler<DeviceStatus>? StatusChanged;

    private SerialAsciiConfig _config = new();
    private SerialPort? _serialPort;
    private CancellationTokenSource? _cts;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public Task ConnectAsync(DeviceConfig config, CancellationToken ct)
    {
        SetStatus(DeviceStatus.Connecting);

        if (!string.IsNullOrWhiteSpace(config.ConnectionJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<SerialAsciiConfig>(config.ConnectionJson);
                if (parsed != null) _config = parsed;
            }
            catch
            {
                _config = new SerialAsciiConfig();
            }
        }

        _cts = new CancellationTokenSource();
        TryOpenPort();
        return Task.CompletedTask;
    }

    private bool TryOpenPort()
    {
        try
        {
            _serialPort?.Dispose();
            _serialPort = new SerialPort(_config.PortName, _config.BaudRate)
            {
                DataBits = _config.DataBits,
                NewLine = _config.Terminator,
                ReadTimeout = 1000,
                WriteTimeout = 1000
            };
            _serialPort.Open();
            SetStatus(DeviceStatus.Connected);
            return true;
        }
        catch
        {
            SetStatus(DeviceStatus.Fault);
            return false;
        }
    }

    public Task DisconnectAsync(CancellationToken ct)
    {
        _cts?.Cancel();
        try
        {
            if (_serialPort?.IsOpen == true)
            {
                _serialPort.Close();
            }
            _serialPort?.Dispose();
            _serialPort = null;
            SetStatus(DeviceStatus.Disconnected);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
        }
        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<RawSample> StreamAsync(
        int inputIndex,
        [EnumeratorCancellation] CancellationToken ct)
    {
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts?.Token ?? CancellationToken.None);
        var token = linkedCts.Token;

        var chConfig = _config.Channels.FirstOrDefault(c => c.InputIndex == inputIndex) ?? new SerialChannelConfig
        {
            InputIndex = inputIndex,
            Unit = "mm"
        };

        int backoffMs = 100;
        const int maxBackoffMs = 5000;

        while (!token.IsCancellationRequested)
        {
            RawSample sample;
            try
            {
                sample = await ReadChannelSampleAsync(chConfig, token);
                backoffMs = 100;
            }
            catch
            {
                sample = new RawSample(inputIndex, 0.0, chConfig.Unit, DateTime.UtcNow, SampleQuality.Fault);
                SetStatus(DeviceStatus.Fault);

                await Task.Delay(backoffMs, token);
                backoffMs = Math.Min(maxBackoffMs, backoffMs * 2);
                TryOpenPort();
            }

            yield return sample;
            await Task.Delay(_config.PollIntervalMs, token);
        }
    }

    public Task<RawSample> ReadOnceAsync(int inputIndex, CancellationToken ct)
    {
        var chConfig = _config.Channels.FirstOrDefault(c => c.InputIndex == inputIndex) ?? new SerialChannelConfig
        {
            InputIndex = inputIndex,
            Unit = "mm"
        };

        return ReadChannelSampleAsync(chConfig, ct);
    }

    private async Task<RawSample> ReadChannelSampleAsync(SerialChannelConfig chConfig, CancellationToken ct)
    {
        if (_serialPort == null || !_serialPort.IsOpen)
        {
            return new RawSample(chConfig.InputIndex, 0.0, chConfig.Unit, DateTime.UtcNow, SampleQuality.Fault);
        }

        await _lock.WaitAsync(ct);
        try
        {
            string line;
            if (_config.Mode == SerialMode.PolledRequestResponse)
            {
                _serialPort.Write(chConfig.RequestCommand);
                line = await Task.Run(() => _serialPort.ReadLine(), ct);
            }
            else
            {
                line = await Task.Run(() => _serialPort.ReadLine(), ct);
            }

            if (SerialAsciiParser.TryParse(line, chConfig, out double parsedVal))
            {
                return new RawSample(chConfig.InputIndex, parsedVal, chConfig.Unit, DateTime.UtcNow, SampleQuality.Good);
            }

            return new RawSample(chConfig.InputIndex, 0.0, chConfig.Unit, DateTime.UtcNow, SampleQuality.Fault);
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
