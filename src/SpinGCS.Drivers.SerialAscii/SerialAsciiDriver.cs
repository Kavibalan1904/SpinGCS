using System.Collections.Concurrent;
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
    private readonly ConcurrentDictionary<int, RawSample> _latestStreamSamples = new();
    private Task? _streamReaderTask;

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

        if (_config.Mode == SerialMode.FreeRunningStream)
        {
            _streamReaderTask = Task.Run(() => RunFreeRunningReaderLoopAsync(_cts.Token), _cts.Token);
        }

        return Task.CompletedTask;
    }

    private async Task RunFreeRunningReaderLoopAsync(CancellationToken ct)
    {
        int backoffMs = 100;
        const int maxBackoffMs = 5000;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (_serialPort == null || !_serialPort.IsOpen)
                {
                    if (!TryOpenPort())
                    {
                        await Task.Delay(backoffMs, ct);
                        backoffMs = Math.Min(maxBackoffMs, backoffMs * 2);
                        continue;
                    }
                }

                string? line = await Task.Run(() => _serialPort?.ReadLine(), ct);
                if (string.IsNullOrWhiteSpace(line)) continue;

                backoffMs = 100;
                SetStatus(DeviceStatus.Connected);

                if (SerialAsciiParser.TryParseSrtFrame(line, out double[] counts))
                {
                    DateTime now = DateTime.UtcNow;
                    for (int i = 0; i < counts.Length; i++)
                    {
                        var chCfg = _config.Channels.FirstOrDefault(c => c.InputIndex == i);
                        double scale = chCfg?.Scale ?? 1.0;
                        double offset = chCfg?.Offset ?? 0.0;
                        string unit = chCfg?.Unit ?? "mm";

                        // 16-bit mid-scale is 32768; 0.0001 mm (0.1 um) per count
                        double mm = ((counts[i] - 32768.0) * 0.0001) * scale + offset;
                        _latestStreamSamples[i] = new RawSample(i, mm, unit, now, SampleQuality.Good);
                    }
                }
                else
                {
                    var ch0Cfg = _config.Channels.FirstOrDefault(c => c.InputIndex == 0) ?? new SerialChannelConfig { InputIndex = 0, Unit = "mm" };
                    if (SerialAsciiParser.TryParse(line, ch0Cfg, out double parsedVal))
                    {
                        _latestStreamSamples[0] = new RawSample(0, parsedVal, ch0Cfg.Unit, DateTime.UtcNow, SampleQuality.Good);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                SetStatus(DeviceStatus.Fault);
                await Task.Delay(backoffMs, ct);
                backoffMs = Math.Min(maxBackoffMs, backoffMs * 2);
                TryOpenPort();
            }
        }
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

    public async Task DisconnectAsync(CancellationToken ct)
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

            if (_streamReaderTask != null)
            {
                try { await _streamReaderTask; } catch { }
                _streamReaderTask = null;
            }

            SetStatus(DeviceStatus.Disconnected);
        }
        finally
        {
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

        var chConfig = _config.Channels.FirstOrDefault(c => c.InputIndex == inputIndex) ?? new SerialChannelConfig
        {
            InputIndex = inputIndex,
            Unit = "mm"
        };

        int backoffMs = 100;
        const int maxBackoffMs = 5000;

        while (!token.IsCancellationRequested)
        {
            if (_config.Mode == SerialMode.FreeRunningStream)
            {
                if (_latestStreamSamples.TryGetValue(inputIndex, out var latest))
                {
                    yield return latest;
                }
                else
                {
                    yield return new RawSample(inputIndex, 0.0, chConfig.Unit, DateTime.UtcNow, SampleQuality.Stale);
                }

                await Task.Delay(Math.Max(10, _config.PollIntervalMs), token);
                continue;
            }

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
