using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.Application.Acquisition;
using SpinGCS.Application.Calibrations;
using SpinGCS.Application.Measurements;
using SpinGCS.Application.Parts;
using SpinGCS.Application.Services;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Drivers.Abstractions;

namespace SpinGCS.App.ViewModels.Pages;

public partial class MeasureViewModel : ViewModelBase, IDisposable
{
    private readonly IMeasurementService _measurementService;
    private readonly IPartService _partService;
    private readonly IAcquisitionEngine _acquisitionEngine;
    private readonly IAppSessionService _sessionService;
    private readonly ICalibrationService _calibrationService;

    private readonly System.Timers.Timer _refreshTimer;
    private bool _disposed;

    public override string Title => "Live Dimensional Measurement";

    // Active Part & Batch Context
    public ObservableCollection<Part> AvailableParts { get; } = [];

    [ObservableProperty]
    private Part? _selectedPart;

    [ObservableProperty]
    private Batch? _activeBatch;

    [ObservableProperty]
    private string _lotInput = string.Empty;

    [ObservableProperty]
    private string _shiftInput = "Shift 1";

    [ObservableProperty]
    private bool _isBatchActive;

    [ObservableProperty]
    private int _currentSubgroupNumber = 1;

    // Measurement Tiles
    public ObservableCollection<CharacteristicTileViewModel> CharacteristicTiles { get; } = [];

    // Subgroup Stats
    [ObservableProperty]
    private string _lastSubgroupStats = "X̄: --.---- | R: --.---- | Captured: 0";

    [ObservableProperty]
    private string _statusBannerMessage = "Select Part Program and Start Batch to begin inspection.";

    [ObservableProperty]
    private long _latchSpreadMicroseconds;

    // Display Modes (Orbit GCS visual options)
    [ObservableProperty]
    private bool _isVerticalBarsMode = true;

    [ObservableProperty]
    private bool _isHorizontalBarsMode = false;

    [ObservableProperty]
    private bool _isDroMatrixMode = false;

    [ObservableProperty]
    private bool _isCardsMode = false;

    [RelayCommand]
    public void SetDisplayMode(string mode)
    {
        IsVerticalBarsMode = (mode == "Vertical");
        IsHorizontalBarsMode = (mode == "Horizontal");
        IsDroMatrixMode = (mode == "Dro");
        IsCardsMode = (mode == "Cards");
        StatusBannerMessage = $"Viewing mode: {(IsVerticalBarsMode ? "Vertical Analogue Scales" : IsDroMatrixMode ? "Big DRO Screen" : IsHorizontalBarsMode ? "Horizontal Analogue Scales" : "Card Tiles")}";
    }

    [RelayCommand]
    public void CycleDisplayMode()
    {
        if (IsVerticalBarsMode)
        {
            SetDisplayMode("Dro");
        }
        else if (IsDroMatrixMode)
        {
            SetDisplayMode("Horizontal");
        }
        else
        {
            SetDisplayMode("Vertical");
        }
    }

    [RelayCommand]
    public void Remaster()
    {
        PresetAll();
        StatusBannerMessage = "All dimensions remastered to gauge master presets.";
    }

    [RelayCommand]
    public void ZeroAll()
    {
        foreach (var tile in CharacteristicTiles) tile.Zero();
        StatusBannerMessage = "All active probes tared to ZERO (0.0000 mm). Relative measurement mode active.";
    }

    [RelayCommand]
    public void AbsAll()
    {
        foreach (var tile in CharacteristicTiles) tile.Absolute();
        StatusBannerMessage = "All active probes restored to ABSOLUTE calibrated values.";
    }

    [RelayCommand]
    public void PresetAll()
    {
        foreach (var tile in CharacteristicTiles) tile.Preset();
        StatusBannerMessage = "All active probes mastered to NOMINAL PRESET dimensions.";
    }

