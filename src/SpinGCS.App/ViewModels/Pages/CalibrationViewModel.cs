using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.Application.Acquisition;
using SpinGCS.Application.Calibrations;
using SpinGCS.Application.Services;
using SpinGCS.Domain.Common;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using DomainCalibration = SpinGCS.Domain.Entities.Calibration;

namespace SpinGCS.App.ViewModels.Pages;

public partial class CalibrationViewModel : ViewModelBase
{
    private readonly ICalibrationService _calibrationService;
    private readonly IAcquisitionEngine _acquisitionEngine;
    private readonly IAppSessionService _sessionService;

    public override string Title => "Sensor & Channel Calibration Wizard";

    // Channels list
    public ObservableCollection<ChannelCalibrationStatusItem> ChannelStatuses { get; } = [];

    [ObservableProperty]
    private ChannelCalibrationStatusItem? _selectedChannelItem;

    // Wizard State
    [ObservableProperty]
    private int _wizardStep = 1; // 1: Select Channel, 2: Low Master, 3: High Master, 4: Review & Accept

    [ObservableProperty]
    private string _wizardStepTitle = "Step 1 of 4: Select Channel";

    [ObservableProperty]
    private bool _showAllProbes = false;

    partial void OnShowAllProbesChanged(bool value)
    {
        _ = RefreshChannelsAsync();
    }

    // Step 2: Low Master Capture
    [ObservableProperty]
    private double _lowMasterTrueValue = 0.0;

    [ObservableProperty]
    private double _lowMasterCapturedRaw = 0.0;

    [ObservableProperty]
    private string _lowMasterCapturedDisplay = "--.------";

    [ObservableProperty]
    private bool _hasLowMasterCaptured;

    [ObservableProperty]
    private int _sampleAverageCount = 40;

    // Optional Mid Master Capture (Multi-Point Linearity)
    [ObservableProperty]
    private double _midMasterTrueValue = 1.0;

    [ObservableProperty]
    private double _midMasterCapturedRaw = 0.0;

    [ObservableProperty]
    private string _midMasterCapturedDisplay = "--.------";

    [ObservableProperty]
    private bool _hasMidMasterCaptured;

    private string? _computedLinearityTableJson;

    // Step 3: High Master Capture
    [ObservableProperty]
    private double _highMasterTrueValue = 2.0;

    [ObservableProperty]
    private double _highMasterCapturedRaw = 0.0;

    [ObservableProperty]
    private string _highMasterCapturedDisplay = "--.------";

    [ObservableProperty]
    private bool _hasHighMasterCaptured;

    // Step 4: Computed Results & Review
    [ObservableProperty]
    private double _computedGain = 1.0;

    [ObservableProperty]
    private double _computedOffset = 0.0;

    [ObservableProperty]
    private double _sensitivityDeviationPercent = 0.0;

    [ObservableProperty]
    private bool _isSensitivityWithinTolerance = true;

    [ObservableProperty]
    private string _validationMessage = string.Empty;

    [ObservableProperty]
    private int _validityDays = 90;

    // Quick Zero / Preset
    [ObservableProperty]
    private double _quickZeroTargetValue = 0.0;

    [ObservableProperty]
    private string _quickZeroStatusMessage = string.Empty;

    // Supervisor Override
    [ObservableProperty]
    private string _supervisorOverrideReason = string.Empty;

    [ObservableProperty]
    private string _overrideStatusMessage = string.Empty;

    public bool CanCalibrate => _sessionService.HasPermission(PermissionKind.Calibrate);

    public CalibrationViewModel(
        ICalibrationService calibrationService,
        IAcquisitionEngine acquisitionEngine,
        IAppSessionService sessionService)
    {
        _calibrationService = calibrationService;
        _acquisitionEngine = acquisitionEngine;
        _sessionService = sessionService;

        _sessionService.CurrentUserChanged += (_, _) => OnPropertyChanged(nameof(CanCalibrate));
        _ = RefreshChannelsAsync();
    }

    [RelayCommand]
    public async Task RefreshChannelsAsync()
    {
        try
        {
            var statuses = await _calibrationService.GetAllChannelStatusesAsync();
            ChannelStatuses.Clear();
            foreach (var s in statuses)
            {
                if (!ShowAllProbes && s.ChannelId != 1)
                {
                    continue;
                }
                ChannelStatuses.Add(new ChannelCalibrationStatusItem(s));
            }

            if (ChannelStatuses.Count == 0 && statuses.Count > 0)
            {
                ChannelStatuses.Add(new ChannelCalibrationStatusItem(statuses[0]));
            }

            if (SelectedChannelItem == null || !ChannelStatuses.Contains(SelectedChannelItem))
            {
                SelectedChannelItem = ChannelStatuses.FirstOrDefault();
            }
        }
        catch (Exception ex)
        {
            ValidationMessage = $"Failed to load channel statuses: {ex.Message}";
        }
    }

