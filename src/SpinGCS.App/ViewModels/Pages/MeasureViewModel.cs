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
            foreach (var ch in fullPart.Characteristics)
            {
                CharacteristicTiles.Add(new CharacteristicTileViewModel(ch));
            }
        }
    }

    private void UpdateLiveTileReadings()
    {
        if (CharacteristicTiles.Count == 0) return;

        foreach (var tile in CharacteristicTiles)
        {
            var reading = _acquisitionEngine.GetLatestReading(tile.ChannelId);
            decimal val = reading.DisplayValue;
            var status = _partService.EvaluateStatus(val, tile.Nominal, tile.Usl, tile.Lsl, tile.WarningPercent);

            tile.UpdateReading(val, status, reading.Quality, reading.IsFaulted);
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
    public decimal Nominal { get; }
    public decimal Usl { get; }
    public decimal Lsl { get; }
    public double WarningPercent { get; }

    [ObservableProperty]
    private decimal _currentValue;

    [ObservableProperty]
    private string _displayValueString = "0.0000 mm";

    [ObservableProperty]
    private MeasurementStatus _status = MeasurementStatus.Ok;

    [ObservableProperty]
    private string _statusBadgeText = "OK";

    [ObservableProperty]
    private string _statusColorKey = "BrushStatusOk";

    [ObservableProperty]
    private double _bargraphValue = 50.0; // 0 to 100 percentage between LSL and USL

    [ObservableProperty]
    private bool _isFaulted;

    public CharacteristicTileViewModel(Characteristic characteristic)
    {
        CharacteristicId = characteristic.Id;
        Name = characteristic.Name;
        ChannelId = characteristic.ChannelId;
        Nominal = characteristic.Nominal;
        Usl = characteristic.Usl;
        Lsl = characteristic.Lsl;
        WarningPercent = characteristic.WarningPercent;
        CurrentValue = characteristic.Nominal;
    }

    public void UpdateReading(decimal val, MeasurementStatus newStatus, SampleQuality quality, bool isFault)
    {
        CurrentValue = val;
        Status = newStatus;
        IsFaulted = isFault;

        if (isFault)
        {
            DisplayValueString = "FAULT";
            StatusBadgeText = quality.ToString().ToUpperInvariant();
            StatusColorKey = "BrushStatusReject";
            return;
        }

        DisplayValueString = val.ToString("+0.0000;-0.0000;0.0000", CultureInfo.InvariantCulture) + " mm";
        StatusBadgeText = newStatus switch
        {
            MeasurementStatus.Ok => "OK",
            MeasurementStatus.Warning => "WARN",
            MeasurementStatus.Reject => "REJECT",
            _ => "UNKNOWN"
        };

        StatusColorKey = newStatus switch
        {
            MeasurementStatus.Ok => "BrushStatusOk",
            MeasurementStatus.Warning => "BrushStatusWarning",
            MeasurementStatus.Reject => "BrushStatusReject",
            _ => "BrushTextSecondary"
        };

        // Normalize value between LSL (0%) and USL (100%)
        decimal totalTol = Usl - Lsl;
        if (totalTol > 0)
        {
            double pct = (double)((val - Lsl) / totalTol) * 100.0;
            BargraphValue = Math.Clamp(pct, 0.0, 100.0);
        }
        else
        {
            BargraphValue = 50.0;
        }
    }
}
