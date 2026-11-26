using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.App.ViewModels.Pages;
using SpinGCS.Application.Acquisition;
using SpinGCS.Application.Services;
using SpinGCS.Domain.Common;

namespace SpinGCS.App.ViewModels;

public partial class ShellViewModel : ViewModelBase
{
    private readonly IAppSessionService _sessionService;
    private readonly IAcquisitionEngine _acquisitionEngine;
    private readonly IUserPreferencesService? _userPreferences;
    private readonly DispatcherTimer _clockTimer;

    [ObservableProperty]
    private ViewModelBase _currentPage;

    [ObservableProperty]
    private string _connectedChannelsText = "0 / 16 Channels Online";

    [ObservableProperty]
    private string _currentUserText = "Administrator (Admin)";

    [ObservableProperty]
    private string _calibrationStateText = "Calibration: Active";

    [ObservableProperty]
    private string _clockText = string.Empty;

    [ObservableProperty]
    private string _utcClockText = string.Empty;

    [ObservableProperty]
    private bool _isDarkTheme = false;

    public ObservableCollection<NavigationItem> NavigationItems { get; } = [];

    public override string Title => "Spin GCS Shell";

    public ShellViewModel(
        IAppSessionService sessionService,
        IAcquisitionEngine acquisitionEngine,
        MeasureViewModel measureVm,
        ChartsViewModel chartsVm,
        PartsViewModel partsVm,
        CalibrationViewModel calibrationVm,
        DevicesViewModel devicesVm,
        ReportsViewModel reportsVm,
        AuditViewModel auditVm,
        SettingsViewModel settingsVm,
        IUserPreferencesService? userPreferences = null)
    {
        _sessionService = sessionService;
        _acquisitionEngine = acquisitionEngine;
        _userPreferences = userPreferences;

        if (_userPreferences?.Current.IsDarkTheme == true)
        {
            ApplyTheme(true);
        }

        NavigationItems.Add(new NavigationItem("Measure", "IconMeasure", "Alt+1", measureVm, new RelayCommand(() => NavigateTo(measureVm))));
        NavigationItems.Add(new NavigationItem("Charts", "IconCharts", "Alt+2", chartsVm, new RelayCommand(() => NavigateTo(chartsVm))));
        NavigationItems.Add(new NavigationItem("Parts", "IconParts", "Alt+3", partsVm, new RelayCommand(() => NavigateTo(partsVm))));
        NavigationItems.Add(new NavigationItem("Calibration", "IconCalibration", "Alt+4", calibrationVm, new RelayCommand(() => NavigateTo(calibrationVm))));
        NavigationItems.Add(new NavigationItem("Devices", "IconDevices", "Alt+5", devicesVm, new RelayCommand(() => NavigateTo(devicesVm))));
        NavigationItems.Add(new NavigationItem("Reports", "IconReports", "Alt+6", reportsVm, new RelayCommand(() => NavigateTo(reportsVm))));
        NavigationItems.Add(new NavigationItem("Audit", "IconAudit", "Alt+7", auditVm, new RelayCommand(() => NavigateTo(auditVm))));
        NavigationItems.Add(new NavigationItem("Settings", "IconSettings", "Alt+8", settingsVm, new RelayCommand(() => NavigateTo(settingsVm))));

        _currentPage = measureVm;
        NavigationItems[0].IsSelected = true;

        UpdateUserDisplay();
        UpdateClock();

        _clockTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _clockTimer.Tick += (_, _) => UpdateClock();
        _clockTimer.Start();
    }

    [RelayCommand]
    public void NavigateToIndex(int index)
    {
        if (index >= 0 && index < NavigationItems.Count)
        {
            NavigateTo(NavigationItems[index].ViewModel);
        }
    }

    [RelayCommand]
    public void ToggleTheme()
    {
        ApplyTheme(!IsDarkTheme);
        _userPreferences?.Update(p => p.IsDarkTheme = IsDarkTheme);
    }

    private void ApplyTheme(bool dark)
    {
        IsDarkTheme = dark;
        var app = System.Windows.Application.Current;
        if (app != null)
        {
            string themeUri = IsDarkTheme ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml";
            var newThemeDict = new System.Windows.ResourceDictionary
            {
                Source = new Uri(themeUri, UriKind.Relative)
            };

            // Safely swap only the theme dictionary while preserving PageDataTemplates and converters
            var existingTheme = app.Resources.MergedDictionaries.FirstOrDefault(d =>
                d.Source != null && d.Source.OriginalString.Contains("Theme.xaml"));

            if (existingTheme != null)
            {
                int index = app.Resources.MergedDictionaries.IndexOf(existingTheme);
                app.Resources.MergedDictionaries[index] = newThemeDict;
            }
            else
            {
                app.Resources.MergedDictionaries.Insert(0, newThemeDict);
            }
        }
    }

    private void NavigateTo(ViewModelBase targetViewModel)
    {
        CurrentPage = targetViewModel;
        foreach (var item in NavigationItems)
        {
            item.IsSelected = (item.ViewModel == targetViewModel);
        }

        if (targetViewModel is MeasureViewModel measureVm)
        {
            _ = measureVm.InitializeAsync();
        }
    }

    private void UpdateUserDisplay()
    {
        if (_sessionService.CurrentUser != null)
        {
            CurrentUserText = $"{_sessionService.CurrentUser.Name} ({_sessionService.CurrentUser.Role})";
        }
        else
        {
            CurrentUserText = "Not Logged In";
        }
    }

    private void UpdateClock()
    {
        ClockText = TimeZoneHelper.FormatIstWithZone(DateTime.UtcNow);
        UtcClockText = ClockText;

        if (_acquisitionEngine != null && _acquisitionEngine.IsRunning)
        {
            var readings = _acquisitionEngine.GetAllLatestReadings();
            ConnectedChannelsText = $"{readings.Count} / {readings.Count} Channels Online (50 Hz)";
        }
    }
}