    [RelayCommand]
    public void ClearMinMaxAll()
    {
        foreach (var tile in CharacteristicTiles) tile.ClearMinMax();
        StatusBannerMessage = "Min / Max / TIR tracking cleared across all active probes.";
    }

    public MeasureViewModel(
        IMeasurementService measurementService,
        IPartService partService,
        IAcquisitionEngine acquisitionEngine,
        IAppSessionService sessionService,
        ICalibrationService calibrationService)
    {
        _measurementService = measurementService;
        _partService = partService;
        _acquisitionEngine = acquisitionEngine;
        _sessionService = sessionService;
        _calibrationService = calibrationService;

        _refreshTimer = new System.Timers.Timer(50); // 20 Hz UI refresh rate
        _refreshTimer.Elapsed += (_, _) => UpdateLiveTileReadings();
        _refreshTimer.Start();

        _ = InitializeAsync();
    }

    [RelayCommand]
    public async Task InitializeAsync()
    {
        try
        {
            var parts = await _partService.GetAllPartsAsync(activeOnly: true);
            AvailableParts.Clear();
            foreach (var p in parts)
            {
                AvailableParts.Add(p);
            }

            ActiveBatch = await _measurementService.GetActiveBatchAsync();
            if (ActiveBatch != null)
            {
                IsBatchActive = true;
                SelectedPart = AvailableParts.FirstOrDefault(p => p.Id == ActiveBatch.PartId);
                StatusBannerMessage = $"Active Batch '{ActiveBatch.Lot}' in progress on {SelectedPart?.Name}.";
            }
            else if (AvailableParts.Count > 0 && SelectedPart == null)
            {
                SelectedPart = AvailableParts[0];
            }
        }
        catch (Exception ex)
        {
            StatusBannerMessage = $"Initialization error: {ex.Message}";
        }
    }

    partial void OnSelectedPartChanged(Part? value)
    {
        _ = LoadCharacteristicsForPartAsync(value);
    }

    private async Task LoadCharacteristicsForPartAsync(Part? part)
    {
        CharacteristicTiles.Clear();
        if (part == null) return;

        var fullPart = await _partService.GetPartWithCharacteristicsAsync(part.Id);
        var existingChars = fullPart?.Characteristics?.OrderBy(c => c.ChannelId).ToList() ?? [];

        // In Orbit GCS, all 8 dimensions (1 through 8) are always displayed on screen
        for (int i = 1; i <= 8; i++)
        {
            if (i <= existingChars.Count)
            {
                var ch = existingChars[i - 1];
                string chName = $"Probe {ch.ChannelId:D2}";
                CharacteristicTiles.Add(new CharacteristicTileViewModel(ch, i, $"Dimension {i}", chName));
            }
            else
            {
                // Unassigned dimension slot matching Orbit GCS default template
                var dummyChar = new Characteristic
                {
                    Id = 1000 + i,
                    PartId = part.Id,
                    Name = $"Dimension {i}",
                    ChannelId = i,
                    Nominal = 0.0000m,
                    Usl = 1.0000m,
                    Lsl = -1.0000m,
                    WarningPercent = 50.0,
                    SubgroupSize = 5
                };
                CharacteristicTiles.Add(new CharacteristicTileViewModel(dummyChar, i, $"Dimension {i}", "None"));
            }
        }
    }

    private void UpdateLiveTileReadings()
    {
        if (CharacteristicTiles.Count == 0) return;

        foreach (var tile in CharacteristicTiles)
        {
            var reading = _acquisitionEngine.GetLatestReading(tile.ChannelId);
            tile.UpdateReading(reading.DisplayValue, reading.Quality, reading.IsFaulted);
        }
    }

    [RelayCommand]
    public async Task StartBatchAsync()
    {
        if (SelectedPart == null)
        {
            StatusBannerMessage = "Select a Part Program first.";
            return;
        }

        int userId = _sessionService.CurrentUser?.Id ?? 1;
        var batch = await _measurementService.StartBatchAsync(SelectedPart.Id, LotInput, ShiftInput, userId);
        ActiveBatch = batch;
        IsBatchActive = true;
        CurrentSubgroupNumber = 1;
        StatusBannerMessage = $"Batch '{batch.Lot}' started ({batch.Shift}). Ready for subgroup capture.";
    }