    [RelayCommand]
    public void GoToStep(int step)
    {
        if (step < 1) step = 1;
        if (step > 4) step = 4;
        WizardStep = step;

        WizardStepTitle = step switch
        {
            1 => "Step 1 of 4: Select Probe Channel",
            2 => $"Step 2 of 4: Low Master Capture (Channel {SelectedChannelItem?.ChannelName ?? "N/A"})",
            3 => $"Step 3 of 4: High Master Capture (Channel {SelectedChannelItem?.ChannelName ?? "N/A"})",
            4 => "Step 4 of 4: Review Calibration & Sensitivity Validation",
            _ => "Calibration Wizard"
        };
    }

    [RelayCommand]
    public void StartWizard()
    {
        if (!CanCalibrate)
        {
            ValidationMessage = "Calibration settings are restricted to Admin or authorized users.";
            return;
        }
        if (SelectedChannelItem == null) return;
        HasLowMasterCaptured = false;
        HasMidMasterCaptured = false;
        HasHighMasterCaptured = false;
        LowMasterCapturedRaw = 0.0;
        MidMasterCapturedRaw = 0.0;
        HighMasterCapturedRaw = 0.0;
        LowMasterCapturedDisplay = "--.------";
        MidMasterCapturedDisplay = "--.------";
        HighMasterCapturedDisplay = "--.------";
        _computedLinearityTableJson = null;
        ValidationMessage = string.Empty;
        GoToStep(2);
    }

    [RelayCommand]
    public async Task CaptureMidMasterAsync()
    {
        if (SelectedChannelItem == null) return;

        double sum = 0.0;
        int count = Math.Max(1, SampleAverageCount);

        for (int i = 0; i < count; i++)
        {
            var reading = _acquisitionEngine.GetLatestReading(SelectedChannelItem.ChannelId);
            sum += reading.RawValue;
            await Task.Delay(15);
        }

        MidMasterCapturedRaw = sum / count;
        MidMasterCapturedDisplay = MidMasterCapturedRaw.ToString("F6", CultureInfo.InvariantCulture);
        HasMidMasterCaptured = true;
    }

    [RelayCommand]
    public void ClearMidMaster()
    {
        HasMidMasterCaptured = false;
        MidMasterCapturedRaw = 0.0;
        MidMasterCapturedDisplay = "--.------";
        _computedLinearityTableJson = null;
    }

    [RelayCommand]
    public async Task CaptureLowMasterAsync()
    {
        if (SelectedChannelItem == null) return;

        double sum = 0.0;
        int count = Math.Max(1, SampleAverageCount);

        for (int i = 0; i < count; i++)
        {
            var reading = _acquisitionEngine.GetLatestReading(SelectedChannelItem.ChannelId);
            sum += reading.RawValue;
            await Task.Delay(15);
        }

        LowMasterCapturedRaw = sum / count;
        LowMasterCapturedDisplay = LowMasterCapturedRaw.ToString("F6", CultureInfo.InvariantCulture);
        HasLowMasterCaptured = true;
    }

