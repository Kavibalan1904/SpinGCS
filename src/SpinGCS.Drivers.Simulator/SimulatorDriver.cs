using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using SpinGCS.Drivers.Abstractions;

namespace SpinGCS.Drivers.Simulator;

public enum WaveformType
{
    Constant,
    Sine,
    Ramp,
    RandomWalk
}

public enum FaultType
{
    None,
    Timeout,
    Saturation,
    CableBreak,
    Stale
}

public class ChannelSimulationConfig
{
    public WaveformType Waveform { get; set; } = WaveformType.Sine;
    public double Amplitude { get; set; } = 0.5; // mm
    public double FrequencyHz { get; set; } = 0.5; // Hz
    public double Offset { get; set; } = 12.5; // Nominal base
    public double NoiseAmplitude { get; set; } = 0.0005; // 0.5 um noise
    public double DriftRatePerSec { get; set; } // mm/s
    public FaultType ActiveFault { get; set; } = FaultType.None;
}

public class SimulatorConfig
{
    public int ChannelCount { get; set; } = 8;
    public double SampleRateHz { get; set; } = 50.0;
    public int? Seed { get; set; } = 42;
    public Dictionary<string, ChannelSimulationConfig> Channels { get; set; } = [];
}

public class SimulatorDriver : IProbeDriver
{
    public const string DriverIdentifier = "Simulator";
    public string DriverId => DriverIdentifier;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public DeviceStatus Status { get; private set; } = DeviceStatus.Disconnected;
    public event EventHandler<DeviceStatus>? StatusChanged;

    private SimulatorConfig _config = new();
    private Random _random = new(42);
    private CancellationTokenSource? _cts;
    private readonly Dictionary<int, double> _randomWalkPositions = [];
    private DateTime _startTimeUtc;

    public Task ConnectAsync(DeviceConfig config, CancellationToken ct)
    {
        SetStatus(DeviceStatus.Connecting);

        if (!string.IsNullOrWhiteSpace(config.ConnectionJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<SimulatorConfig>(config.ConnectionJson, JsonOptions);
                if (parsed != null) _config = parsed;
            }
            catch
            {
                _config = new SimulatorConfig();
            }
        }

        _random = _config.Seed.HasValue ? new Random(_config.Seed.Value) : new Random();
        _startTimeUtc = DateTime.UtcNow;
        _cts = new CancellationTokenSource();

        for (int i = 0; i < _config.ChannelCount; i++)
        {
            _randomWalkPositions[i] = GetChannelConfig(i).Offset;
        }

        SetStatus(DeviceStatus.Connected);
        return Task.CompletedTask;
    }

    public Task DisconnectAsync(CancellationToken ct)
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        SetStatus(DeviceStatus.Disconnected);
        return Task.CompletedTask;
    }

    public void InjectFault(int inputIndex, FaultType fault)
    {
        var chConfig = GetChannelConfig(inputIndex);
        chConfig.ActiveFault = fault;
    }

    public void ClearFault(int inputIndex)
    {
        InjectFault(inputIndex, FaultType.None);
    }

    public async IAsyncEnumerable<RawSample> StreamAsync(
        int inputIndex,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (Status != DeviceStatus.Connected)
        {
            throw new InvalidOperationException("Simulator is not connected.");
        }

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts?.Token ?? CancellationToken.None);
        double sampleIntervalSec = 1.0 / Math.Max(1.0, _config.SampleRateHz);
        int sampleIntervalMs = (int)Math.Max(1, sampleIntervalSec * 1000.0);

        while (!linkedCts.Token.IsCancellationRequested)
        {
            var sample = GenerateSample(inputIndex);

            var chConfig = GetChannelConfig(inputIndex);
            if (chConfig.ActiveFault == FaultType.Timeout)
            {
                // Timeout fault delays emissions
                await Task.Delay(sampleIntervalMs * 4, linkedCts.Token);
            }
            else
            {
                await Task.Delay(sampleIntervalMs, linkedCts.Token);
            }

            yield return sample;
        }
    }

    public Task<RawSample> ReadOnceAsync(int inputIndex, CancellationToken ct)
    {
        if (Status != DeviceStatus.Connected)
        {
            return Task.FromResult(new RawSample(inputIndex, 0.0, "mm", DateTime.UtcNow, SampleQuality.Fault));
        }

        var sample = GenerateSample(inputIndex);
        return Task.FromResult(sample);
    }

    public RawSample GenerateSample(int inputIndex)
    {
        var chConfig = GetChannelConfig(inputIndex);
        var now = DateTime.UtcNow;
        double elapsedSec = (now - _startTimeUtc).TotalSeconds;

        // Fault handling
        switch (chConfig.ActiveFault)
        {
            case FaultType.CableBreak:
                return new RawSample(inputIndex, 0.0, "mm", now, SampleQuality.Fault);

            case FaultType.Saturation:
                // Hardware limit saturation: > 3.0 mm travel
                return new RawSample(inputIndex, 99.9999, "mm", now, SampleQuality.OutOfRange);

            case FaultType.Timeout:
                return new RawSample(inputIndex, 0.0, "mm", now, SampleQuality.Timeout);

            case FaultType.Stale:
                return new RawSample(inputIndex, chConfig.Offset, "mm", now.AddSeconds(-30), SampleQuality.Stale);

            default:
                break;
        }

        // Base waveform calculation
        double val = chConfig.Offset;
        switch (chConfig.Waveform)
        {
            case WaveformType.Sine:
                val += chConfig.Amplitude * Math.Sin(2.0 * Math.PI * chConfig.FrequencyHz * elapsedSec);
                break;

            case WaveformType.Ramp:
                double period = chConfig.FrequencyHz > 0 ? (1.0 / chConfig.FrequencyHz) : 1.0;
                double fraction = (elapsedSec % period) / period;
                val += chConfig.Amplitude * fraction;
                break;

            case WaveformType.RandomWalk:
                if (!_randomWalkPositions.TryGetValue(inputIndex, out var currentPos))
                {
                    currentPos = chConfig.Offset;
                }
                double step = (_random.NextDouble() * 2.0 - 1.0) * chConfig.Amplitude * 0.05;
                currentPos += step;
                _randomWalkPositions[inputIndex] = currentPos;
                val = currentPos;
                break;

            case WaveformType.Constant:
            default:
                break;
        }

        // Add Noise (Gaussian approximation via Central Limit Theorem)
        if (chConfig.NoiseAmplitude > 0)
        {
            double uniformSum = 0.0;
            for (int k = 0; k < 6; k++) uniformSum += _random.NextDouble();
            double gaussianNorm = (uniformSum - 3.0) / 1.732;
            val += gaussianNorm * chConfig.NoiseAmplitude;
        }

        // Add Linear Drift
        if (chConfig.DriftRatePerSec != 0)
        {
            val += chConfig.DriftRatePerSec * elapsedSec;
        }

        return new RawSample(inputIndex, val, "mm", now, SampleQuality.Good);
    }

    private ChannelSimulationConfig GetChannelConfig(int inputIndex)
    {
        string key = inputIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!_config.Channels.TryGetValue(key, out var channelConfig))
        {
            channelConfig = new ChannelSimulationConfig
            {
                Waveform = WaveformType.Sine,
                Offset = 10.0 + inputIndex * 2.0,
                Amplitude = 0.25,
                FrequencyHz = 0.2 + (inputIndex * 0.1)
            };
            _config.Channels[key] = channelConfig;
        }
        return channelConfig;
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
        GC.SuppressFinalize(this);
    }
}