    [RelayCommand]
    public async Task EndBatchAsync()
    {
        if (ActiveBatch == null) return;

        int userId = _sessionService.CurrentUser?.Id ?? 1;
        await _measurementService.EndBatchAsync(ActiveBatch.Id, userId);
        StatusBannerMessage = $"Batch '{ActiveBatch.Lot}' ended.";
        ActiveBatch = null;
        IsBatchActive = false;
    }

    [RelayCommand]
    public async Task CaptureMeasurementAsync()
    {
        if (ActiveBatch == null)
        {
            StatusBannerMessage = "Please start a batch before capturing measurements.";
            return;
        }

        try
        {
            var res = await _measurementService.CaptureSubgroupAsync(ActiveBatch.Id, CurrentSubgroupNumber);
            LastSubgroupStats = string.Format(
                CultureInfo.InvariantCulture,
                "Subgroup #{0} | X̄: {1:F4} | R: {2:F4} | Latch spread: {3} µs",
                res.SubgroupNo, res.XBar, res.Range, res.LatencySpreadMicroseconds);

            LatchSpreadMicroseconds = res.LatencySpreadMicroseconds;
            CurrentSubgroupNumber++;
            StatusBannerMessage = $"Subgroup #{res.SubgroupNo} saved with {res.Readings.Count} characteristics.";
        }
        catch (Exception ex)
        {
            StatusBannerMessage = $"Capture blocked: {ex.Message}";
        }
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
                _refreshTimer.Stop();
                _refreshTimer.Dispose();
            }
            _disposed = true;
        }
    }
}

public partial class CharacteristicTileViewModel : ObservableObject
{
    public int CharacteristicId { get; }
    public string Name { get; }
    public int ChannelId { get; }
    public string ChannelName { get; }
    public int DimensionIndex { get; }
    public string DimensionLabel { get; }
    public string ChannelSubtitle { get; }
    public decimal Nominal { get; }
    public decimal Usl { get; }
    public decimal Lsl { get; }
    public double WarningPercent { get; }

    [ObservableProperty]
    private decimal _currentValue;

    [ObservableProperty]
    private decimal _rawDisplayValue;

    [ObservableProperty]
    private decimal _tareOffset = 0m;

    [ObservableProperty]
    private string _displayValueFormatted = "0.0000";

    [ObservableProperty]
    private string _displayValueString = "0.0000 mm";

    [ObservableProperty]
    private string _deviationString = "Δ: +0.0000";

    [ObservableProperty]
    private string _nominalString = "0.0000";

    [ObservableProperty]
    private string _uslString = "1.00E0";

    [ObservableProperty]
    private string _warnHighString = "5.00E-1";

    [ObservableProperty]
    private string _warnLowString = "-5.00E-1";

    [ObservableProperty]
    private string _lslString = "-1.00E0";

    [ObservableProperty]
    private MeasurementStatus _status = MeasurementStatus.Ok;

    [ObservableProperty]
    private string _statusBadgeText = "OK";

    [ObservableProperty]
    private string _statusColorKey = "BrushStatusOk";

    [ObservableProperty]
    private double _bargraphValue = 50.0;

    // Scale Ruler Marker Positions
    [ObservableProperty]
    private double _pointerOffsetY = 120.0; // 0 to 240 px (Vertical Scale needle)

    [ObservableProperty]
    private double _uslOffsetY = 168.0;

    [ObservableProperty]
    private double _warnHighOffsetY = 144.0;

    [ObservableProperty]
    private double _nominalOffsetY = 120.0;

    [ObservableProperty]
    private double _warnLowOffsetY = 96.0;

    [ObservableProperty]
    private double _lslOffsetY = 72.0;