    [RelayCommand]
    public async Task CaptureHighMasterAsync()
    {
        if (SelectedChannelItem == null) return;

        if (!HasLowMasterCaptured)
        {
            LowMasterTrueValue = 0.0;
            LowMasterCapturedRaw = SelectedChannelItem.Offset;
            LowMasterCapturedDisplay = LowMasterCapturedRaw.ToString("F6", CultureInfo.InvariantCulture);
            HasLowMasterCaptured = true;
        }

        double sum = 0.0;
        int count = Math.Max(1, SampleAverageCount);

        for (int i = 0; i < count; i++)
        {
            var reading = _acquisitionEngine.GetLatestReading(SelectedChannelItem.ChannelId);
            sum += reading.RawValue;
            await Task.Delay(15);
        }

        HighMasterCapturedRaw = sum / count;
        HighMasterCapturedDisplay = HighMasterCapturedRaw.ToString("F6", CultureInfo.InvariantCulture);
        HasHighMasterCaptured = true;

        // Support both positive and inverted probe travel directions
        double deltaRaw = HighMasterCapturedRaw - LowMasterCapturedRaw;
        double deltaTrue = HighMasterTrueValue - LowMasterTrueValue;
        double nominalSensitivity = (deltaRaw * deltaTrue < 0) ? -1.0 : 1.0;

        // Perform calculation for Step 4 (3-point linearity if Mid Master captured, else 2-point)
        CalibrationResult result;
        if (HasMidMasterCaptured)
        {
            var pts = new List<CalibrationPoint>
            {
                new() { RawValue = LowMasterCapturedRaw, TrueValue = LowMasterTrueValue },
                new() { RawValue = MidMasterCapturedRaw, TrueValue = MidMasterTrueValue },
                new() { RawValue = HighMasterCapturedRaw, TrueValue = HighMasterTrueValue }
            };
            result = _calibrationService.ComputeMultiPoint(
                pts,
                nominalSensitivity: nominalSensitivity,
                maxDeviationPercent: 50.0);
        }
        else
        {
            result = _calibrationService.ComputeTwoPoint(
                LowMasterCapturedRaw, LowMasterTrueValue,
                HighMasterCapturedRaw, HighMasterTrueValue,
                nominalSensitivity: nominalSensitivity,
                maxDeviationPercent: 50.0);
        }

        ComputedGain = result.Gain;
        ComputedOffset = result.Offset;
        _computedLinearityTableJson = result.LinearityTableJson;
        SensitivityDeviationPercent = result.SensitivityDeviationPercent;
        IsSensitivityWithinTolerance = result.Success;
        string modeLabel = HasMidMasterCaptured ? "3-Point Linearity" : "2-Point";
        ValidationMessage = result.Success
            ? $"{modeLabel} Calibration Validated: Gain={result.Gain:F6}, Offset={result.Offset:F6}, Sensitivity Deviation={result.SensitivityDeviationPercent:F2}% (Within ±50%)."
            : $"Validation Rejected: {result.ErrorMessage}";

        GoToStep(4);
    }

    [RelayCommand]
    public async Task AcceptCalibrationAsync()
    {
        if (!CanCalibrate)
        {
            ValidationMessage = "Calibration settings are restricted to Admin or authorized users.";
            return;
        }
        if (SelectedChannelItem == null || !IsSensitivityWithinTolerance) return;

        string modeLabel = HasMidMasterCaptured ? "3-Point Linearity" : "2-Point";
        string confirmText =
            $"Save {modeLabel} calibration for {SelectedChannelItem.ChannelName}?\n\n" +
            $"Gain: {ComputedGain:F6}\n" +
            $"Offset: {ComputedOffset:F6}\n" +
            $"Sensitivity Deviation: {SensitivityDeviationPercent:F2}%\n" +
            $"Validity: {ValidityDays} days";

        var confirmResult = System.Windows.MessageBox.Show(
            confirmText,
            "Confirm Calibration Save",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Question,
            System.Windows.MessageBoxResult.No);

        if (confirmResult != System.Windows.MessageBoxResult.Yes)
        {
            ValidationMessage = $"Calibration save cancelled for {SelectedChannelItem.ChannelName}.";
            return;
        }

        int userId = _sessionService.CurrentUser?.Id ?? 1;
        var points = new List<CalibrationPoint>
        {
            new() { RawValue = LowMasterCapturedRaw, TrueValue = LowMasterTrueValue },
        };
        if (HasMidMasterCaptured)
        {
            points.Add(new() { RawValue = MidMasterCapturedRaw, TrueValue = MidMasterTrueValue });
        }
        points.Add(new() { RawValue = HighMasterCapturedRaw, TrueValue = HighMasterTrueValue });

        var expiresUtc = DateTime.UtcNow.AddDays(ValidityDays);

        var saved = await _calibrationService.SaveCalibrationAsync(
            SelectedChannelItem.ChannelId,
            userId,
            points,
            ComputedGain,
            ComputedOffset,
            linearityTableJson: _computedLinearityTableJson,
            expiresUtc: expiresUtc);

        _acquisitionEngine.UpdateChannelCalibration(SelectedChannelItem.ChannelId, saved.Gain, saved.Offset, saved.LinearityTableJson);

        ValidationMessage = $"Calibration saved successfully! Channel {SelectedChannelItem.ChannelName} calibrated until {expiresUtc:yyyy-MM-dd}.";
        await RefreshChannelsAsync();
        GoToStep(1);
    }

