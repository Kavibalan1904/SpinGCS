using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.Application.Devices;
using SpinGCS.Application.Services;
using SpinGCS.Domain.Common;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Drivers.InterfaceBox;

namespace SpinGCS.App.ViewModels.Pages;

public partial class DevicesViewModel : ViewModelBase, IDisposable
{
    private readonly IDeviceManagementService? _deviceManagementService;
    private readonly IAppSessionService? _sessionService;
    private MockInterfaceBox? _mockBox;
    private bool _disposed;

    public override string Title => "Hardware Devices, Channels & Protocol Analyser";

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
    private int _editingDecimalPlaces = 4;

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
    private string _signalTestValue = "--.----";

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
        AddDemoTraffic();
    }

    public DevicesViewModel(
        IDeviceManagementService deviceManagementService,
        IAppSessionService sessionService)
    {
        _deviceManagementService = deviceManagementService;
        _sessionService = sessionService;

        AddDemoTraffic();
        _ = LoadDevicesAsync();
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
                SignalTestValue = "FAULT";
                SignalTestStatus = $"Signal Error: {res.ErrorMessage}";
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

    private void AddDemoTraffic()
    {
        TrafficLogs.Add(new RawTrafficLogEntry(TrafficDirection.Tx, DateTime.UtcNow.AddSeconds(-2), 15, "CH00:+12.4985\r\n", "43 48 30 30 3A 2B 31 32 2E 34 39 38 35 0D 0A"));
        TrafficLogs.Add(new RawTrafficLogEntry(TrafficDirection.Rx, DateTime.UtcNow.AddSeconds(-3), 7, "?CH00\r\n", "3F 43 48 30 30 0D 0A"));
        TrafficLogs.Add(new RawTrafficLogEntry(TrafficDirection.Tx, DateTime.UtcNow.AddSeconds(-4), 15, "CH01:+00.0012\r\n", "43 48 30 31 3A 2B 30 30 2E 30 30 31 32 0D 0A"));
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
