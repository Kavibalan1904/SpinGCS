using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.App.ViewModels.Pages;
using SpinGCS.Application.Acquisition;
using SpinGCS.Application.Services;
using SpinGCS.Domain.Common;
using SpinGCS.Domain.Enums;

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
        VisualGaugeViewModel visualGaugeVm,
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
        NavigationItems.Add(new NavigationItem("Visual Gauge", "IconVisualGauge", "Alt+2", visualGaugeVm, new RelayCommand(() => NavigateTo(visualGaugeVm))));
        NavigationItems.Add(new NavigationItem("Charts", "IconCharts", "Alt+3", chartsVm, new RelayCommand(() => NavigateTo(chartsVm))));
        NavigationItems.Add(new NavigationItem("Parts", "IconParts", "Alt+4", partsVm, new RelayCommand(() => NavigateTo(partsVm))));
        NavigationItems.Add(new NavigationItem("Calibration", "IconCalibration", "Alt+5", calibrationVm, new RelayCommand(() => NavigateTo(calibrationVm))));
        NavigationItems.Add(new NavigationItem("Devices", "IconDevices", "Alt+6", devicesVm, new RelayCommand(() => NavigateTo(devicesVm))));
        NavigationItems.Add(new NavigationItem("Reports", "IconReports", "Alt+7", reportsVm, new RelayCommand(() => NavigateTo(reportsVm))));
        NavigationItems.Add(new NavigationItem("Audit", "IconAudit", "Alt+8", auditVm, new RelayCommand(() => NavigateTo(auditVm))));
        NavigationItems.Add(new NavigationItem("Settings", "IconSettings", "Alt+9", settingsVm, new RelayCommand(() => NavigateTo(settingsVm))));

        _currentPage = measureVm;
        NavigationItems[0].IsSelected = true;

        _sessionService.CurrentUserChanged += (_, _) =>
        {
            UpdateUserDisplay();
            UpdateNavigationPermissions();
        };

        UpdateUserDisplay();
        UpdateNavigationPermissions();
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
        if (index >= 0 && index < NavigationItems.Count && NavigationItems[index].IsEnabled)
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
        var targetItem = NavigationItems.FirstOrDefault(n => n.ViewModel == targetViewModel);
        if (targetItem != null && !targetItem.IsEnabled)
        {
            return;
        }

        CurrentPage = targetViewModel;
        foreach (var item in NavigationItems)
        {
            item.IsSelected = (item.ViewModel == targetViewModel);
        }

        if (targetViewModel is MeasureViewModel measureVm)
        {
            _ = measureVm.InitializeAsync();
        }
        else if (targetViewModel is VisualGaugeViewModel visualGaugeVm)
        {
            _ = visualGaugeVm.OnNavigatedToAsync();
        }
        else if (targetViewModel is ChartsViewModel chartsVm)
        {
            if (chartsVm.SelectedCharacteristic != null)
            {
                _ = chartsVm.RefreshAnalysisAsync();
            }
            else
            {
                _ = chartsVm.LoadInitialDataAsync();
            }
        }
        else if (targetViewModel is ReportsViewModel reportsVm)
        {
            _ = reportsVm.LoadBatchesAsync();
        }
        else if (targetViewModel is AuditViewModel auditVm)
        {
            _ = auditVm.RefreshEventsAsync();
        }
        else if (targetViewModel is SettingsViewModel settingsVm)
        {
            _ = settingsVm.LoadUsersAsync();
        }
    }

    private void UpdateUserDisplay()
    {
        if (_sessionService.CurrentUser != null)
        {
            CurrentUserText = _sessionService.IsDeveloper
                ? $"{_sessionService.CurrentUser.Name} (Super Admin)"
                : $"{_sessionService.CurrentUser.Name} ({_sessionService.CurrentUser.Role})";
        }
        else
        {
            CurrentUserText = "Not Logged In";
        }
    }

    private void UpdateNavigationPermissions()
    {
        foreach (var item in NavigationItems)
        {
            item.IsEnabled = item.Title switch
            {
                "Calibration" => _sessionService.HasPermission(PermissionKind.Calibrate),
                "Parts" => _sessionService.HasPermission(PermissionKind.ManageParts),
                "Devices" => _sessionService.HasPermission(PermissionKind.ManageDevices),
                "Reports" => _sessionService.HasPermission(PermissionKind.ExportReports),
                "Audit" => _sessionService.HasPermission(PermissionKind.ViewAudit),
                _ => true
            };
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