    [ObservableProperty]
    private double _pointerOffsetX = 190.0; // 0 to 380 px (Horizontal Scale needle)

    [ObservableProperty]
    private double _uslOffsetX = 266.0;

    [ObservableProperty]
    private double _warnHighOffsetX = 228.0;

    [ObservableProperty]
    private double _nominalOffsetX = 190.0;

    [ObservableProperty]
    private double _warnLowOffsetX = 152.0;

    [ObservableProperty]
    private double _lslOffsetX = 114.0;

    [ObservableProperty]
    private bool _isFaulted;

    [ObservableProperty]
    private decimal _minValue = 999999m;

    [ObservableProperty]
    private decimal _maxValue = -999999m;

    [ObservableProperty]
    private decimal _tirValue = 0m;

    [ObservableProperty]
    private string _peakTrackingString = "Min: -- | Max: -- | TIR: --";

    public CharacteristicTileViewModel(
        Characteristic characteristic,
        int dimensionIndex = 1,
        string? dimensionLabel = null,
        string? channelSubtitle = null)
    {
        CharacteristicId = characteristic.Id;
        Name = characteristic.Name;
        ChannelId = characteristic.ChannelId;
        ChannelName = $"Probe {characteristic.ChannelId:D2}";
        DimensionIndex = dimensionIndex;
        DimensionLabel = dimensionLabel ?? $"Dimension {dimensionIndex}";
        ChannelSubtitle = channelSubtitle ?? ChannelName;
        Nominal = characteristic.Nominal;
        Usl = characteristic.Usl;
        Lsl = characteristic.Lsl;
        WarningPercent = characteristic.WarningPercent;
        CurrentValue = characteristic.Nominal;
        NominalString = $"{characteristic.Nominal:F4}";

        decimal span = Math.Max(Math.Abs(Usl - Nominal), Math.Abs(Nominal - Lsl)) * 2.5m;
        if (span <= 0) span = 2.5m;
        decimal scaleMin = Nominal - span;
        decimal scaleMax = Nominal + span;
        decimal range = scaleMax - scaleMin;

        decimal warnUpper = Nominal + ((Usl - Nominal) * (decimal)(WarningPercent / 100.0));
        decimal warnLower = Nominal - ((Nominal - Lsl) * (decimal)(WarningPercent / 100.0));

        UslString = $"{Usl - Nominal:+0.00;-0.00;0.00}E0";
        WarnHighString = $"{warnUpper - Nominal:+0.00;-0.00;0.00}E0";
        WarnLowString = $"{warnLower - Nominal:+0.00;-0.00;0.00}E0";
        LslString = $"{Lsl - Nominal:+0.00;-0.00;0.00}E0";

        // Vertical Scale Y coordinates (Height = 240, 0 at bottom)
        UslOffsetY = Math.Clamp((double)((Usl - scaleMin) / range) * 240.0, 0.0, 240.0);
        WarnHighOffsetY = Math.Clamp((double)((warnUpper - scaleMin) / range) * 240.0, 0.0, 240.0);
        NominalOffsetY = Math.Clamp((double)((Nominal - scaleMin) / range) * 240.0, 0.0, 240.0);
        WarnLowOffsetY = Math.Clamp((double)((warnLower - scaleMin) / range) * 240.0, 0.0, 240.0);
        LslOffsetY = Math.Clamp((double)((Lsl - scaleMin) / range) * 240.0, 0.0, 240.0);

        // Horizontal Scale X coordinates (Width = 380, 0 at left)
        UslOffsetX = Math.Clamp((double)((Usl - scaleMin) / range) * 380.0, 0.0, 380.0);
        WarnHighOffsetX = Math.Clamp((double)((warnUpper - scaleMin) / range) * 380.0, 0.0, 380.0);
        NominalOffsetX = Math.Clamp((double)((Nominal - scaleMin) / range) * 380.0, 0.0, 380.0);
        WarnLowOffsetX = Math.Clamp((double)((warnLower - scaleMin) / range) * 380.0, 0.0, 380.0);
        LslOffsetX = Math.Clamp((double)((Lsl - scaleMin) / range) * 380.0, 0.0, 380.0);
    }