    [RelayCommand]
    public async Task PerformQuickZeroAsync()
    {
        if (!CanCalibrate)
        {
            QuickZeroStatusMessage = "Calibration settings are restricted to Admin or authorized users.";
            return;
        }
        if (SelectedChannelItem == null) return;

        var confirmResult = System.Windows.MessageBox.Show(
            $"Apply Quick Zero (Target: {QuickZeroTargetValue:F4} mm) to {SelectedChannelItem.ChannelName}?",
            "Confirm Quick Zero",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Question,
            System.Windows.MessageBoxResult.No);

        if (confirmResult != System.Windows.MessageBoxResult.Yes)
        {
            QuickZeroStatusMessage = $"Quick Zero cancelled for {SelectedChannelItem.ChannelName}.";
            return;
        }

        int userId = _sessionService.CurrentUser?.Id ?? 1;
        var reading = _acquisitionEngine.GetLatestReading(SelectedChannelItem.ChannelId);

        var saved = await _calibrationService.QuickZeroAsync(
            SelectedChannelItem.ChannelId,
            userId,
            reading.RawValue,
            QuickZeroTargetValue);

        _acquisitionEngine.UpdateChannelCalibration(SelectedChannelItem.ChannelId, saved.Gain, saved.Offset, saved.LinearityTableJson);

        // Also seed Step 2 (Low Master) with the zeroed point so Step 3 can immediately compute from it
        LowMasterTrueValue = QuickZeroTargetValue;
        LowMasterCapturedRaw = reading.RawValue;
        LowMasterCapturedDisplay = LowMasterCapturedRaw.ToString("F6", CultureInfo.InvariantCulture);
        HasLowMasterCaptured = true;

        QuickZeroStatusMessage = $"Quick Zero preset applied at {TimeZoneHelper.FormatIst(DateTime.UtcNow, "HH:mm:ss")} IST (Target: {QuickZeroTargetValue:F4}).";
        await RefreshChannelsAsync();
    }

    [RelayCommand]
    public async Task AuthorizeSupervisorOverrideAsync()
    {
        if (!CanCalibrate)
        {
            OverrideStatusMessage = "Calibration settings are restricted to Admin or authorized users.";
            return;
        }
        if (SelectedChannelItem == null) return;
        int supervisorId = _sessionService.CurrentUser?.Id ?? 1;

        if (string.IsNullOrWhiteSpace(SupervisorOverrideReason))
        {
            OverrideStatusMessage = "Please provide an engineering reason for the supervisor override.";
            return;
        }

        bool success = await _calibrationService.AuthorizeSupervisorOverrideAsync(
            SelectedChannelItem.ChannelId,
            supervisorId,
            SupervisorOverrideReason);

        if (success)
        {
            OverrideStatusMessage = "Supervisor override authorized and recorded in tamper-evident audit trail.";
            SupervisorOverrideReason = string.Empty;
            await RefreshChannelsAsync();
        }
        else
        {
            OverrideStatusMessage = "Override rejected: current user does not have Supervisor or Admin role.";
        }
    }
}

public class ChannelCalibrationStatusItem
{
    public int ChannelId { get; }
    public string ChannelName { get; }
    public int DeviceId { get; }
    public bool HasCalibration { get; }
    public string CalibratedAtText { get; }
    public string ExpiresText { get; }
    public double Gain { get; }
    public double Offset { get; }
    public string GainText { get; }
    public string OffsetText { get; }
    public bool IsExpired { get; }
    public bool IsExpiringSoon { get; }
    public string StatusBadgeText { get; }
    public string StatusBadgeColorKey { get; }

    public ChannelCalibrationStatusItem(ChannelCalibrationStatus status)
    {
        ChannelId = status.ChannelId;
        ChannelName = status.ChannelName;
        DeviceId = status.DeviceId;
        HasCalibration = status.HasCalibration;
        CalibratedAtText = status.CalibratedAtUtc.HasValue ? TimeZoneHelper.FormatIst(status.CalibratedAtUtc.Value, "yyyy-MM-dd HH:mm") : "Never";
        ExpiresText = status.ExpiresUtc.HasValue ? TimeZoneHelper.FormatIst(status.ExpiresUtc.Value, "yyyy-MM-dd HH:mm") : "N/A";
        Gain = status.Gain;
        Offset = status.Offset;
        GainText = status.Gain.ToString("F6", CultureInfo.InvariantCulture);
        OffsetText = status.Offset.ToString("F6", CultureInfo.InvariantCulture);
        IsExpired = status.IsExpired;
        IsExpiringSoon = status.IsExpiringSoon;

        if (status.IsExpired)
        {
            StatusBadgeText = "EXPIRED";
            StatusBadgeColorKey = "BrushStatusReject";
        }
        else if (status.IsExpiringSoon)
        {
            StatusBadgeText = "EXPIRING SOON";
            StatusBadgeColorKey = "BrushStatusWarning";
        }
        else
        {
            StatusBadgeText = "ACTIVE";
            StatusBadgeColorKey = "BrushStatusOk";
        }
    }
}
