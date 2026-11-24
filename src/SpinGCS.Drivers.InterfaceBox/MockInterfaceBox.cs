using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SpinGCS.Drivers.InterfaceBox;

public class MockInterfaceBox : IAsyncDisposable, IDisposable
{
    private readonly InterfaceBoxProfile _profile;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _serverTask;
    private readonly Dictionary<int, double> _zeroOffsets = [];

    public int BoundPort { get; private set; }

    public MockInterfaceBox(InterfaceBoxProfile profile)
    {
        _profile = profile;
    }

    public Task StartAsync(int port = 0, CancellationToken ct = default)
    {
        _listener = new TcpListener(IPAddress.Loopback, port);
        _listener.Start();
        BoundPort = ((IPEndPoint)_listener.LocalEndpoint).Port;

        _cts = new CancellationTokenSource();
        _serverTask = Task.Run(() => AcceptClientsLoopAsync(_cts.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    private async Task AcceptClientsLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener != null)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => HandleClientAsync(client, ct), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // listener closed or aborted
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        using (var stream = client.GetStream())
        using (var reader = new StreamReader(stream, Encoding.ASCII))
        using (var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true })
        {
            while (!ct.IsCancellationRequested && client.Connected)
            {
                string? line = await reader.ReadLineAsync(ct);
                if (line == null) break;

                string trimmed = line.Trim();

                // Handshake
                if (trimmed.Equals(_profile.InitHandshakeCommand.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteAsync(_profile.ExpectedHandshakeResponse);
                    continue;
                }

                // Query per channel: e.g. "READ:CH0"
                if (trimmed.StartsWith("READ:CH", StringComparison.OrdinalIgnoreCase))
                {
                    string chStr = trimmed.Substring(7);
                    if (int.TryParse(chStr, out int chIndex))
                    {
                        double baseVal = 10.0 + (chIndex * 1.5);
                        if (_zeroOffsets.TryGetValue(chIndex, out double zeroOffset))
                        {
                            baseVal -= zeroOffset;
                        }
                        // Add deterministic micro displacement: 0.1234
                        double finalVal = baseVal + 0.1234;
                        string response = $"CH{chIndex:D2}:{finalVal.ToString("F4", CultureInfo.InvariantCulture)}\r\n";
                        await writer.WriteAsync(response);
                        continue;
                    }
                }

                // Zero command
                if (trimmed.StartsWith("ZERO:CH", StringComparison.OrdinalIgnoreCase))
                {
                    string chStr = trimmed.Substring(7);
                    if (int.TryParse(chStr, out int chIndex))
                    {
                        _zeroOffsets[chIndex] = 10.0 + (chIndex * 1.5);
                        await writer.WriteAsync("OK:ZERO\r\n");
                        continue;
                    }
                }

                // Default echo / ack
                await writer.WriteAsync("ACK\r\n");
            }
        }
    }

    public async Task StopAsync()
    {
        _cts?.Cancel();
        _listener?.Stop();
        if (_serverTask != null)
        {
            try { await _serverTask; } catch { }
        }
        _cts?.Dispose();
        _cts = null;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        GC.SuppressFinalize(this);
    }

    public void Dispose()
    {
        StopAsync().GetAwaiter().GetResult();
        GC.SuppressFinalize(this);
    }
}
