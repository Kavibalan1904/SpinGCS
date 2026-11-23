using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.Drivers.InterfaceBox;

namespace SpinGCS.App.ViewModels.Pages;

public partial class DevicesViewModel : ViewModelBase
{
    private MockInterfaceBox? _mockBox;

    public override string Title => "Hardware Devices & Protocol Analyser";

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
        // Pre-populate with initial demonstration traffic for the protocol analyser
        AddDemoTraffic();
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
        if (TrafficLogs.Count > 100) TrafficLogs.RemoveAt(TrafficLogs.Count - 1);
    }

    private void AddDemoTraffic()
    {
        LogTraffic(TrafficDirection.Tx, "READ:CH0\\r\\n", "52 45 41 44 3A 43 48 30 0D 0A");
        LogTraffic(TrafficDirection.Rx, "CH00:+12.4985\\r\\n", "43 48 30 30 3A 2B 31 32 2E 34 39 38 35 0D 0A");
        LogTraffic(TrafficDirection.Tx, "READ:CH1\\r\\n", "52 45 41 44 3A 43 48 31 0D 0A");
        LogTraffic(TrafficDirection.Rx, "CH01:+11.5012\\r\\n", "43 48 30 31 3A 2B 31 31 2E 35 30 31 32 0D 0A");
    }
}
