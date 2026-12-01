using System.Collections.ObjectModel;
using System.Globalization;
using System.IO.Ports;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SpinGCS.Application.Acquisition;
using SpinGCS.Application.Devices;
using SpinGCS.Application.Services;
using SpinGCS.Domain.Common;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Drivers.InterfaceBox;
using SpinGCS.Drivers.SerialAscii;
using SpinGCS.Infrastructure.Persistence;

namespace SpinGCS.App.ViewModels.Pages;

public partial class DevicesViewModel : ViewModelBase, IDisposable
{
    private readonly IDeviceManagementService? _deviceManagementService;
    private readonly IAppSessionService? _sessionService;
    private readonly IAcquisitionEngine? _acquisitionEngine;
    private readonly IServiceScopeFactory? _scopeFactory;
    private MockInterfaceBox? _mockBox;
    private bool _disposed;

    public override string Title => "Hardware Devices, Channels & Protocol Analyser";

    // Serial / USB COM Port Detection & Live Connection
    public ObservableCollection<string> AvailableComPorts { get; } = [];
    public int[] AvailableBaudRates { get; } = [9600, 19200, 38400, 57600, 115200, 230400];

    [ObservableProperty]
    private string _selectedComPort = string.Empty;

    [ObservableProperty]
    private int _selectedBaudRate = 9600;

    [ObservableProperty]
    private string _serialPollCommand = string.Empty;

    [ObservableProperty]
    private string _serialRegexPattern = @"(?<val>[-+]?\d*\.?\d+)";

    [ObservableProperty]
    private string _serialConnectionStatus = "Click 'Scan Ports' to detect USB Serial probe (e.g. COM7).";

    [ObservableProperty]
    private bool _isSniffingPort;

    // Devices & Channels
    public ObservableCollection<Device> DevicesList { get; } = [];
    public ObservableCollection<Channel> ChannelsList { get; } = [];

    [ObservableProperty]
    private Device? _selectedDevice;

    [ObservableProperty]
    private Channel? _selectedChannel;

    // Channel Editing Properties
    [ObservableProperty]
    private string _editingChannelName = "New Channel";

    [ObservableProperty]
    private int _editingInputIndex;

    [ObservableProperty]
    private ChannelUnit _editingUnit = ChannelUnit.Mm;

    [ObservableProperty]
    private int _editingDecimalPlaces = 3;

    [ObservableProperty]
    private FilterType _editingFilterType = FilterType.None;

    [ObservableProperty]
    private int _editingFilterWindow = 5;

    [ObservableProperty]
    private double _editingSampleRateHz = 50.0;

    [ObservableProperty]
    private ReadingMode _editingReadingMode = ReadingMode.Instant;

    // Live Signal Test Results
    [ObservableProperty]
    private string _signalTestStatus = "Ready to test probe signal";

    [ObservableProperty]
    private string _signalTestValue = "--.---";

    [ObservableProperty]
    private bool _isSignalTestSuccess;

    // Protocol Analyser / Mock Box properties
    [ObservableProperty]
    private string _testInputText = "CH00:+12.4985\r\n";

    [ObservableProperty]
    private string _testParseResult = "Awaiting parse test...";

    [ObservableProperty]
    private bool _isTestSuccess;

    [ObservableProperty]
    private string _mockBoxStatusText = "Mock Box: Stopped";

    [ObservableProperty]
    private bool _isMockBoxRunning;

    [ObservableProperty]
    private int _mockBoxPort = 55555;

    public ObservableCollection<RawTrafficLogEntry> TrafficLogs { get; } = [];

    public InterfaceBoxProfile ActiveProfile { get; } = new();

    public DevicesViewModel()
    {
    }

    public DevicesViewModel(
        IDeviceManagementService deviceManagementService,
        IAppSessionService sessionService,
        IAcquisitionEngine? acquisitionEngine = null,
        IServiceScopeFactory? scopeFactory = null)
    {
        _deviceManagementService = deviceManagementService;
        _sessionService = sessionService;
        _acquisitionEngine = acquisitionEngine;
        _scopeFactory = scopeFactory;

        RefreshComPorts();
        _ = LoadDevicesAsync();
    }

