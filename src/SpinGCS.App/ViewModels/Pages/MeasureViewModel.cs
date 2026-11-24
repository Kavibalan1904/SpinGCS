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
        if (fullPart?.Characteristics != null)
        {
            foreach (var ch in fullPart.Characteristics.OrderBy(c => c.ChannelId))
            {
                string chName = $"Probe {ch.ChannelId:D2}";
                CharacteristicTiles.Add(new CharacteristicTileViewModel(ch, chName));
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
    private string _displayValueString = "+0.0000 mm";

    [ObservableProperty]
    private string _deviationString = "Δ: +0.0000";

    [ObservableProperty]
    private string _nominalString = "Nom: 0.0000";

    [ObservableProperty]
    private string _uslString = "+0.0000";

    [ObservableProperty]
    private string _lslString = "-0.0000";

    [ObservableProperty]
    private MeasurementStatus _status = MeasurementStatus.Ok;

    [ObservableProperty]
    private string _statusBadgeText = "OK";

    [ObservableProperty]
    private string _statusColorKey = "BrushStatusOk";

    [ObservableProperty]
    private double _bargraphValue = 50.0;

    [ObservableProperty]
    private double _pointerOffsetY = 100.0; // 0 to 200 px for vertical gauge needle

    [ObservableProperty]
    private double _pointerOffsetX = 130.0; // 0 to 260 px for horizontal gauge needle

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

    public CharacteristicTileViewModel(Characteristic characteristic, string? channelName = null)
    {
        CharacteristicId = characteristic.Id;
        Name = characteristic.Name;
        ChannelId = characteristic.ChannelId;
        ChannelName = channelName ?? $"Probe {characteristic.ChannelId:D2}";
        Nominal = characteristic.Nominal;
        Usl = characteristic.Usl;
        Lsl = characteristic.Lsl;
        WarningPercent = characteristic.WarningPercent;
        CurrentValue = characteristic.Nominal;
        NominalString = $"Nom: {characteristic.Nominal:F4}";
        UslString = $"{characteristic.Usl:F4}";
        LslString = $"{characteristic.Lsl:F4}";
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

        DisplayValueString = effectiveVal.ToString("+0.0000;-0.0000;0.0000", CultureInfo.InvariantCulture) + " mm";
        DeviationString = $"Δ: {devFromNominal:+0.0000;-0.0000;0.0000} mm";

        // Needle and Bar calculations:
        decimal tolSpan = Usl - Lsl;
        if (tolSpan <= 0) tolSpan = 0.04m;

        // Display range extends 30% beyond USL and LSL for fail zones
        decimal displayMin = Lsl - (tolSpan * 0.3m);
        decimal displayMax = Usl + (tolSpan * 0.3m);
        decimal displayRange = displayMax - displayMin;

        double normalizedFraction = (double)((effectiveVal - displayMin) / displayRange);
        normalizedFraction = Math.Clamp(normalizedFraction, 0.0, 1.0);

        BargraphValue = normalizedFraction * 100.0;
        // Vertical bar height is 200px -> PointerOffsetY from bottom = 200 * normalizedFraction
        PointerOffsetY = Math.Clamp(normalizedFraction * 200.0, 4.0, 196.0);
        // Horizontal bar width is 260px -> PointerOffsetX from left = 260 * normalizedFraction
        PointerOffsetX = Math.Clamp(normalizedFraction * 260.0, 4.0, 256.0);
    }
}