    [RelayCommand]
    public void Zero()
    {
        TareOffset = RawDisplayValue;
    }

    [RelayCommand]
    public void Absolute()
    {
        TareOffset = 0m;
    }

    [RelayCommand]
    public void Preset()
    {
        TareOffset = RawDisplayValue - Nominal;
    }

    [RelayCommand]
    public void ClearMinMax()
    {
        MinValue = CurrentValue;
        MaxValue = CurrentValue;
        TirValue = 0m;
        PeakTrackingString = $"Min: {MinValue:F4} | Max: {MaxValue:F4} | TIR: 0.0000";
    }

    public void UpdateReading(decimal rawVal, SampleQuality quality, bool isFault)
    {
        RawDisplayValue = rawVal;
        IsFaulted = isFault;

        if (isFault)
        {
            DisplayValueFormatted = "FAULT";
            DisplayValueString = "FAULT";
            DeviationString = "NO SIGNAL";
            StatusBadgeText = quality.ToString().ToUpperInvariant();
            StatusColorKey = "BrushStatusReject";
            return;
        }

        decimal effectiveVal = rawVal - TareOffset;
        CurrentValue = effectiveVal;

        if (MinValue == 999999m || effectiveVal < MinValue) MinValue = effectiveVal;
        if (MaxValue == -999999m || effectiveVal > MaxValue) MaxValue = effectiveVal;
        TirValue = (MaxValue >= MinValue) ? (MaxValue - MinValue) : 0m;
        PeakTrackingString = $"Min: {MinValue:F4} | Max: {MaxValue:F4} | TIR: {TirValue:F4}";

        // Evaluate Status against Nominal, USL, LSL
        decimal devFromNominal = effectiveVal - Nominal;
        decimal upperTol = Usl - Nominal;
        decimal lowerTol = Nominal - Lsl;

        if (effectiveVal > Usl || effectiveVal < Lsl)
        {
            Status = MeasurementStatus.Reject;
            StatusBadgeText = "FAIL";
            StatusColorKey = "BrushStatusReject";
        }
        else
        {
            decimal warnUpper = Nominal + (upperTol * (decimal)(WarningPercent / 100.0));
            decimal warnLower = Nominal - (lowerTol * (decimal)(WarningPercent / 100.0));
            if (effectiveVal > warnUpper || effectiveVal < warnLower)
            {
                Status = MeasurementStatus.Warning;
                StatusBadgeText = "WARN";
                StatusColorKey = "BrushStatusWarning";
            }
            else
            {
                Status = MeasurementStatus.Ok;
                StatusBadgeText = "OK";
                StatusColorKey = "BrushStatusOk";
            }
        }

        DisplayValueFormatted = effectiveVal.ToString("0.0000", CultureInfo.InvariantCulture);
        DisplayValueString = effectiveVal.ToString("+0.0000;-0.0000;0.0000", CultureInfo.InvariantCulture) + " mm";
        DeviationString = $"Δ: {devFromNominal:+0.0000;-0.0000;0.0000} mm";

        // Needle coordinates on ±2.5 span scale
        decimal span = Math.Max(Math.Abs(Usl - Nominal), Math.Abs(Nominal - Lsl)) * 2.5m;
        if (span <= 0) span = 2.5m;
        decimal scaleMin = Nominal - span;
        decimal scaleMax = Nominal + span;
        decimal range = scaleMax - scaleMin;

        double fraction = (double)((effectiveVal - scaleMin) / range);
        fraction = Math.Clamp(fraction, 0.0, 1.0);

        BargraphValue = fraction * 100.0;
        PointerOffsetY = Math.Clamp(fraction * 240.0, 4.0, 236.0);
        PointerOffsetX = Math.Clamp(fraction * 380.0, 4.0, 376.0);
    }
}