    [RelayCommand]
    public void RefreshComPorts()
    {
        try
        {
            var ports = SerialPort.GetPortNames().OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
            AvailableComPorts.Clear();
            foreach (var p in ports)
            {
                AvailableComPorts.Add(p);
            }

            if (ports.Count > 0)
            {
                if (string.IsNullOrWhiteSpace(SelectedComPort) || !ports.Contains(SelectedComPort))
                {
                    SelectedComPort = ports.FirstOrDefault(p => p.Equals("COM7", StringComparison.OrdinalIgnoreCase)) ?? ports[0];
                }
                SerialConnectionStatus = $"Detected {ports.Count} COM port(s): {string.Join(", ", ports)}.";
            }
            else
            {
                SelectedComPort = string.Empty;
                SerialConnectionStatus = "No COM ports detected. Check USB/FTDI cable.";
            }
        }
        catch (Exception ex)
        {
            SerialConnectionStatus = $"Port scan error: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task SniffComPortAsync()
    {
        if (string.IsNullOrWhiteSpace(SelectedComPort))
        {
            SerialConnectionStatus = "Select a COM port first (click Scan Ports).";
            return;
        }

        if (IsSniffingPort) return;
        IsSniffingPort = true;
        SerialConnectionStatus = $"Listening on {SelectedComPort} @ {SelectedBaudRate} baud for 2s...";

        try
        {
            if (_acquisitionEngine != null)
            {
                await _acquisitionEngine.StopAsync();
            }

            bool receivedAny = false;
            await Task.Run(async () =>
            {
                using var port = new SerialPort(SelectedComPort, SelectedBaudRate, Parity.None, 8, StopBits.One)
                {
                    ReadTimeout = 500,
                    WriteTimeout = 500
                };
                port.Open();

                if (!string.IsNullOrWhiteSpace(SerialPollCommand))
                {
                    string cmd = SerialPollCommand + "\r\n";
                    byte[] txBytes = Encoding.ASCII.GetBytes(cmd);
                    string txHex = BitConverter.ToString(txBytes).Replace("-", " ");
                    System.Windows.Application.Current?.Dispatcher.Invoke(() =>
                        LogTraffic(TrafficDirection.Tx, cmd.Replace("\r", "\\r").Replace("\n", "\\n"), txHex));
                    port.Write(cmd);
                }

                var deadline = DateTime.UtcNow.AddSeconds(2);
                while (DateTime.UtcNow < deadline)
                {
                    int available = port.BytesToRead;
                    if (available > 0)
                    {
                        byte[] buf = new byte[available];
                        int read = port.Read(buf, 0, available);
                        if (read > 0)
                        {
                            receivedAny = true;
                            string ascii = Encoding.ASCII.GetString(buf, 0, read)
                                .Replace("\r", "\\r")
                                .Replace("\n", "\\n");
                            string hex = BitConverter.ToString(buf, 0, read).Replace("-", " ");
                            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
                                LogTraffic(TrafficDirection.Rx, ascii, hex));
                        }
                    }
                    await Task.Delay(50);
                }
            });

            SerialConnectionStatus = receivedAny
                ? $"Received data from {SelectedComPort} @ {SelectedBaudRate} baud! Check Traffic Stream on the right."
                : $"Opened {SelectedComPort} @ {SelectedBaudRate} OK, but 0 bytes arrived in 2s. Try another Baud Rate or Poll Command (e.g. ?).";
        }
        catch (Exception ex)
        {
            SerialConnectionStatus = $"COM Port error ({SelectedComPort}): {ex.Message}";
        }
        finally
        {
            IsSniffingPort = false;
        }
    }

    [RelayCommand]
    public async Task ConnectComPortAsync()
    {
        if (string.IsNullOrWhiteSpace(SelectedComPort))
        {
            SerialConnectionStatus = "Select a COM port first (click Scan Ports).";
            return;
        }

        if (_deviceManagementService == null || _scopeFactory == null || _acquisitionEngine == null)
        {
            SerialConnectionStatus = "Device services unavailable.";
            return;
        }

        try
        {
            SerialConnectionStatus = $"Connecting {SelectedComPort} @ {SelectedBaudRate} baud...";
            await _acquisitionEngine.StopAsync();

            var cfg = new SerialAsciiConfig
            {
                PortName = SelectedComPort,
                BaudRate = SelectedBaudRate,
                DataBits = 8,
                Parity = "None",
                StopBits = "One",
                Terminator = "\r\n",
                Mode = string.IsNullOrWhiteSpace(SerialPollCommand)
                    ? SerialMode.FreeRunningStream
                    : SerialMode.PolledRequestResponse,
                PollIntervalMs = 20,
                Channels = Enumerable.Range(0, 8).Select(i => new SerialChannelConfig
                {
                    InputIndex = i,
                    RequestCommand = string.IsNullOrWhiteSpace(SerialPollCommand) ? string.Empty : SerialPollCommand + "\r\n",
                    RegexPattern = SerialRegexPattern,
                    Scale = 1.0,
                    Offset = 0.0,
                    Unit = "mm"
                }).ToList()
            };

            int userId = _sessionService?.CurrentUser?.Id ?? 1;
            var primaryDevice = SelectedDevice ?? DevicesList.FirstOrDefault();
            if (primaryDevice != null)
            {
                primaryDevice.Name = $"USB Serial Probe ({SelectedComPort})";
                primaryDevice.DriverId = SerialAsciiDriver.DriverIdentifier;
                primaryDevice.ConnectionJson = JsonSerializer.Serialize(cfg);
                primaryDevice.Enabled = true;
                await _deviceManagementService.SaveDeviceAsync(primaryDevice, userId);
            }

            using (var scope = _scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<SpinGcsDbContext>();
                var devices = await db.Devices.Where(d => d.Enabled).ToListAsync();
                var channels = await db.Channels.ToListAsync();
                var calibrations = await db.Calibrations.Where(c => c.IsActive).ToListAsync();
                await _acquisitionEngine.StartAsync(devices, channels, calibrations);
            }

            await LoadDevicesAsync();
            SerialConnectionStatus = $"Connected {SelectedComPort} @ {SelectedBaudRate} baud to Live Measure!";
        }
        catch (Exception ex)
        {
            SerialConnectionStatus = $"Failed to connect {SelectedComPort}: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task SwitchToSimulatorAsync()
    {
        if (_deviceManagementService == null || _scopeFactory == null || _acquisitionEngine == null) return;

        try
        {
            await _acquisitionEngine.StopAsync();
            int userId = _sessionService?.CurrentUser?.Id ?? 1;
            var primaryDevice = SelectedDevice ?? DevicesList.FirstOrDefault();
            if (primaryDevice != null)
            {
                primaryDevice.Name = "Simulator Probe Bus (8-Ch)";
                primaryDevice.DriverId = "Simulator";
                primaryDevice.ConnectionJson = "{}";
                primaryDevice.Enabled = true;
                await _deviceManagementService.SaveDeviceAsync(primaryDevice, userId);
            }

            using (var scope = _scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<SpinGcsDbContext>();
                var devices = await db.Devices.Where(d => d.Enabled).ToListAsync();
                var channels = await db.Channels.ToListAsync();
                var calibrations = await db.Calibrations.Where(c => c.IsActive).ToListAsync();
                await _acquisitionEngine.StartAsync(devices, channels, calibrations);
            }

            await LoadDevicesAsync();
            SerialConnectionStatus = "Switched back to built-in Simulator.";
        }
        catch (Exception ex)
        {
            SerialConnectionStatus = $"Switch error: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task LoadDevicesAsync()
    {
        if (_deviceManagementService == null) return;
        try
        {
            var devs = await _deviceManagementService.GetDevicesAsync();
            DevicesList.Clear();
            foreach (var d in devs)
            {
                DevicesList.Add(d);
            }

            if (SelectedDevice == null && DevicesList.Count > 0)
            {
                SelectedDevice = DevicesList[0];
            }

            // Restore remembered Serial COM port & baud rate from persisted device configuration
            var serialDev = SelectedDevice ?? DevicesList.FirstOrDefault(d => d.DriverId == SerialAsciiDriver.DriverIdentifier);
            if (serialDev != null &&
                serialDev.DriverId == SerialAsciiDriver.DriverIdentifier &&
                !string.IsNullOrWhiteSpace(serialDev.ConnectionJson))
            {
                try
                {
                    var cfg = JsonSerializer.Deserialize<SerialAsciiConfig>(serialDev.ConnectionJson);
                    if (cfg != null)
                    {
                        if (!string.IsNullOrWhiteSpace(cfg.PortName))
                        {
                            if (!AvailableComPorts.Contains(cfg.PortName))
                            {
                                AvailableComPorts.Add(cfg.PortName);
                            }
                            SelectedComPort = cfg.PortName;
                        }
                        if (cfg.BaudRate > 0) SelectedBaudRate = cfg.BaudRate;
                        var firstCh = cfg.Channels?.FirstOrDefault();
                        if (firstCh != null)
                        {
                            SerialPollCommand = firstCh.RequestCommand?.TrimEnd('\r', '\n') ?? string.Empty;
                            if (!string.IsNullOrWhiteSpace(firstCh.RegexPattern))
                            {
                                SerialRegexPattern = firstCh.RegexPattern;
                            }
                        }
                        SerialConnectionStatus = $"Configured: {SelectedComPort} @ {SelectedBaudRate} baud";
                    }
                }
                catch
                {
                    // Ignore malformed connection JSON
                }
            }
        }
        catch (Exception ex)
        {
            SignalTestStatus = $"Failed to load devices: {ex.Message}";
        }
    }

    partial void OnSelectedDeviceChanged(Device? value)
    {
        _ = LoadChannelsForDeviceAsync(value);
    }

    private async Task LoadChannelsForDeviceAsync(Device? dev)
    {
        ChannelsList.Clear();
        if (dev == null || _deviceManagementService == null) return;

        var channels = await _deviceManagementService.GetChannelsByDeviceIdAsync(dev.Id);
        foreach (var ch in channels)
        {
            ChannelsList.Add(ch);
        }

        if (ChannelsList.Count > 0)
        {
            SelectedChannel = ChannelsList[0];
        }
    }

    partial void OnSelectedChannelChanged(Channel? value)
    {
        if (value != null)
        {
            EditingChannelName = value.Name;
            EditingInputIndex = value.InputIndex;
            EditingUnit = value.Units;
            EditingDecimalPlaces = value.DecimalPlaces;
            EditingFilterType = value.FilterType;
            EditingFilterWindow = value.FilterWindow;
            EditingSampleRateHz = value.SampleRateHz;
            EditingReadingMode = value.ReadingMode;
        }
    }

    [RelayCommand]
    public async Task TestLiveProbeSignalAsync()
    {
        if (SelectedDevice == null)
        {
            SignalTestStatus = "Select a device first.";
            return;
        }

        SignalTestStatus = $"Testing input {EditingInputIndex} on {SelectedDevice.DriverId}...";

        if (_acquisitionEngine != null && SelectedChannel != null)
        {
            var live = _acquisitionEngine.GetLatestReading(SelectedChannel.Id);
            if (!live.IsFaulted && live.Quality == SpinGCS.Drivers.Abstractions.SampleQuality.Good)
            {
                IsSignalTestSuccess = true;
                SignalTestValue = live.DisplayValue.ToString("F4", CultureInfo.InvariantCulture) + " " + EditingUnit.ToString().ToLowerInvariant();
                SignalTestStatus = $"Signal Good (Live)! Verified at {TimeZoneHelper.FormatIst(DateTime.UtcNow, "HH:mm:ss")} IST.";
                return;
            }
        }

        if (_deviceManagementService != null)
        {
            var res = await _deviceManagementService.TestLiveSignalAsync(
                SelectedDevice.DriverId,
                SelectedDevice.ConnectionJson,
                EditingInputIndex);

            IsSignalTestSuccess = res.Success;
            if (res.Success)
            {
                SignalTestValue = res.RawValue.ToString("F4", CultureInfo.InvariantCulture) + " " + res.RawUnit;
                SignalTestStatus = $"Signal Good! Verified at {TimeZoneHelper.FormatIst(res.TimestampUtc, "HH:mm:ss")} IST.";
            }
            else
            {
                SignalTestValue = "0.0000";
                SignalTestStatus = $"No Probe Signal: {res.ErrorMessage}";
            }
        }
        else
        {
            // Design-time fallback
            IsSignalTestSuccess = true;
            SignalTestValue = "+12.4985 mm";
            SignalTestStatus = "Signal Good (Design Simulation)";
        }
    }

    [RelayCommand]
    public async Task SaveChannelAsync()
    {
        if (SelectedDevice == null || _deviceManagementService == null) return;

        int userId = _sessionService?.CurrentUser?.Id ?? 1;
        var channel = SelectedChannel ?? new Channel { DeviceId = SelectedDevice.Id };

        channel.DeviceId = SelectedDevice.Id;
        channel.Name = EditingChannelName;
        channel.InputIndex = EditingInputIndex;
        channel.Units = EditingUnit;
        channel.DecimalPlaces = EditingDecimalPlaces;
        channel.FilterType = EditingFilterType;
        channel.FilterWindow = EditingFilterWindow;
        channel.SampleRateHz = EditingSampleRateHz;
        channel.ReadingMode = EditingReadingMode;

        await _deviceManagementService.SaveChannelAsync(channel, userId);
        SignalTestStatus = $"Channel '{channel.Name}' saved successfully.";
        await LoadChannelsForDeviceAsync(SelectedDevice);
    }

    [RelayCommand]
    public void TestProfileParsing()
    {
        if (InterfaceBoxDriver.TryParseLine(TestInputText, ActiveProfile, out double parsedVal))
        {
            TestParseResult = $"Parsed OK: {parsedVal.ToString("F4", CultureInfo.InvariantCulture)} {ActiveProfile.Unit}";
            IsTestSuccess = true;
        }
        else
        {
            TestParseResult = "Parse Failed: Input does not match profile regex / offset format.";
            IsTestSuccess = false;
        }
    }

    [RelayCommand]
    public async Task ToggleMockBoxAsync()
    {
        if (!IsMockBoxRunning)
        {
            try
            {
                _mockBox = new MockInterfaceBox(ActiveProfile);
                await _mockBox.StartAsync(MockBoxPort);
                MockBoxPort = _mockBox.BoundPort;
                MockBoxStatusText = $"Mock Box: Running on 127.0.0.1:{MockBoxPort}";
                IsMockBoxRunning = true;

                LogTraffic(TrafficDirection.Rx, "INIT", "49 4E 49 54");
                LogTraffic(TrafficDirection.Tx, "READY", "52 45 41 44 59");
            }
            catch (Exception ex)
            {
                MockBoxStatusText = $"Mock Box Failed: {ex.Message}";
            }
        }
        else
        {
            if (_mockBox != null)
            {
                await _mockBox.StopAsync();
                await _mockBox.DisposeAsync();
                _mockBox = null;
            }
            MockBoxStatusText = "Mock Box: Stopped";
            IsMockBoxRunning = false;
        }
    }

    [RelayCommand]
    public void ClearLogs()
    {
        TrafficLogs.Clear();
    }

    private void LogTraffic(TrafficDirection dir, string ascii, string hex)
    {
        var entry = new RawTrafficLogEntry(dir, DateTime.UtcNow, ascii.Length, ascii, hex);
        TrafficLogs.Insert(0, entry);
        if (TrafficLogs.Count > 100) TrafficLogs.RemoveAt(100);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            if (disposing)
            {
                _mockBox?.Dispose();
                _mockBox = null;
            }
            _disposed = true;
        }
    }
}
