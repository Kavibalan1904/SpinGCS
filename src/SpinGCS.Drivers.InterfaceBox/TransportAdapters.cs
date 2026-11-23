using System.IO.Ports;
using System.Net.Sockets;
using System.Text;

namespace SpinGCS.Drivers.InterfaceBox;

public interface ITransportAdapter : IAsyncDisposable
{
    bool IsConnected { get; }
    Task ConnectAsync(InterfaceBoxProfile profile, CancellationToken ct);
    Task DisconnectAsync(CancellationToken ct);
    Task<int> SendAsync(byte[] buffer, int offset, int count, CancellationToken ct);
    Task<int> ReceiveAsync(byte[] buffer, int offset, int count, CancellationToken ct);
    Task<string> ReadLineAsync(string terminator, CancellationToken ct);
}

public class TcpTransportAdapter : ITransportAdapter
{
    private TcpClient? _tcpClient;
    private NetworkStream? _stream;
    private readonly StringBuilder _lineBuffer = new();

    public bool IsConnected => _tcpClient?.Connected == true && _stream != null;

    public async Task ConnectAsync(InterfaceBoxProfile profile, CancellationToken ct)
    {
        _tcpClient?.Dispose();
        _tcpClient = new TcpClient();
        await _tcpClient.ConnectAsync(profile.Host, profile.Port, ct);
        _stream = _tcpClient.GetStream();
    }

    public Task DisconnectAsync(CancellationToken ct)
    {
        _stream?.Dispose();
        _stream = null;
        _tcpClient?.Dispose();
        _tcpClient = null;
        return Task.CompletedTask;
    }

    public async Task<int> SendAsync(byte[] buffer, int offset, int count, CancellationToken ct)
    {
        if (_stream == null) throw new InvalidOperationException("TCP stream not connected");
        await _stream.WriteAsync(buffer.AsMemory(offset, count), ct);
        await _stream.FlushAsync(ct);
        return count;
    }

    public async Task<int> ReceiveAsync(byte[] buffer, int offset, int count, CancellationToken ct)
    {
        if (_stream == null) throw new InvalidOperationException("TCP stream not connected");
        return await _stream.ReadAsync(buffer.AsMemory(offset, count), ct);
    }

    public async Task<string> ReadLineAsync(string terminator, CancellationToken ct)
    {
        if (_stream == null) throw new InvalidOperationException("TCP stream not connected");
        byte[] readBuf = new byte[1];

        while (!ct.IsCancellationRequested)
        {
            int read = await _stream.ReadAsync(readBuf.AsMemory(0, 1), ct);
            if (read == 0) break;

            char ch = (char)readBuf[0];
            _lineBuffer.Append(ch);

            string current = _lineBuffer.ToString();
            if (current.EndsWith(terminator, StringComparison.Ordinal))
            {
                _lineBuffer.Clear();
                return current.Substring(0, current.Length - terminator.Length);
            }
        }

        return _lineBuffer.ToString();
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync(CancellationToken.None);
        GC.SuppressFinalize(this);
    }
}

public class SerialTransportAdapter : ITransportAdapter
{
    private SerialPort? _serialPort;

    public bool IsConnected => _serialPort?.IsOpen == true;

    public Task ConnectAsync(InterfaceBoxProfile profile, CancellationToken ct)
    {
        _serialPort?.Dispose();
        _serialPort = new SerialPort(profile.ComPort, profile.BaudRate)
        {
            DataBits = profile.DataBits,
            ReadTimeout = profile.TimeoutMs,
            WriteTimeout = profile.TimeoutMs,
            NewLine = profile.Terminator
        };
        _serialPort.Open();
        return Task.CompletedTask;
    }

    public Task DisconnectAsync(CancellationToken ct)
    {
        if (_serialPort?.IsOpen == true)
        {
            _serialPort.Close();
        }
        _serialPort?.Dispose();
        _serialPort = null;
        return Task.CompletedTask;
    }

    public Task<int> SendAsync(byte[] buffer, int offset, int count, CancellationToken ct)
    {
        if (_serialPort == null || !_serialPort.IsOpen) throw new InvalidOperationException("Serial port not open");
        _serialPort.Write(buffer, offset, count);
        return Task.FromResult(count);
    }

    public async Task<int> ReceiveAsync(byte[] buffer, int offset, int count, CancellationToken ct)
    {
        if (_serialPort == null || !_serialPort.IsOpen) throw new InvalidOperationException("Serial port not open");
        return await Task.Run(() => _serialPort.Read(buffer, offset, count), ct);
    }

    public async Task<string> ReadLineAsync(string terminator, CancellationToken ct)
    {
        if (_serialPort == null || !_serialPort.IsOpen) throw new InvalidOperationException("Serial port not open");
        return await Task.Run(() => _serialPort.ReadLine(), ct);
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync(CancellationToken.None);
        GC.SuppressFinalize(this);
    }
}
