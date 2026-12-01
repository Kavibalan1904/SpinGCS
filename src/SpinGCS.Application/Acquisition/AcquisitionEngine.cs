using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using SpinGCS.Application.Processing;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Drivers.Abstractions;
using DomainChannel = SpinGCS.Domain.Entities.Channel;

namespace SpinGCS.Application.Acquisition;

public class AcquisitionEngine : IAcquisitionEngine
{
    private readonly IProbeDriverFactory _driverFactory;
    private readonly ILogger<AcquisitionEngine> _logger;

    private readonly Dictionary<int, IProbeDriver> _activeDrivers = [];
    private readonly Dictionary<int, ChannelWorker> _channelWorkers = [];
    private readonly SemaphoreSlim _stateLock = new(1, 1);
    private CancellationTokenSource? _engineCts;

    public bool IsRunning { get; private set; }

    public AcquisitionEngine(
        IProbeDriverFactory driverFactory,
        ILogger<AcquisitionEngine> logger)
    {
        _driverFactory = driverFactory;
        _logger = logger;
    }

    public async Task StartAsync(
        IEnumerable<Device> devices,
        IEnumerable<DomainChannel> channels,
        IEnumerable<Calibration> calibrations,
        CancellationToken ct = default)
    {
        await _stateLock.WaitAsync(ct);
        try
        {
            if (IsRunning) await StopInternalAsync();

            _engineCts = new CancellationTokenSource();
            var engineToken = _engineCts.Token;

            var calMap = calibrations
                .Where(c => c.IsActive)
                .GroupBy(c => c.ChannelId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.TimestampUtc).First());

            // 1. Connect physical devices
            foreach (var dev in devices.Where(d => d.Enabled))
            {
                var driver = _driverFactory.CreateDriver(dev.DriverId);
                var config = new DeviceConfig(dev.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), dev.Name, dev.ConnectionJson);
                await driver.ConnectAsync(config, engineToken);
                _activeDrivers[dev.Id] = driver;
            }

            // 2. Start independent channel acquisition workers
            foreach (var ch in channels)
            {
                if (!_activeDrivers.TryGetValue(ch.DeviceId, out var driver))
                {
                    _logger.LogWarning("Channel {ChannelId} ({Name}) device {DeviceId} is not connected.", ch.Id, ch.Name, ch.DeviceId);
                    continue;
                }

                calMap.TryGetValue(ch.Id, out var cal);
                var worker = new ChannelWorker(ch, cal, driver, _logger);
                worker.Start(engineToken);
                _channelWorkers[ch.Id] = worker;
            }

