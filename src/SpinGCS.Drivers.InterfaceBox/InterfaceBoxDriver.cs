using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SpinGCS.Drivers.Abstractions;

namespace SpinGCS.Drivers.InterfaceBox;

public enum TrafficDirection
{
    Tx,
    Rx
}

public readonly record struct RawTrafficLogEntry(
    TrafficDirection Direction,
    DateTime TimestampUtc,
    int Length,
    string AsciiData,
    string HexData);

public class InterfaceBoxDriver : IProbeDriver
{
    public const string DriverIdentifier = "InterfaceBox";
    public string DriverId => DriverIdentifier;

    public DeviceStatus Status { get; private set; } = DeviceStatus.Disconnected;
    public event EventHandler<DeviceStatus>? StatusChanged;
    public event EventHandler<RawTrafficLogEntry>? RawTrafficLogged;

    private InterfaceBoxProfile _profile = new();
    private ITransportAdapter? _transport;
    private CancellationTokenSource? _cts;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public InterfaceBoxProfile Profile => _profile;

    public async Task ConnectAsync(DeviceConfig config, CancellationToken ct)
    {
        SetStatus(DeviceStatus.Connecting);

        if (!string.IsNullOrWhiteSpace(config.ConnectionJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<InterfaceBoxProfile>(config.ConnectionJson);
                if (parsed != null) _profile = parsed;
            }
            catch
            {
                _profile = new InterfaceBoxProfile();
            }
        }

        _transport = _profile.Transport switch
        {
            TransportType.Serial or TransportType.VirtualCom => new SerialTransportAdapter(),
            _ => new TcpTransportAdapter()
        };

        _cts = new CancellationTokenSource();

        try
        {
            await _transport.ConnectAsync(_profile, ct);

            // Execute handshake if configured
            if (!string.IsNullOrEmpty(_profile.InitHandshakeCommand))
            {
                byte[] initBytes = Encoding.ASCII.GetBytes(_profile.InitHandshakeCommand);
                LogTraffic(TrafficDirection.Tx, initBytes);
                await _transport.SendAsync(initBytes, 0, initBytes.Length, ct);

                string response = await _transport.ReadLineAsync(_profile.Terminator, ct);
                LogTraffic(TrafficDirection.Rx, Encoding.ASCII.GetBytes(response + _profile.Terminator));
            }

            SetStatus(DeviceStatus.Connected);
        }
        catch
        {
            SetStatus(DeviceStatus.Fault);
        }
    }

    public async Task DisconnectAsync(CancellationToken ct)
    {
        _cts?.Cancel();
        await _lock.WaitAsync(ct);
        try
        {
            if (_transport != null)
            {
                await _transport.DisconnectAsync(ct);
                await _transport.DisposeAsync();
                _transport = null;
            }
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

        int backoffMs = 100;
        const int maxBackoffMs = 5000;

        while (!token.IsCancellationRequested)
        {
            RawSample sample;
            try
            {
                sample = await ReadChannelSampleAsync(inputIndex, token);
                backoffMs = 100;
            }
            catch
            {
                sample = new RawSample(inputIndex, 0.0, _profile.Unit, DateTime.UtcNow, SampleQuality.Fault);
                SetStatus(DeviceStatus.Fault);

                await Task.Delay(backoffMs, token);
                backoffMs = Math.Min(maxBackoffMs, backoffMs * 2);

                if (_transport != null && !_transport.IsConnected)
                {
                    try { await _transport.ConnectAsync(_profile, token); SetStatus(DeviceStatus.Connected); } catch { }
                }
            }

            yield return sample;
            await Task.Delay(20, token); // 50 Hz default scan
        }
    }

    public Task<RawSample> ReadOnceAsync(int inputIndex, CancellationToken ct)
    {
        return ReadChannelSampleAsync(inputIndex, ct);
    }

    private async Task<RawSample> ReadChannelSampleAsync(int inputIndex, CancellationToken ct)
    {
        if (_transport == null || !_transport.IsConnected)
        {
            return new RawSample(inputIndex, 0.0, _profile.Unit, DateTime.UtcNow, SampleQuality.Fault);
        }

        await _lock.WaitAsync(ct);
        try
        {
            string req = _profile.RequestFormatPerInput.Replace("{index}", inputIndex.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
            byte[] reqBytes = Encoding.ASCII.GetBytes(req);
            LogTraffic(TrafficDirection.Tx, reqBytes);
            await _transport.SendAsync(reqBytes, 0, reqBytes.Length, ct);

            string line = await _transport.ReadLineAsync(_profile.Terminator, ct);
            byte[] rxBytes = Encoding.ASCII.GetBytes(line + _profile.Terminator);
            LogTraffic(TrafficDirection.Rx, rxBytes);

            if (TryParseLine(line, _profile, out double parsedVal))
            {
                return new RawSample(inputIndex, parsedVal, _profile.Unit, DateTime.UtcNow, SampleQuality.Good);
            }

            return new RawSample(inputIndex, 0.0, _profile.Unit, DateTime.UtcNow, SampleQuality.Fault);
        }
        finally
        {
            _lock.Release();
        }
    }

    public static bool TryParseLine(string rawLine, InterfaceBoxProfile profile, out double parsedValue)
    {
        parsedValue = 0.0;
        if (string.IsNullOrWhiteSpace(rawLine)) return false;

        string trimmed = rawLine.Trim();

        if (profile.Parser == ParserType.Regex && !string.IsNullOrEmpty(profile.RegexPattern))
        {
            try
            {
                var match = Regex.Match(trimmed, profile.RegexPattern, RegexOptions.None, TimeSpan.FromMilliseconds(100));
                if (match.Success)
                {
                    string valStr = match.Groups["val"].Success ? match.Groups["val"].Value : match.Value;
                    if (double.TryParse(valStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
                    {
                        parsedValue = profile.OutputIsEngineeringUnits ? val : (val * profile.ScaleToMm);
                        return true;
                    }
                }
            }
            catch (Exception ex) when (ex is ArgumentException or RegexMatchTimeoutException)
            {
                return false;
            }
            return false;
        }

        if (profile.Parser == ParserType.ByteOffset && profile.ByteOffsetLength > 0 &&
            profile.ByteOffsetStart + profile.ByteOffsetLength <= trimmed.Length)
        {
            string sub = trimmed.Substring(profile.ByteOffsetStart, profile.ByteOffsetLength).Trim();
            if (double.TryParse(sub, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                parsedValue = profile.OutputIsEngineeringUnits ? val : (val * profile.ScaleToMm);
                return true;
            }
            return false;
        }

        return false;
    }

    private void LogTraffic(TrafficDirection direction, ReadOnlySpan<byte> data)
    {
        string hex = Convert.ToHexString(data);
        string ascii = Encoding.ASCII.GetString(data).Replace("\r", "\\r").Replace("\n", "\\n");
        var entry = new RawTrafficLogEntry(direction, DateTime.UtcNow, data.Length, ascii, hex);
        RawTrafficLogged?.Invoke(this, entry);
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
