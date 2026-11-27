using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.Application.Acquisition;
using SpinGCS.Application.Calibrations;
using SpinGCS.Application.Formulas;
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
    private readonly IPartScreenLayoutService _screenLayoutService;
    private readonly IUserPreferencesService? _userPreferences;
    private bool _isInitializing;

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

    // Filtered Tiles for live display based on Orbit GCS Screen Layout limits
    public ObservableCollection<CharacteristicTileViewModel> DisplayedTiles { get; } = [];

    [ObservableProperty]
    private int _currentPageIndex = 0;

    [ObservableProperty]
    private int _totalBarsCount = 8;

    [ObservableProperty]
    private int _barsPerPage = 3;

    [ObservableProperty]
    private string _pageInfoText = "Channels 1–3 of 8";

    [ObservableProperty]
    private bool _canGoPreviousPage;

    [ObservableProperty]
    private bool _canGoNextPage;

    [ObservableProperty]
    private bool _hasMultiplePages;

    [ObservableProperty]
    private string _nextButtonText = "Next 3 ▶";

    [ObservableProperty]
    private string _prevButtonText = "◀ Prev 3";

    [RelayCommand]
    public void NextPage()
    {
        if (CanGoNextPage)
        {
            CurrentPageIndex++;
            RefreshDisplayedTiles();
        }
    }

    [RelayCommand]
    public void PreviousPage()
    {
        if (CanGoPreviousPage)
        {
            CurrentPageIndex--;
            RefreshDisplayedTiles();
        }
    }

    public void RefreshDisplayedTiles()
    {
        if (CharacteristicTiles.Count == 0)
        {
            DisplayedTiles.Clear();
            HasMultiplePages = false;
            CanGoPreviousPage = false;
            CanGoNextPage = false;
            PageInfoText = string.Empty;
            return;
        }

        var layout = _screenLayoutService?.GetLayout(SelectedPart?.Id ?? 0)
            ?? new PartScreenLayout { VerticalBarsCount = 8, HorizontalBarsCount = 8, NumericReadoutCount = 8 };

        int limit = 8;
        if (IsHorizontalBarsMode)
        {
            limit = layout.HorizontalBarsCount;
        }
        else if (IsDroMatrixMode)
        {
            limit = layout.NumericReadoutCount;
        }
        else
        {
            // Column gauges or Vertical scales
            limit = layout.VerticalBarsCount;
        }

        limit = Math.Clamp(limit, 1, CharacteristicTiles.Count);
        TotalBarsCount = limit;

        if (IsColumnBarsMode || IsVerticalBarsMode)
        {
            // Show 4 column gauges per screen (Orbit GCS style) or 3 vertical scales
            BarsPerPage = IsColumnBarsMode ? 4 : 3;
            NextButtonText = $"Next {BarsPerPage} ▶";
            PrevButtonText = $"◀ Prev {BarsPerPage}";

            int maxPages = Math.Max(1, (int)Math.Ceiling((double)TotalBarsCount / BarsPerPage));
            if (CurrentPageIndex >= maxPages)
            {
                CurrentPageIndex = maxPages - 1;
            }
            if (CurrentPageIndex < 0)
            {
                CurrentPageIndex = 0;
            }

            int startIndex = CurrentPageIndex * BarsPerPage;
            int count = Math.Min(BarsPerPage, TotalBarsCount - startIndex);

            HasMultiplePages = TotalBarsCount > BarsPerPage;
            CanGoPreviousPage = CurrentPageIndex > 0;
            CanGoNextPage = (CurrentPageIndex + 1) * BarsPerPage < TotalBarsCount;

            int endChannel = Math.Min(startIndex + count, TotalBarsCount);
            PageInfoText = TotalBarsCount > BarsPerPage
                ? $"Channels {startIndex + 1}–{endChannel} of {TotalBarsCount}"
                : $"Channels 1–{TotalBarsCount}";

            DisplayedTiles.Clear();
            for (int i = 0; i < count; i++)
            {
                DisplayedTiles.Add(CharacteristicTiles[startIndex + i]);
            }
        }
        else if (IsHorizontalBarsMode)
        {
            // Horizontal scales: 7 rows fit comfortably per screen
            BarsPerPage = 7;
            int maxPages = TotalBarsCount > BarsPerPage ? (TotalBarsCount - BarsPerPage + 1) : 1;

            if (CurrentPageIndex >= maxPages)
            {
                CurrentPageIndex = maxPages - 1;
            }
            if (CurrentPageIndex < 0)
            {
                CurrentPageIndex = 0;
            }

            int startIndex = CurrentPageIndex; // sliding offset: page 0 -> bars 1-7, page 1 -> bars 2-8
            int count = Math.Min(BarsPerPage, TotalBarsCount - startIndex);

            HasMultiplePages = TotalBarsCount > BarsPerPage;
            CanGoPreviousPage = CurrentPageIndex > 0;
            CanGoNextPage = CurrentPageIndex < maxPages - 1;

            NextButtonText = CurrentPageIndex == 0 ? "See 8th Bar ▶" : "Next ▶";
            PrevButtonText = "◀ See 1st Bar";

            int startChan = startIndex + 1;
            int endChan = startIndex + count;
            PageInfoText = TotalBarsCount > BarsPerPage
                ? (CurrentPageIndex == 0 ? $"Channels 1–7 of {TotalBarsCount}" : $"Channels {startChan}–{endChan} (8th Bar)")
                : $"Channels 1–{TotalBarsCount}";

            DisplayedTiles.Clear();
            for (int i = 0; i < count; i++)
            {
                DisplayedTiles.Add(CharacteristicTiles[startIndex + i]);
            }
        }
        else
        {
            HasMultiplePages = false;
            CanGoPreviousPage = false;
            CanGoNextPage = false;
            PageInfoText = $"Channels 1–{limit}";

            DisplayedTiles.Clear();
            for (int i = 0; i < limit; i++)
            {
                DisplayedTiles.Add(CharacteristicTiles[i]);
            }
        }
    }

    // Subgroup Stats
    [ObservableProperty]
    private string _lastSubgroupStats = "X̄: --.---- | R: --.---- | Captured: 0";

    [ObservableProperty]
    private string _statusBannerMessage = "Select Part Program and Start Batch to begin inspection.";

    [ObservableProperty]
    private long _latchSpreadMicroseconds;

    // Display Modes (Orbit GCS visual options)
    [ObservableProperty]
    private bool _isColumnBarsMode = true;

    [ObservableProperty]
    private bool _isVerticalBarsMode = false;

    [ObservableProperty]
    private bool _isHorizontalBarsMode = false;

    [ObservableProperty]
    private bool _isDroMatrixMode = false;

    [ObservableProperty]
    private bool _isCardsMode = false;

    [RelayCommand]
    public void SetDisplayMode(string mode)
    {
        IsColumnBarsMode = (mode == "Column");
        IsVerticalBarsMode = (mode == "Vertical" || mode == "Needle" || mode == "Ruler");
        IsHorizontalBarsMode = (mode == "Horizontal");
        IsDroMatrixMode = (mode == "Dro");
        IsCardsMode = (mode == "Cards");
        CurrentPageIndex = 0;
        if (!_isInitializing)
        {
            _userPreferences?.Update(p => p.MeasureDisplayMode = mode);
        }
        RefreshDisplayedTiles();
        StatusBannerMessage = $"Viewing mode: {(IsColumnBarsMode ? "Column Gauges" : IsVerticalBarsMode ? "Vertical Scales" : IsDroMatrixMode ? "Big DRO Screen" : IsHorizontalBarsMode ? "Horizontal Analogue Scales" : "Card Tiles")}";
    }

    [ObservableProperty]
    private bool _isDisplaySettingsOpen;

    [ObservableProperty]
    private int _verticalBarsReadoutCount = 8;

    [ObservableProperty]
    private int _horizontalBarsReadoutCount = 8;

    [ObservableProperty]
    private int _numericReadoutCount = 8;

    [ObservableProperty]
    private int _decimalPlaces = 3;

    partial void OnDecimalPlacesChanged(int value)
    {
        int clamped = Math.Clamp(value, 0, 6);
        if (clamped != value)
        {
            DecimalPlaces = clamped;
            return;
        }

        if (!_isInitializing)
        {
            _userPreferences?.Update(p => p.DecimalPlaces = clamped);
        }

        foreach (var tile in CharacteristicTiles)
        {
            tile.SetResolution(clamped);
        }
    }

    [RelayCommand]
    public void IncrementDecimalPlaces()
    {
        DecimalPlaces = Math.Min(6, DecimalPlaces + 1);
    }

    [RelayCommand]
    public void DecrementDecimalPlaces()
    {
        DecimalPlaces = Math.Max(0, DecimalPlaces - 1);
    }

    [RelayCommand]
    public void SetDecimalPlaces(string countStr)
    {
        if (int.TryParse(countStr, out int count))
        {
            DecimalPlaces = Math.Clamp(count, 0, 6);
        }
    }

    private bool _isSyncingLayout;

    partial void OnVerticalBarsReadoutCountChanged(int value)
    {
        if (_isSyncingLayout) return;
        SyncScreenLayout();
    }

    partial void OnHorizontalBarsReadoutCountChanged(int value)
    {
        if (_isSyncingLayout) return;
        SyncScreenLayout();
    }

    partial void OnNumericReadoutCountChanged(int value)
    {
        if (_isSyncingLayout) return;
        SyncScreenLayout();
    }

    [RelayCommand]
    public void OpenDisplaySettings()
    {
        _isSyncingLayout = true;
        try
        {
            int partId = SelectedPart?.Id ?? 0;
            var layout = _screenLayoutService?.GetLayout(partId)
                ?? new PartScreenLayout { VerticalBarsCount = 8, HorizontalBarsCount = 8, NumericReadoutCount = 8 };

            VerticalBarsReadoutCount = layout.VerticalBarsCount;
            HorizontalBarsReadoutCount = layout.HorizontalBarsCount;
            NumericReadoutCount = layout.NumericReadoutCount;
        }
        finally
        {
            _isSyncingLayout = false;
        }
        IsDisplaySettingsOpen = true;
    }

    [RelayCommand]
    public void CloseDisplaySettings()
    {
        IsDisplaySettingsOpen = false;
    }

    [RelayCommand]
    public void IncrementVerticalBars()
    {
        VerticalBarsReadoutCount = Math.Min(32, VerticalBarsReadoutCount + 1);
        SyncScreenLayout();
    }

    [RelayCommand]
    public void DecrementVerticalBars()
    {
        VerticalBarsReadoutCount = Math.Max(1, VerticalBarsReadoutCount - 1);
        SyncScreenLayout();
    }

    [RelayCommand]
    public void IncrementHorizontalBars()
    {
        HorizontalBarsReadoutCount = Math.Min(32, HorizontalBarsReadoutCount + 1);
        SyncScreenLayout();
    }

    [RelayCommand]
    public void DecrementHorizontalBars()
    {
        HorizontalBarsReadoutCount = Math.Max(1, HorizontalBarsReadoutCount - 1);
        SyncScreenLayout();
    }

    [RelayCommand]
    public void IncrementNumericReadout()
    {
        NumericReadoutCount = Math.Min(32, NumericReadoutCount + 1);
        SyncScreenLayout();
    }

    [RelayCommand]
    public void DecrementNumericReadout()
    {
        NumericReadoutCount = Math.Max(1, NumericReadoutCount - 1);
        SyncScreenLayout();
    }

    [RelayCommand]
    public void SetQuickChannelsCount(object? param)
    {
        int count = 4;
        if (param is int iVal) count = iVal;
        else if (param is string strVal && int.TryParse(strVal, out int parsed)) count = parsed;

        if (count <= 0)
        {
            count = Math.Max(1, CharacteristicTiles.Count);
        }

        if (IsHorizontalBarsMode)
        {
            HorizontalBarsReadoutCount = Math.Clamp(count, 1, 32);
        }
        else if (IsDroMatrixMode)
        {
            NumericReadoutCount = Math.Clamp(count, 1, 32);
        }
        else
        {
            VerticalBarsReadoutCount = Math.Clamp(count, 1, 32);
        }
        SyncScreenLayout();
    }

    private void SyncScreenLayout()
    {
        if (_isSyncingLayout) return;
        if (SelectedPart != null && _screenLayoutService != null)
        {
            _screenLayoutService.SaveLayout(SelectedPart.Id, new PartScreenLayout
            {
                VerticalBarsCount = Math.Clamp(VerticalBarsReadoutCount, 1, 32),
                HorizontalBarsCount = Math.Clamp(HorizontalBarsReadoutCount, 1, 32),
                NumericReadoutCount = Math.Clamp(NumericReadoutCount, 1, 32)
            });
        }
        RefreshDisplayedTiles();
    }

    [RelayCommand]
    public void CycleDisplayMode()
    {
        if (IsColumnBarsMode)
        {
            SetDisplayMode("Vertical");
        }
        else if (IsVerticalBarsMode)
        {
            SetDisplayMode("Dro");
        }
        else if (IsDroMatrixMode)
        {
            SetDisplayMode("Horizontal");
        }
        else
        {
            SetDisplayMode("Column");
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
        ICalibrationService calibrationService,
        IPartScreenLayoutService screenLayoutService,
        DimensionEditorViewModel dimensionEditor,
        IUserPreferencesService? userPreferences = null)
    {
        _measurementService = measurementService;
        _partService = partService;
        _acquisitionEngine = acquisitionEngine;
        _sessionService = sessionService;
        _calibrationService = calibrationService;
        _screenLayoutService = screenLayoutService;
        _dimensionEditor = dimensionEditor;
        _userPreferences = userPreferences;

        if (_userPreferences != null)
        {
            _isInitializing = true;
            var prefs = _userPreferences.Current;
            _decimalPlaces = Math.Clamp(prefs.DecimalPlaces, 0, 6);
            if (!string.IsNullOrWhiteSpace(prefs.SelectedShift))
            {
                _shiftInput = prefs.SelectedShift;
            }
            if (!string.IsNullOrWhiteSpace(prefs.MeasureDisplayMode))
            {
                SetDisplayMode(prefs.MeasureDisplayMode);
            }
            _isInitializing = false;
        }

        _screenLayoutService.LayoutChanged += (partId, layout) =>
        {
            if (SelectedPart == null || SelectedPart.Id == partId || partId == 0)
            {
                System.Windows.Application.Current?.Dispatcher?.Invoke(RefreshDisplayedTiles);
            }
        };

        _refreshTimer = new System.Timers.Timer(50); // 20 Hz UI refresh rate
        _refreshTimer.Elapsed += (_, _) => UpdateLiveTileReadings();
        _refreshTimer.Start();

        _ = InitializeAsync();
    }

    [ObservableProperty]
    private DimensionEditorViewModel _dimensionEditor;

    [ObservableProperty]
    private bool _isDimensionEditorOpen;

    [RelayCommand]
    public async Task OpenDimensionEditorAsync()
    {
        if (SelectedPart != null)
        {
            await DimensionEditor.InitializeAsync(SelectedPart.Id);
            IsDimensionEditorOpen = true;
        }
        else
        {
            StatusBannerMessage = "Please select an Active Part Program to configure dimensions.";
        }
    }

    [RelayCommand]
    public async Task CloseDimensionEditorAsync()
    {
        IsDimensionEditorOpen = false;
        if (SelectedPart != null)
        {
            await LoadCharacteristicsForPartAsync(SelectedPart);
        }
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
                int? savedPartId = _userPreferences?.Current.SelectedPartId;
                SelectedPart = (savedPartId.HasValue
                    ? AvailableParts.FirstOrDefault(p => p.Id == savedPartId.Value)
                    : null) ?? AvailableParts[0];
            }

            // Once the software is booted up and ready, run gauge self-test sweep to max and return to zero default
            _ = RunBootSweepAsync();
        }
        catch (Exception ex)
        {
            StatusBannerMessage = $"Initialization error: {ex.Message}";
        }
    }

    private static bool _hasCompletedBootSweep;
    private static bool _isBootSweepRunning;

    [ObservableProperty]
    private bool _isBootSweepActive;

    [RelayCommand]
    public async Task RunBootSweepAsync()
    {
        if (_hasCompletedBootSweep || _isBootSweepRunning) return;
        _isBootSweepRunning = true;

        try
        {
            await Task.Delay(400);
            int waitCount = 0;
            while (CharacteristicTiles.Count == 0 && waitCount < 20)
            {
                await Task.Delay(100);
                waitCount++;
            }
            if (CharacteristicTiles.Count == 0) return;

            _hasCompletedBootSweep = true;

            IsBootSweepActive = true;
            StatusBannerMessage = "Scale self-test sweep initializing (0 ➔ MAX ➔ 0)...";

            int steps = 35;
            int delayMs = 20;

            // Phase 1: Sweep from 0 to Maximum value (0.0 -> 1.0)
            for (int i = 0; i <= steps; i++)
            {
                double progress = (double)i / steps;
                double factor = Math.Sin(progress * Math.PI / 2.0);
                ApplySweepToTiles(factor);
                await Task.Delay(delayMs);
            }

            await Task.Delay(120);

            // Phase 2: Sweep back from Maximum value to Zero (1.0 -> 0.0)
            for (int i = steps; i >= 0; i--)
            {
                double progress = (double)i / steps;
                double factor = Math.Sin(progress * Math.PI / 2.0);
                ApplySweepToTiles(factor);
                await Task.Delay(delayMs);
            }

            IsBootSweepActive = false;

            // Immediately update live readings from the acquisition engine
            UpdateLiveTileReadings();

            // Zero is the default: tare all active channels to current resting probe positions
            ZeroAll();
            StatusBannerMessage = "System ready. All scales zeroed (0.0000 mm default). Inspection active.";
        }
        finally
        {
            _isBootSweepRunning = false;
        }
    }

    private void ApplySweepToTiles(double factor)
    {
        foreach (var tile in CharacteristicTiles)
        {
            double max = tile.Config != null && tile.Config.ScaleMax > 0
                ? tile.Config.ScaleMax
                : (double)tile.UpperTol * 2.5;

            if (max <= 0) max = 1.0;

            decimal sweepValue = (decimal)(factor * max);
            tile.UpdateSweepReading(sweepValue);
        }
    }

    partial void OnShiftInputChanged(string value)
    {
        if (!_isInitializing && !string.IsNullOrWhiteSpace(value))
        {
            _userPreferences?.Update(p => p.SelectedShift = value);
        }
    }

    partial void OnSelectedPartChanged(Part? value)
    {
        if (!_isInitializing && value != null)
        {
            _userPreferences?.Update(p => p.SelectedPartId = value.Id);
        }
        _ = LoadCharacteristicsForPartAsync(value);
    }

    private async Task LoadCharacteristicsForPartAsync(Part? part)
    {
        CharacteristicTiles.Clear();
        CurrentPageIndex = 0;
        if (part == null) return;

        var fullPart = await _partService.GetPartWithCharacteristicsAsync(part.Id);
        var existingChars = fullPart?.Characteristics?
            .Where(c => !c.IsDeleted)
            .OrderBy(c => c.Id)
            .ToList() ?? [];

        for (int i = 1; i <= existingChars.Count; i++)
        {
            var ch = existingChars[i - 1];
            string chName = $"Probe {ch.ChannelId:D2}";
            var tile = new CharacteristicTileViewModel(ch, i, ch.Name, chName);
            if (!string.IsNullOrWhiteSpace(ch.FormulaJson))
            {
                try
                {
                    var cfg = JsonSerializer.Deserialize<DimensionConfig>(ch.FormulaJson);
                    if (cfg != null) tile.ApplyConfig(cfg);
                }
                catch { }
            }
            tile.SetResolution(DecimalPlaces);
            CharacteristicTiles.Add(tile);
        }
        RefreshDisplayedTiles();
    }

    private void UpdateLiveTileReadings()
    {
        if (CharacteristicTiles.Count == 0 || IsBootSweepActive) return;

        foreach (var tile in CharacteristicTiles)
        {
            if (tile.HasFormula && tile.Config?.ParameterMappings.Count > 0)
            {
                var dict = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                bool hasFault = false;
                SampleQuality quality = SampleQuality.Good;

                foreach (var (paramKey, chId) in tile.Config.ParameterMappings)
                {
                    var chReading = _acquisitionEngine.GetLatestReading(chId);
                    dict[paramKey] = (double)chReading.DisplayValue;
                    if (chReading.IsFaulted) hasFault = true;
                    if (chReading.Quality != SampleQuality.Good) quality = chReading.Quality;
                }

                double val = FormulaEngine.Evaluate(tile.Config.FormulaExpression, dict);
                tile.UpdateReading((decimal)val, quality, hasFault);
            }
            else
            {
                var reading = _acquisitionEngine.GetLatestReading(tile.ChannelId);
                tile.UpdateReading(reading.DisplayValue, reading.Quality, reading.IsFaulted);
            }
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
    public string DimensionLabel { get; set; }
    public string ChannelSubtitle { get; set; }
    public decimal Nominal { get; set; }
    public decimal Usl { get; set; }
    public decimal Lsl { get; set; }
    public double WarningPercent { get; set; }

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
    private double _pointerOffsetY = 150.0; // Center Y=150 on Height=300 canvas

    [ObservableProperty]
    private double _uslOffsetY = 124.0;

    [ObservableProperty]
    private double _warnHighOffsetY = 137.0;

    [ObservableProperty]
    private double _nominalOffsetY = 150.0;

    [ObservableProperty]
    private double _warnLowOffsetY = 163.0;

    [ObservableProperty]
    private double _lslOffsetY = 176.0;

    [ObservableProperty]
    private double _pointerOffsetX = 220.0; // Center X=220 on Width=440 canvas

    [ObservableProperty]
    private double _uslOffsetX = 260.0;

    [ObservableProperty]
    private double _warnHighOffsetX = 240.0;

    [ObservableProperty]
    private double _nominalOffsetX = 220.0;

    [ObservableProperty]
    private double _warnLowOffsetX = 200.0;

    [ObservableProperty]
    private double _lslOffsetX = 180.0;

    [ObservableProperty]
    private bool _showLimitMarkers = false;

    [ObservableProperty]
    private bool _isZeroMode = true; // Default to relative Zero/Mastering mode so 0.0000 rests at center 0.00E0

    [ObservableProperty]
    private bool _isAbsMode = false;

    [ObservableProperty]
    private bool _isPresetMode = false;

    [ObservableProperty]
    private string _zeroButtonBackground = "#E3F2FD";

    [ObservableProperty]
    private string _zeroButtonBorder = "#1976D2";

    [ObservableProperty]
    private string _zeroButtonForeground = "#0D47A1";

    [ObservableProperty]
    private string _absButtonBackground = "#F5F5F5";

    [ObservableProperty]
    private string _absButtonBorder = "#CCCCCC";

    [ObservableProperty]
    private string _absButtonForeground = "#424242";

    [ObservableProperty]
    private string _presetButtonBackground = "#F5F5F5";

    [ObservableProperty]
    private string _presetButtonBorder = "#CCCCCC";

    [ObservableProperty]
    private string _presetButtonForeground = "#424242";

    private bool _hasInitialTare;

    [ObservableProperty]
    private string _uslTextColor = "#000000";

    [ObservableProperty]
    private string _lslTextColor = "#000000";

    public DimensionConfig? Config { get; set; }
    public bool HasFormula => Config != null && !string.IsNullOrWhiteSpace(Config.FormulaExpression);

    [ObservableProperty]
    private string _displayMode = "Track"; // Track, Peak+, Peak-, Diff

    [ObservableProperty]
    private int _resolution = 3;

    [ObservableProperty]
    private string _units = "mm";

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

    // Column Gauge (Filled Bar Representation from Orbit GCS)
    [ObservableProperty]
    private string _columnBarBrush = "#43A047"; // Green by default

    [ObservableProperty]
    private double _columnBarTopY = 264.0;

    [ObservableProperty]
    private double _columnBarHeight;

    [ObservableProperty]
    private double _columnLiveLineY = 264.0;

    [ObservableProperty]
    private double _columnUslY = 72.0;

    [ObservableProperty]
    private double _columnWarnHighY = 96.0;

    [ObservableProperty]
    private double _columnWarnLowY = 192.0;

    [ObservableProperty]
    private double _columnLslY = 216.0;

    [ObservableProperty]
    private double _columnUslLabelTopY = 66.0;

    [ObservableProperty]
    private double _columnLslLabelTopY = 210.0;

    [ObservableProperty]
    private string _columnUslLabelText = "0.0200";

    [ObservableProperty]
    private string _columnLslLabelText = "-0.0200";

    [ObservableProperty]
    private string _scaleTick10Text = "5.0000";

    [ObservableProperty]
    private string _scaleTick9Text = "4.0000";

    [ObservableProperty]
    private string _scaleTick8Text = "3.0000";

    [ObservableProperty]
    private string _scaleTick7Text = "2.0000";

    [ObservableProperty]
    private string _scaleTick6Text = "1.0000";

    [ObservableProperty]
    private string _scaleTick5Text = "0.0000";

    [ObservableProperty]
    private string _scaleTick4Text = "-1.0000";

    [ObservableProperty]
    private string _scaleTick3Text = "-2.0000";

    [ObservableProperty]
    private string _scaleTick2Text = "-3.0000";

    [ObservableProperty]
    private string _scaleTick1Text = "-4.0000";

    [ObservableProperty]
    private string _scaleTick0Text = "-5.0000";

    [ObservableProperty]
    private string _columnScaleMaxText = "1.0000";

    [ObservableProperty]
    private string _columnScaleMinText = "0.0000";

    [ObservableProperty]
    private string _columnScale100Text = "+0.0500";

    [ObservableProperty]
    private string _columnScale75Text = "+0.0250";

    [ObservableProperty]
    private string _columnScale50Text = "0.0000";

    [ObservableProperty]
    private string _columnScale25Text = "-0.0250";

    [ObservableProperty]
    private string _columnScale0Text = "-0.0500";

    public decimal UpperTol => (Usl > Nominal) ? (Usl - Nominal) : 0.0200m;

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

        UslString = "1.00E0";
        WarnHighString = "5.00E-1";
        WarnLowString = "-5.00E-1";
        LslString = "-1.00E0";

        // Vertical Scale Y coordinates on Canvas Height=300 (Top=20, Center=150, Bottom=280)
        UslOffsetY = 124.0;
        WarnHighOffsetY = 137.0;
        NominalOffsetY = 150.0;
        WarnLowOffsetY = 163.0;
        LslOffsetY = 176.0;

        // Horizontal Scale X coordinates on Canvas Width=440 (Left=20, Center=220, Right=420)
        LslOffsetX = 180.0;
        WarnLowOffsetX = 200.0;
        NominalOffsetX = 220.0;
        WarnHighOffsetX = 240.0;
        UslOffsetX = 260.0;

        ShowLimitMarkers = (dimensionIndex == 1);
        if (ShowLimitMarkers)
        {
            UslTextColor = "#D32F2F";
            LslTextColor = "#D32F2F";
        }
        UpdateModeStyles();
    }

    public void UpdateModeStyles()
    {
        if (IsZeroMode)
        {
            ZeroButtonBackground = "#E3F2FD";
            ZeroButtonBorder = "#1976D2";
            ZeroButtonForeground = "#0D47A1";

            AbsButtonBackground = "#F5F5F5";
            AbsButtonBorder = "#CCCCCC";
            AbsButtonForeground = "#424242";

            PresetButtonBackground = "#F5F5F5";
            PresetButtonBorder = "#CCCCCC";
            PresetButtonForeground = "#424242";
        }
        else if (IsAbsMode)
        {
            AbsButtonBackground = "#E3F2FD";
            AbsButtonBorder = "#1976D2";
            AbsButtonForeground = "#0D47A1";

            ZeroButtonBackground = "#F5F5F5";
            ZeroButtonBorder = "#CCCCCC";
            ZeroButtonForeground = "#424242";

            PresetButtonBackground = "#F5F5F5";
            PresetButtonBorder = "#CCCCCC";
            PresetButtonForeground = "#424242";
        }
        else if (IsPresetMode)
        {
            PresetButtonBackground = "#E3F2FD";
            PresetButtonBorder = "#1976D2";
            PresetButtonForeground = "#0D47A1";

            ZeroButtonBackground = "#F5F5F5";
            ZeroButtonBorder = "#CCCCCC";
            ZeroButtonForeground = "#424242";

            AbsButtonBackground = "#F5F5F5";
            AbsButtonBorder = "#CCCCCC";
            AbsButtonForeground = "#424242";
        }
    }

    public void ApplyConfig(DimensionConfig cfg)
    {
        Config = cfg;
        DimensionLabel = cfg.Name;
        DisplayMode = cfg.DisplayMode;
        Resolution = cfg.Resolution;
        Units = cfg.Units;

        Nominal = (decimal)cfg.Preset;
        Usl = (decimal)(cfg.Preset + cfg.FailMax);
        Lsl = (decimal)(cfg.Preset + cfg.FailMin);

        if (cfg.FailMax > 0)
        {
            WarningPercent = (cfg.WarningMax / cfg.FailMax) * 100.0;
        }

        UslString = $"{cfg.FailMax:+0.00E0;-0.00E0;0.00E0}";
        WarnHighString = $"{cfg.WarningMax:+0.00E0;-0.00E0;0.00E0}";
        WarnLowString = $"{cfg.WarningMin:+0.00E0;-0.00E0;0.00E0}";
        LslString = $"{cfg.FailMin:+0.00E0;-0.00E0;0.00E0}";

        if (!string.IsNullOrWhiteSpace(cfg.FormulaName) && cfg.FormulaName != "None")
        {
            ChannelSubtitle = cfg.FormulaName;
        }
    }

    [RelayCommand]
    public void Zero()
    {
        TareOffset = RawDisplayValue;
        IsZeroMode = true;
        IsAbsMode = false;
        IsPresetMode = false;
        _hasInitialTare = true;
        UpdateModeStyles();
        UpdateReading(RawDisplayValue, SampleQuality.Good, IsFaulted);
    }

    [RelayCommand]
    public void Absolute()
    {
        TareOffset = 0m;
        IsZeroMode = false;
        IsAbsMode = true;
        IsPresetMode = false;
        UpdateModeStyles();
        UpdateReading(RawDisplayValue, SampleQuality.Good, IsFaulted);
    }

    [RelayCommand]
    public void Preset()
    {
        TareOffset = RawDisplayValue - Nominal;
        IsZeroMode = false;
        IsAbsMode = false;
        IsPresetMode = true;
        UpdateModeStyles();
        UpdateReading(RawDisplayValue, SampleQuality.Good, IsFaulted);
    }

    [RelayCommand]
    public void ClearMinMax()
    {
        MinValue = CurrentValue;
        MaxValue = CurrentValue;
        TirValue = 0m;
        PeakTrackingString = $"Min: {MinValue:F4} | Max: {MaxValue:F4} | TIR: 0.0000";
    }

    public void UpdateSweepReading(decimal sweepVal)
    {
        CurrentValue = sweepVal;

        int sweepDec = Math.Clamp(Resolution, 0, 6);
        string fmt = sweepDec == 0 ? "0" : $"0.{new string('0', sweepDec)}";
        DisplayValueFormatted = sweepVal.ToString(fmt, CultureInfo.InvariantCulture);
        DisplayValueString = $"{sweepVal.ToString(fmt, CultureInfo.InvariantCulture)} {Units}";
        DeviationString = $"Δ: {sweepVal.ToString(fmt, CultureInfo.InvariantCulture)} {Units}";

        decimal upperTol = Usl - Nominal;
        decimal lowerTol = Nominal - Lsl;
        if (upperTol <= 0) upperTol = 0.0200m;
        if (lowerTol <= 0) lowerTol = 0.0200m;

        decimal effectiveUsl;
        decimal effectiveLsl;
        decimal effectiveNominal;

        if (IsZeroMode)
        {
            effectiveNominal = 0.0000m;
            effectiveUsl = upperTol;
            effectiveLsl = -lowerTol;
        }
        else
        {
            effectiveNominal = Nominal;
            effectiveUsl = Usl;
            effectiveLsl = Lsl;
        }

        decimal warnUpper = effectiveNominal + (upperTol * (decimal)(WarningPercent / 100.0));
        decimal warnLower = effectiveNominal - (lowerTol * (decimal)(WarningPercent / 100.0));

        double ratio = (double)(sweepVal / upperTol);
        double needleY = 150.0 - (ratio * 26.0);
        PointerOffsetY = Math.Clamp(needleY, 20.0, 280.0);
        double needleX = 220.0 + (ratio * 40.0);
        PointerOffsetX = Math.Clamp(needleX, 20.0, 420.0);

        double colBottom = 264.0;
        double colHeight = 240.0;

        double sMax;
        double sMin;
        if (Config != null && Config.ScaleMax > Config.ScaleMin)
        {
            sMax = Config.ScaleMax;
            sMin = Config.ScaleMin;
        }
        else if (IsZeroMode)
        {
            sMax = (double)upperTol * 2.5;
            sMin = -(double)lowerTol * 2.5;
        }
        else
        {
            sMax = (double)Math.Max(effectiveUsl * 1.25m, 1.0m);
            sMin = (double)Math.Min(effectiveLsl * 0.75m, 0.0m);
        }

        double span = sMax - sMin;
        if (Math.Abs(span) < 1e-6) span = 1.0;

        double readingRatio = Math.Clamp(((double)sweepVal - sMin) / span, 0.0, 1.0);
        ColumnBarHeight = readingRatio * colHeight;
        ColumnBarTopY = colBottom - ColumnBarHeight;
        ColumnLiveLineY = ColumnBarTopY;

        string okColor = Config != null && !string.IsNullOrWhiteSpace(Config.Colour) ? Config.Colour : "#43A047";
        string warnColor = Config != null && !string.IsNullOrWhiteSpace(Config.WarningColour) ? Config.WarningColour : "#FFA000";
        string failColor = Config != null && !string.IsNullOrWhiteSpace(Config.FailColour) ? Config.FailColour : "#E53935";

        if (sweepVal >= effectiveUsl || sweepVal <= effectiveLsl)
        {
            Status = MeasurementStatus.Reject;
            StatusBadgeText = "FAIL";
            StatusColorKey = "BrushStatusReject";
            ColumnBarBrush = failColor;
        }
        else if (sweepVal >= warnUpper || sweepVal <= warnLower)
        {
            Status = MeasurementStatus.Warning;
            StatusBadgeText = "WARN";
            StatusColorKey = "BrushStatusWarning";
            ColumnBarBrush = warnColor;
        }
        else
        {
            Status = MeasurementStatus.Ok;
            StatusBadgeText = "OK";
            StatusColorKey = "BrushStatusOk";
            ColumnBarBrush = okColor;
        }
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

        if (IsZeroMode && !_hasInitialTare)
        {
            TareOffset = rawVal;
            _hasInitialTare = true;
        }

        decimal effectiveVal = rawVal - TareOffset;
        CurrentValue = effectiveVal;

        if (MinValue == 999999m || effectiveVal < MinValue) MinValue = effectiveVal;
        if (MaxValue == -999999m || effectiveVal > MaxValue) MaxValue = effectiveVal;
        TirValue = (MaxValue >= MinValue) ? (MaxValue - MinValue) : 0m;
        PeakTrackingString = $"Min: {MinValue:F4} | Max: {MaxValue:F4} | TIR: {TirValue:F4}";

        // Evaluate Status and Needle Position:
        // When in Zero mode (Relative measurement mode), reference datum is 0.0000 mm.
        // Tolerances are ±(USL - Nominal) and ±(Nominal - LSL) around 0.
        // In Preset or Absolute mode, reference datum is Nominal.
        decimal upperTol = Usl - Nominal;
        decimal lowerTol = Nominal - Lsl;
        if (upperTol <= 0) upperTol = 0.0200m;
        if (lowerTol <= 0) lowerTol = 0.0200m;

        decimal devFromTarget;
        decimal effectiveUsl;
        decimal effectiveLsl;
        decimal effectiveNominal;

        if (IsZeroMode)
        {
            effectiveNominal = 0.0000m;
            effectiveUsl = upperTol;
            effectiveLsl = -lowerTol;
            devFromTarget = effectiveVal;
        }
        else
        {
            effectiveNominal = Nominal;
            effectiveUsl = Usl;
            effectiveLsl = Lsl;
            devFromTarget = effectiveVal - Nominal;
        }

        decimal warnUpper = effectiveNominal + (upperTol * (decimal)(WarningPercent / 100.0));
        decimal warnLower = effectiveNominal - (lowerTol * (decimal)(WarningPercent / 100.0));

        string okColor = Config != null && !string.IsNullOrWhiteSpace(Config.Colour) ? Config.Colour : "#43A047";
        string warnColor = Config != null && !string.IsNullOrWhiteSpace(Config.WarningColour) ? Config.WarningColour : "#FFA000";
        string failColor = Config != null && !string.IsNullOrWhiteSpace(Config.FailColour) ? Config.FailColour : "#E53935";

        if (effectiveVal >= effectiveUsl || effectiveVal <= effectiveLsl)
        {
            Status = MeasurementStatus.Reject;
            StatusBadgeText = "FAIL";
            StatusColorKey = "BrushStatusReject";
            ColumnBarBrush = failColor;
        }
        else if (effectiveVal >= warnUpper || effectiveVal <= warnLower)
        {
            Status = MeasurementStatus.Warning;
            StatusBadgeText = "WARN";
            StatusColorKey = "BrushStatusWarning";
            ColumnBarBrush = warnColor;
        }
        else
        {
            Status = MeasurementStatus.Ok;
            StatusBadgeText = "OK";
            StatusColorKey = "BrushStatusOk";
            ColumnBarBrush = okColor;
        }

        decimal valueToDisplay = effectiveVal;
        if (DisplayMode == "Peak+") valueToDisplay = MaxValue;
        else if (DisplayMode == "Peak-") valueToDisplay = MinValue;
        else if (DisplayMode == "Diff") valueToDisplay = TirValue;

        int droDec = Math.Clamp(Resolution, 0, 6);
        string fmt = droDec == 0 ? "0" : $"0.{new string('0', droDec)}";
        DisplayValueFormatted = valueToDisplay.ToString(fmt, CultureInfo.InvariantCulture);
        DisplayValueString = $"{valueToDisplay.ToString(fmt, CultureInfo.InvariantCulture)} {Units}";
        DeviationString = $"Δ: {devFromTarget.ToString(fmt, CultureInfo.InvariantCulture)} {Units}";

        // Needle coordinates: deviation ratio r = devFromTarget / tolerance
        double ratio = (double)(devFromTarget / upperTol);

        // Vertical Scale Y (Canvas Height=300): Center Y=150 (0.00E0), 1 unit (Tol) = 26px
        // Positive moves UP (Y decreases), Negative moves DOWN (Y increases)
        double needleY = 150.0 - (ratio * 26.0);
        PointerOffsetY = Math.Clamp(needleY, 20.0, 280.0);

        // Horizontal Scale X (Canvas Width=440): Center X=220 (0.0000), 1 unit (Tol) = 40px
        // Positive moves RIGHT (X increases), Negative moves LEFT (X decreases)
        double needleX = 220.0 + (ratio * 40.0);
        PointerOffsetX = Math.Clamp(needleX, 20.0, 420.0);

        // Column Gauge (Filled Bar Representation from Orbit GCS)
        // Canvas Height=300: Column Top=24, Bottom=264, Span=240px
        double colTop = 24.0;
        double colBottom = 264.0;
        double colHeight = 240.0;

        double sMax;
        double sMin;
        if (Config != null && Config.ScaleMax > Config.ScaleMin)
        {
            sMax = Config.ScaleMax;
            sMin = Config.ScaleMin;
        }
        else if (IsZeroMode)
        {
            sMax = (double)upperTol * 2.5;
            sMin = -(double)lowerTol * 2.5;
        }
        else
        {
            sMax = (double)Math.Max(effectiveUsl * 1.25m, 1.0m);
            sMin = (double)Math.Min(effectiveLsl * 0.75m, 0.0m);
        }

        double span = sMax - sMin;
        if (Math.Abs(span) < 1e-6) span = 1.0;

        double readingRatio = Math.Clamp(((double)effectiveVal - sMin) / span, 0.0, 1.0);
        ColumnBarHeight = readingRatio * colHeight;
        ColumnBarTopY = colBottom - ColumnBarHeight;
        ColumnLiveLineY = ColumnBarTopY;

        ColumnUslY = Math.Clamp(colBottom - ((((double)effectiveUsl - sMin) / span) * colHeight), colTop, colBottom);
        ColumnWarnHighY = Math.Clamp(colBottom - ((((double)warnUpper - sMin) / span) * colHeight), colTop, colBottom);
        ColumnWarnLowY = Math.Clamp(colBottom - ((((double)warnLower - sMin) / span) * colHeight), colTop, colBottom);
        ColumnLslY = Math.Clamp(colBottom - ((((double)effectiveLsl - sMin) / span) * colHeight), colTop, colBottom);
        ColumnUslLabelTopY = ColumnUslY - 6.0;
        ColumnLslLabelTopY = ColumnLslY - 6.0;

        ColumnScaleMaxText = Math.Abs(sMax) >= 1000 ? $"{sMax:+0.00E0;-0.00E0;0.00E0}" : $"{sMax:F4}";
        ColumnScaleMinText = Math.Abs(sMin) >= 1000 ? $"{sMin:+0.00E0;-0.00E0;0.00E0}" : $"{sMin:F4}";

        double val75 = sMin + 0.75 * span;
        double val25 = sMin + 0.25 * span;

        int decimals = Math.Clamp(Resolution, 0, 5);
        string numFmt = decimals == 0 ? "0" : $"0.{new string('0', decimals)}";

        string FormatClean(double val)
        {
            if (Math.Abs(val) < 1e-7) val = 0.0;
            return Math.Abs(val) >= 1000
                ? val.ToString("0.00E0", CultureInfo.InvariantCulture)
                : val.ToString(numFmt, CultureInfo.InvariantCulture);
        }

        ColumnUslLabelText = FormatClean((double)effectiveUsl);
        ColumnLslLabelText = FormatClean((double)effectiveLsl);

        ScaleTick10Text = FormatClean(sMax);
        ScaleTick9Text = FormatClean(sMin + 0.9 * span);
        ScaleTick8Text = FormatClean(sMin + 0.8 * span);
        ScaleTick7Text = FormatClean(sMin + 0.7 * span);
        ScaleTick6Text = FormatClean(sMin + 0.6 * span);
        ScaleTick5Text = FormatClean(sMin + 0.5 * span);
        ScaleTick4Text = FormatClean(sMin + 0.4 * span);
        ScaleTick3Text = FormatClean(sMin + 0.3 * span);
        ScaleTick2Text = FormatClean(sMin + 0.2 * span);
        ScaleTick1Text = FormatClean(sMin + 0.1 * span);
        ScaleTick0Text = FormatClean(sMin);

        ColumnScale100Text = ScaleTick10Text;
        ColumnScale75Text = FormatClean(val75);
        ColumnScale50Text = ScaleTick5Text;
        ColumnScale25Text = FormatClean(val25);
        ColumnScale0Text = ScaleTick0Text;

        if (Status == MeasurementStatus.Reject)
        {
            ColumnBarBrush = failColor;
        }
        else if (Status == MeasurementStatus.Warning)
        {
            ColumnBarBrush = warnColor;
        }
        else
        {
            ColumnBarBrush = okColor;
        }
    }

    public void SetResolution(int decimals)
    {
        Resolution = Math.Clamp(decimals, 0, 6);
        UpdateReading(RawDisplayValue, IsFaulted ? SampleQuality.Fault : SampleQuality.Good, IsFaulted);
    }
}