            IsRunning = true;
            _logger.LogInformation("Acquisition engine started with {ChannelCount} active channels across {DeviceCount} devices.",
                _channelWorkers.Count, _activeDrivers.Count);
        }
        finally
        {
            _stateLock.Release();
        }
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        await _stateLock.WaitAsync(ct);
        try
        {
            await StopInternalAsync();
        }
        finally
        {
            _stateLock.Release();
        }
    }

    private async Task StopInternalAsync()
    {
        _engineCts?.Cancel();

        foreach (var worker in _channelWorkers.Values)
        {
            await worker.StopAsync();
        }
        _channelWorkers.Clear();

        foreach (var driver in _activeDrivers.Values)
        {
            await driver.DisconnectAsync(CancellationToken.None);
            await driver.DisposeAsync();
        }
        _activeDrivers.Clear();

        _engineCts?.Dispose();
        _engineCts = null;
        IsRunning = false;
        _logger.LogInformation("Acquisition engine stopped cleanly.");
    }

    public ChannelReading GetLatestReading(int channelId)
    {
        if (_channelWorkers.TryGetValue(channelId, out var worker))
        {
            return worker.LatestReading;
        }

        return new ChannelReading(
            channelId, 0, 0, "Unknown", 0.0, 0.0, 0m, "mm", DateTime.UtcNow,
            SampleQuality.Fault, true, null);
    }

    public IReadOnlyList<ChannelReading> GetAllLatestReadings()
    {
        var workers = _channelWorkers.Values;
        var readings = new List<ChannelReading>(workers.Count);
        foreach (var w in workers)
        {
            readings.Add(w.LatestReading);
        }
        return readings;
    }

    public IAsyncEnumerable<ChannelReading> StreamChannelAsync(int channelId, CancellationToken ct)
    {
        if (_channelWorkers.TryGetValue(channelId, out var worker))
        {
            return worker.Reader.ReadAllAsync(ct);
        }

        throw new KeyNotFoundException($"Channel ID {channelId} is not active in acquisition engine.");
    }

    public void TriggerHold(int channelId)
    {
        if (_channelWorkers.TryGetValue(channelId, out var worker))
        {
            worker.ReadingModeProcessor.StartCycle();
        }
    }

    public void ResetReadingCycle(int channelId)
    {
        if (_channelWorkers.TryGetValue(channelId, out var worker))
        {
            worker.ReadingModeProcessor.Reset();
            worker.ReadingModeProcessor.StartCycle();
        }
    }

    public void ResetAllCycles()
    {
        foreach (var worker in _channelWorkers.Values)
        {
            worker.ReadingModeProcessor.Reset();
            worker.ReadingModeProcessor.StartCycle();
        }
    }

    public void UpdateChannelCalibration(int channelId, double gain, double offset, string? linearityTableJson = null)
    {
        if (_channelWorkers.TryGetValue(channelId, out var worker))
        {
            worker.UpdateCalibration(gain, offset, linearityTableJson);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _stateLock.Dispose();
        GC.SuppressFinalize(this);
    }

    private sealed record LinearityPointEntry(double RawValue, double ErrorCorrection);

    private sealed class ChannelWorker
    {
        private readonly DomainChannel _channel;
        private readonly string _unitsString;
        private double _gain;
        private double _offset;
        private LinearityPointEntry[]? _linearityTable;
        private readonly IProbeDriver _driver;
        private readonly ILogger _logger;
        private readonly System.Threading.Channels.Channel<ChannelReading> _queue;
        private readonly IFilter _filter;
        private double? _lastGoodValue;
        private Task? _workerTask;

        public ReadingModeProcessor ReadingModeProcessor { get; }
        public ChannelReader<ChannelReading> Reader => _queue.Reader;
        public ChannelReading LatestReading { get; private set; }

        public ChannelWorker(
            DomainChannel channel,
            Calibration? calibration,
            IProbeDriver driver,
            ILogger logger)
        {
            _channel = channel;
            _unitsString = channel.Units.ToString();
            _gain = calibration?.Gain ?? 1.0;
            _offset = calibration?.Offset ?? 0.0;
            _linearityTable = ParseLinearityTable(calibration?.LinearityTableJson);
            _driver = driver;
            _logger = logger;

            // Bounded queue of 1024 items: DropOldest so a slow consumer never stalls hardware acquisition
            var options = new BoundedChannelOptions(1024)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleWriter = true,
                SingleReader = false
            };
            _queue = System.Threading.Channels.Channel.CreateBounded<ChannelReading>(options);

            _filter = FilterFactory.Create(channel.FilterType, channel.FilterWindow);
            ReadingModeProcessor = new ReadingModeProcessor(channel.ReadingMode);

            LatestReading = new ChannelReading(
                _channel.Id, _channel.DeviceId, _channel.InputIndex, _channel.Name,
                0.0, 0.0, 0m, _unitsString, DateTime.UtcNow,
                SampleQuality.Stale, false, null);
        }

        public void Start(CancellationToken ct)
        {
            _workerTask = Task.Run(() => AcquisitionLoopAsync(ct), CancellationToken.None);
        }

        public async Task StopAsync()
        {
            _queue.Writer.TryComplete();
            if (_workerTask != null)
            {
                try { await _workerTask; } catch { }
            }
        }

        public void UpdateCalibration(double gain, double offset, string? linearityTableJson = null)
        {
            Volatile.Write(ref _gain, gain);
            Volatile.Write(ref _offset, offset);
            Volatile.Write(ref _linearityTable, ParseLinearityTable(linearityTableJson));
        }

        private static LinearityPointEntry[]? ParseLinearityTable(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                var parsed = JsonSerializer.Deserialize<List<LinearityPointEntry>>(json);
                if (parsed == null || parsed.Count < 2) return null;
                return parsed.OrderBy(p => p.RawValue).ToArray();
            }
            catch
            {
                return null;
            }
        }

        private static double ApplyLinearityCorrection(double rawValue, double nominalEng, LinearityPointEntry[]? table)
        {
            if (table == null || table.Length < 2) return nominalEng;

            if (rawValue <= table[0].RawValue)
            {
                return nominalEng - table[0].ErrorCorrection;
            }
            if (rawValue >= table[^1].RawValue)
            {
                return nominalEng - table[^1].ErrorCorrection;
            }

            int low = 0;
            int high = table.Length - 1;
            while (low <= high)
            {
                int mid = (low + high) / 2;
                if (table[mid].RawValue < rawValue) low = mid + 1;
                else high = mid - 1;
            }
            int idx = Math.Max(0, low - 1);
            var p0 = table[idx];
            var p1 = table[idx + 1];
            double span = p1.RawValue - p0.RawValue;
            double t = Math.Abs(span) > 1e-12 ? (rawValue - p0.RawValue) / span : 0.0;
            double error = p0.ErrorCorrection + t * (p1.ErrorCorrection - p0.ErrorCorrection);
            return nominalEng - error;
        }

        private async Task AcquisitionLoopAsync(CancellationToken ct)
        {
            try
            {
                await foreach (var raw in _driver.StreamAsync(_channel.InputIndex, ct))
                {
                    double gain = Volatile.Read(ref _gain);
                    double offset = Volatile.Read(ref _offset);
                    var table = Volatile.Read(ref _linearityTable);
                    bool isFault = raw.Quality != SampleQuality.Good;

                    if (isFault)
                    {
                        _logger.LogWarning("Channel {ChannelId} ({ChannelName}) fault: {Quality}", _channel.Id, _channel.Name, raw.Quality);

                        var faultReading = new ChannelReading(
                            _channel.Id,
                            _channel.DeviceId,
                            _channel.InputIndex,
                            _channel.Name,
                            raw.RawValue,
                            _lastGoodValue ?? 0.0,
                            (decimal)(_lastGoodValue ?? 0.0),
                            _unitsString,
                            raw.TimestampUtc,
                            raw.Quality,
                            IsFaulted: true,
                            LastGoodValue: _lastGoodValue);

                        LatestReading = faultReading;
                        _queue.Writer.TryWrite(faultReading);
                        continue;
                    }

                    // 1. Gain & Offset conversion + optional piecewise linearity correction
                    double converted = ApplyLinearityCorrection(raw.RawValue, gain * (raw.RawValue - offset), table);

                    // 2. Digital Filtering
                    double filtered = _filter.Process(converted);

                    // 3. Reading Mode Processing (Instant / Hold / Min / Max / TIR)
                    double finalValue = ReadingModeProcessor.Process(filtered, raw.TimestampUtc);

                    // 4. Decimal presentation rounding (MidpointRounding.AwayFromZero)
                    decimal displayVal = Math.Round((decimal)finalValue, _channel.DecimalPlaces, MidpointRounding.AwayFromZero);

                    _lastGoodValue = finalValue;

                    var reading = new ChannelReading(
                        _channel.Id,
                        _channel.DeviceId,
                        _channel.InputIndex,
                        _channel.Name,
                        raw.RawValue,
                        finalValue,
                        displayVal,
                        _unitsString,
                        raw.TimestampUtc,
                        SampleQuality.Good,
                        IsFaulted: false,
                        LastGoodValue: _lastGoodValue);

                    LatestReading = reading;
                    _queue.Writer.TryWrite(reading);
                }
            }
            catch (OperationCanceledException)
            {
                // Engine stopping
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in Channel {ChannelId} worker loop.", _channel.Id);
                LatestReading = new ChannelReading(
                    _channel.Id, _channel.DeviceId, _channel.InputIndex, _channel.Name,
                    0.0, _lastGoodValue ?? 0.0, (decimal)(_lastGoodValue ?? 0.0), _unitsString,
                    DateTime.UtcNow, SampleQuality.Fault, IsFaulted: true, LastGoodValue: _lastGoodValue);
            }
        }
    }
}
