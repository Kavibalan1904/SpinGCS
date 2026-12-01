using System.Collections.ObjectModel;
using System.IO;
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
    private string _scannerIdInput = string.Empty;

    [ObservableProperty]
    private bool _isBatchActive;

    [ObservableProperty]
    private bool _isMeasuring;

    [ObservableProperty]
    private int _currentSubgroupNumber = 1;

    // Measurement Tiles
    public ObservableCollection<CharacteristicTileViewModel> CharacteristicTiles { get; } = [];

    // Filtered Tiles for live display based on Spin GCS Screen Layout limits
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
        var visibleTiles = CharacteristicTiles
            .Where(t => t.Config == null || t.Config.Visible)
            .ToList();

        if (visibleTiles.Count == 0)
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
        else if (IsDialGaugeMode)
        {
            limit = Math.Max(layout.VerticalBarsCount, Math.Min(visibleTiles.Count, DialsPerPage));
        }
        else
        {
            // Column gauges or Vertical scales
            limit = layout.VerticalBarsCount;
        }

        limit = Math.Clamp(limit, 1, visibleTiles.Count);
        TotalBarsCount = limit;

        if (IsColumnBarsMode || IsVerticalBarsMode || IsDroMatrixMode || IsDialGaugeMode)
        {
            BarsPerPage = IsDialGaugeMode ? Math.Clamp(DialsPerPage, 4, 32) : 4;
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
                DisplayedTiles.Add(visibleTiles[startIndex + i]);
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
                DisplayedTiles.Add(visibleTiles[startIndex + i]);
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
                DisplayedTiles.Add(visibleTiles[i]);
            }
        }

        RefreshAvailableOverlayCharacteristics();
    }

    // Subgroup Stats
    [ObservableProperty]
    private string _lastSubgroupStats = "X̄: --.---- | R: --.---- | Captured: 0";

    [ObservableProperty]
    private string _statusBannerMessage = "Select Part Program and Start Batch to begin inspection.";

    [ObservableProperty]
    private long _latchSpreadMicroseconds;

    // Display Modes (Spin GCS visual options)
    [ObservableProperty]
    private bool _isColumnBarsMode = true;

    [ObservableProperty]
    private bool _isVerticalBarsMode = false;

    [ObservableProperty]
    private bool _isHorizontalBarsMode = false;

    [ObservableProperty]
    private bool _isDroMatrixMode = false;

    [ObservableProperty]
    private bool _isDialGaugeMode = false;

    [ObservableProperty]
    private bool _isCardsMode = false;

    [ObservableProperty]
    private bool _isDrawingCanvasMode = false;

    // Part Drawing / Blueprint Gauge Canvas
    public ObservableCollection<ProbeOverlayViewModel> ProbeOverlays { get; } = [];
    public ObservableCollection<CharacteristicTileViewModel> AvailableOverlayCharacteristics { get; } = [];
    public string[] AvailableOverlayFormats { get; } = ["Horizontal", "Vertical", "Dial", "Dro", "Pill"];

    public bool CanAddProbeOverlay => AvailableOverlayCharacteristics.Count > 0 && SelectedOverlayCharacteristic != null;

    [ObservableProperty]
    private string? _drawingBackgroundImagePath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAddProbeOverlay))]
    private CharacteristicTileViewModel? _selectedOverlayCharacteristic;

    [ObservableProperty]
    private string _selectedOverlayFormat = "Horizontal";

    [ObservableProperty]
    private bool _isEditingDrawingLayout = false;

    [ObservableProperty]
    private bool _isVisualGaugeSetupOpen = false;

    [ObservableProperty]
    private bool _isVisualGaugeCompactMode = false;

    [ObservableProperty]
    private bool _isBigGaugeMode = false;

    public int[] AvailableDialsPerPage { get; } = [4, 8, 12, 16, 20, 24, 28, 32];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DialGridRows))]
    [NotifyPropertyChangedFor(nameof(DialGridColumns))]
    private int _dialsPerPage = 4;

    public int DialGridRows => DialsPerPage switch
    {
        <= 4 => 2,
        <= 8 => 2,
        <= 12 => 3,
        _ => 4
    };

    public int DialGridColumns => DialsPerPage switch
    {
        <= 4 => 2,
        <= 8 => 4,
        <= 12 => 4,
        <= 16 => 4,
        <= 20 => 5,
        <= 24 => 6,
        <= 28 => 7,
        _ => 8
    };

    partial void OnDialsPerPageChanged(int value)
    {
        int snapped = Math.Clamp(((value + 2) / 4) * 4, 4, 32);
        if (snapped != value)
        {
            DialsPerPage = snapped;
            return;
        }
        CurrentPageIndex = 0;
        if (!_isInitializing)
        {
            _userPreferences?.Update(p => p.DialsPerPage = snapped);
        }
        RefreshDisplayedTiles();
    }

    [RelayCommand]
    public void ToggleBigGaugeMode()
    {
        IsBigGaugeMode = !IsBigGaugeMode;
    }

    public void AdjustAllProbeOverlayScales(double delta)
    {
        foreach (var overlay in ProbeOverlays)
        {
            double next = Math.Round((overlay.Scale + delta) * 4.0) / 4.0;
            overlay.Scale = Math.Clamp(next, 0.5, 2.0);
        }
    }

    [RelayCommand]
    public void OpenVisualGaugeSetup()
    {
        IsVisualGaugeSetupOpen = true;
        IsEditingDrawingLayout = true;
    }

    [RelayCommand]
    public void CloseVisualGaugeSetup()
    {
        IsVisualGaugeSetupOpen = false;
        IsEditingDrawingLayout = false;
    }

    private double _drawingCanvasWidth = 1000.0;
    private double _drawingCanvasHeight = 600.0;

    [RelayCommand]
    public void SetDisplayMode(string mode)
    {
        IsColumnBarsMode = (mode == "Column");
        IsVerticalBarsMode = (mode == "Vertical" || mode == "Needle" || mode == "Ruler");
        IsHorizontalBarsMode = (mode == "Horizontal");
        IsDroMatrixMode = (mode == "Dro");
        IsDialGaugeMode = (mode == "Dial");
        IsCardsMode = (mode == "Cards");
        IsDrawingCanvasMode = (mode == "Drawing");
        CurrentPageIndex = 0;
        if (!_isInitializing)
        {
            _userPreferences?.Update(p => p.MeasureDisplayMode = mode);
        }
        RefreshDisplayedTiles();
        if (IsDrawingCanvasMode)
        {
            LoadDrawingLayoutForSelectedPart();
        }
        StatusBannerMessage = $"Viewing mode: {(IsColumnBarsMode ? "Column Gauges" : IsVerticalBarsMode ? "Vertical Scales" : IsDroMatrixMode ? "Big DRO Screen" : IsHorizontalBarsMode ? "Horizontal Analogue Scales" : IsDialGaugeMode ? "Dial Meters" : IsDrawingCanvasMode ? "Part Drawing Canvas" : "Card Tiles")}";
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
            var layout = _screenLayoutService.GetLayout(SelectedPart.Id);
            layout.VerticalBarsCount = Math.Clamp(VerticalBarsReadoutCount, 1, 32);
            layout.HorizontalBarsCount = Math.Clamp(HorizontalBarsReadoutCount, 1, 32);
            layout.NumericReadoutCount = Math.Clamp(NumericReadoutCount, 1, 32);
            _screenLayoutService.SaveLayout(SelectedPart.Id, layout);
        }
        RefreshDisplayedTiles();
    }

    public void UpdateDrawingCanvasSize(double width, double height)
    {
        if (width <= 1 || height <= 1) return;
        _drawingCanvasWidth = width;
        _drawingCanvasHeight = height;
        foreach (var overlay in ProbeOverlays)
        {
            overlay.UpdatePixelPosition(width, height);
        }
    }

    private int? _drawingLoadedPartId;

    private void RefreshAvailableOverlayCharacteristics()
    {
        var visibleTiles = CharacteristicTiles
            .Where(t => t.Config == null || t.Config.Visible)
            .ToList();

        int activeCount = TotalBarsCount > 0 ? Math.Min(TotalBarsCount, visibleTiles.Count) : visibleTiles.Count;
        var activeMeasureTiles = visibleTiles.Take(activeCount).ToList();
        var placedIds = ProbeOverlays.Select(p => p.CharacteristicId).ToHashSet();

        int? previousSelectedId = SelectedOverlayCharacteristic?.CharacteristicId;
        AvailableOverlayCharacteristics.Clear();
        foreach (var t in activeMeasureTiles)
        {
            if (!placedIds.Contains(t.CharacteristicId))
            {
                AvailableOverlayCharacteristics.Add(t);
            }
        }

        SelectedOverlayCharacteristic = (previousSelectedId.HasValue
            ? AvailableOverlayCharacteristics.FirstOrDefault(t => t.CharacteristicId == previousSelectedId.Value)
            : null) ?? AvailableOverlayCharacteristics.FirstOrDefault();

        OnPropertyChanged(nameof(CanAddProbeOverlay));
    }

    public void LoadDrawingLayoutForSelectedPart()
    {
        if (_isInitializing || _isInitializingAsync) return;

        // Only clear when the user switches to a different non-null part; never wipe during transient null/re-init
        if (SelectedPart == null)
        {
            return;
        }

        if (_drawingLoadedPartId.HasValue && _drawingLoadedPartId.Value != SelectedPart.Id)
        {
            ProbeOverlays.Clear();
            DrawingBackgroundImagePath = null;
        }

        _drawingLoadedPartId = SelectedPart.Id;
        RefreshAvailableOverlayCharacteristics();
    }

    [RelayCommand]
    public void UploadPartImage()
    {
        if (SelectedPart == null)
        {
            StatusBannerMessage = "Select a Part Program before uploading a drawing or image.";
            return;
        }

        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select Part Drawing or Design Image",
            Filter = "Image Files (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|All Files (*.*)|*.*"
        };

        if (dlg.ShowDialog() != true) return;

        try
        {
            string imgDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SpinGCS",
                "PartImages");
            Directory.CreateDirectory(imgDir);

            string ext = Path.GetExtension(dlg.FileName);
            string destPath = Path.Combine(imgDir, $"part_{SelectedPart.Id}_{Guid.NewGuid():N}{ext}");
            File.Copy(dlg.FileName, destPath, overwrite: true);

            ProbeOverlays.Clear();
            DrawingBackgroundImagePath = destPath;
            _drawingLoadedPartId = SelectedPart.Id;
            RefreshAvailableOverlayCharacteristics();
            StatusBannerMessage = $"Uploaded part drawing '{Path.GetFileName(dlg.FileName)}'.";
        }
        catch (Exception ex)
        {
            StatusBannerMessage = $"Failed to upload image: {ex.Message}";
        }
    }

    [RelayCommand]
    public void ClearPartImage()
    {
        ProbeOverlays.Clear();
        DrawingBackgroundImagePath = null;
        RefreshAvailableOverlayCharacteristics();
        StatusBannerMessage = "Part drawing image and probes cleared.";
    }

    [RelayCommand]
    public void AddProbeOverlay()
    {
        var tile = SelectedOverlayCharacteristic ?? AvailableOverlayCharacteristics.FirstOrDefault();
        if (tile == null)
        {
            StatusBannerMessage = "All active Measure dimensions are already placed on the drawing.";
            return;
        }

        if (ProbeOverlays.Any(p => p.CharacteristicId == tile.CharacteristicId))
        {
            RefreshAvailableOverlayCharacteristics();
            return;
        }

        int idx = ProbeOverlays.Count;
        double xPct = Math.Clamp(0.08 + ((idx % 4) * 0.22), 0.05, 0.78);
        double yPct = Math.Clamp(0.10 + ((idx / 4) * 0.22), 0.05, 0.78);
        var model = new ProbeOverlayItem
        {
            CharacteristicId = tile.CharacteristicId,
            VisualFormat = string.IsNullOrWhiteSpace(SelectedOverlayFormat) ? "Horizontal" : SelectedOverlayFormat,
            XPercent = xPct,
            YPercent = yPct,
            TargetXPercent = Math.Clamp(xPct + 0.06, 0.02, 0.96),
            TargetYPercent = Math.Clamp(yPct + 0.16, 0.02, 0.96)
        };

        var overlay = new ProbeOverlayViewModel(model, tile);
        overlay.UpdatePixelPosition(_drawingCanvasWidth, _drawingCanvasHeight);
        ProbeOverlays.Add(overlay);

        RefreshAvailableOverlayCharacteristics();
        SaveDrawingLayout();
        StatusBannerMessage = $"Placed '{tile.Name}' ({overlay.VisualFormat}) on drawing. Drag to position.";
    }

    [RelayCommand]
    public void RemoveProbeOverlay(ProbeOverlayViewModel overlay)
    {
        if (overlay == null) return;
        ProbeOverlays.Remove(overlay);
        RefreshAvailableOverlayCharacteristics();
        SaveDrawingLayout();
    }

    [RelayCommand]
    public void SaveDrawingLayout()
    {
        StatusBannerMessage = $"Active session layout updated ({ProbeOverlays.Count} probes placed; clears on new image or app close).";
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
        foreach (var tile in CharacteristicTiles)
        {
            if (tile.IsCalculatedFormula)
            {
                // Keep calculated formula dimensions un-tared so A+B reflects the sum of source dimensions
                tile.Absolute();
            }
            else
            {
                tile.Zero();
            }
        }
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

    // -------------------------------------------------------------
    // SET CUSTOM PRESET / MASTER CENTER DIALOG
    // -------------------------------------------------------------
    [ObservableProperty]
    private bool _isSetPresetDialogOpen;

    [ObservableProperty]
    private string _setPresetValueInput = "0.0000";

    [ObservableProperty]
    private string _setPresetErrorText = string.Empty;

    [ObservableProperty]
    private CharacteristicTileViewModel? _selectedSetPresetTarget;

    [ObservableProperty]
    private bool _applyPresetToAllDimensions;

    public ObservableCollection<CharacteristicTileViewModel> SetPresetTargetOptions { get; } = [];

    [RelayCommand]
    public void OpenSetPresetDialog(CharacteristicTileViewModel? targetTile = null)
    {
        SetPresetTargetOptions.Clear();
        foreach (var t in CharacteristicTiles)
        {
            SetPresetTargetOptions.Add(t);
        }

        var chosen = targetTile ?? CharacteristicTiles.FirstOrDefault();
        SelectedSetPresetTarget = chosen;
        ApplyPresetToAllDimensions = false;
        SetPresetErrorText = string.Empty;

        if (chosen != null)
        {
            int dec = Math.Clamp(chosen.Resolution, 0, 6);
            string fmt = dec == 0 ? "0" : $"0.{new string('0', dec)}";
            SetPresetValueInput = chosen.Nominal.ToString(fmt, CultureInfo.InvariantCulture);
        }
        else
        {
            SetPresetValueInput = "0.0000";
        }

        IsSetPresetDialogOpen = true;
    }

    [RelayCommand]
    public void CloseSetPresetDialog()
    {
        IsSetPresetDialogOpen = false;
    }

    [RelayCommand]
    public void ApplySetPreset()
    {
        string normalized = (SetPresetValueInput ?? string.Empty).Trim().Replace(',', '.');
        if (!decimal.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal presetVal))
        {
            SetPresetErrorText = "Please enter a valid number (e.g. 1.2345).";
            return;
        }

        if (ApplyPresetToAllDimensions)
        {
            foreach (var tile in CharacteristicTiles)
            {
                if (!tile.IsCalculatedFormula)
                {
                    tile.SetCustomPreset(presetVal);
                }
            }
            StatusBannerMessage = $"Preset center set to {presetVal} mm across all probe dimensions.";
        }
        else if (SelectedSetPresetTarget != null)
        {
            SelectedSetPresetTarget.SetCustomPreset(presetVal);
            StatusBannerMessage = $"{SelectedSetPresetTarget.DimensionLabel}: Preset center set to {presetVal} mm.";
        }

        UpdateLiveTileReadings();
        IsSetPresetDialogOpen = false;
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
            _dialsPerPage = prefs.DialsPerPage >= 4 ? Math.Clamp(((prefs.DialsPerPage + 2) / 4) * 4, 4, 32) : 4;
            if (!string.IsNullOrWhiteSpace(prefs.SelectedShift))
            {
                _shiftInput = prefs.SelectedShift;
            }
            if (!string.IsNullOrWhiteSpace(prefs.SelectedScannerId))
            {
                _scannerIdInput = prefs.SelectedScannerId;
            }
            _isInitializing = false;

            _userPreferences.PreferencesChanged += (_, updated) =>
            {
                int nextDecimals = Math.Clamp(updated.DecimalPlaces, 0, 6);
                if (DecimalPlaces != nextDecimals)
                {
                    _isInitializing = true;
                    try
                    {
                        DecimalPlaces = nextDecimals;
                    }
                    finally
                    {
                        _isInitializing = false;
                    }
                }
            };
        }

        // Always boot application on Column Gauges screen
        SetDisplayMode("Column");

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
        if (SelectedPart != null && DimensionEditor.HasSavedChanges)
        {
            await LoadCharacteristicsForPartAsync(SelectedPart);
        }
    }

    private bool _isInitializingAsync;

    [RelayCommand]
    public async Task InitializeAsync()
    {
        if (_isInitializingAsync) return;
        _isInitializingAsync = true;
        try
        {
            int? previousPartId = SelectedPart?.Id;
            var parts = await _partService.GetAllPartsAsync(activeOnly: true);

            _isInitializing = true;
            try
            {
                AvailableParts.Clear();
                foreach (var p in parts)
                {
                    AvailableParts.Add(p);
                }
            }
            finally
            {
                _isInitializing = false;
            }

            if (!_hasClosedLeftoverBatchOnStartup)
            {
                _hasClosedLeftoverBatchOnStartup = true;
                var leftoverBatch = await _measurementService.GetActiveBatchAsync();
                if (leftoverBatch != null)
                {
                    int userId = _sessionService.CurrentUser?.Id ?? 1;
                    await _measurementService.EndBatchAsync(leftoverBatch.Id, userId);
                }
                ActiveBatch = null;
                IsBatchActive = false;
            }
            else
            {
                ActiveBatch = await _measurementService.GetActiveBatchAsync();
            }

            if (ActiveBatch != null)
            {
                IsBatchActive = true;
                SelectedPart = AvailableParts.FirstOrDefault(p => p.Id == ActiveBatch.PartId);
                StatusBannerMessage = $"Active Batch '{ActiveBatch.Lot}' in progress on {SelectedPart?.Name}.";
            }
            else if (AvailableParts.Count > 0)
            {
                int? targetPartId = previousPartId ?? _userPreferences?.Current.SelectedPartId;
                var target = (targetPartId.HasValue
                    ? AvailableParts.FirstOrDefault(p => p.Id == targetPartId.Value)
                    : null) ?? AvailableParts[0];

                if (SelectedPart?.Id != target.Id)
                {
                    SelectedPart = target;
                }
                else if (CharacteristicTiles.Count == 0)
                {
                    await LoadCharacteristicsForPartAsync(target);
                }
            }

            // Once the software is booted up and ready, run gauge self-test sweep to max and return to zero default
            _ = RunBootSweepAsync();
        }
        catch (Exception ex)
        {
            StatusBannerMessage = $"Initialization error: {ex.Message}";
        }
        finally
        {
            _isInitializingAsync = false;
        }
    }

    private static bool _hasCompletedBootSweep;
    private static bool _isBootSweepRunning;
    private static bool _hasClosedLeftoverBatchOnStartup;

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

    partial void OnScannerIdInputChanged(string value)
    {
        if (!_isInitializing)
        {
            _userPreferences?.Update(p => p.SelectedScannerId = value?.Trim() ?? string.Empty);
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

    private int? _loadedPartId;
    private int _loadCharGeneration;

    private async Task LoadCharacteristicsForPartAsync(Part? part)
    {
        int gen = Interlocked.Increment(ref _loadCharGeneration);
        try
        {
            Dictionary<int, (decimal TareOffset, bool IsZero, bool IsAbs, bool IsPreset, bool HasInitialTare, decimal MinVal, decimal MaxVal, decimal TirVal)>? preservedStates = null;
            if (part != null && _loadedPartId == part.Id && CharacteristicTiles.Count > 0)
            {
                preservedStates = new();
                foreach (var t in CharacteristicTiles)
                {
                    preservedStates[t.CharacteristicId] = t.CaptureRuntimeState();
                }
            }

            if (part == null)
            {
                CharacteristicTiles.Clear();
                CurrentPageIndex = 0;
                _loadedPartId = null;
                RefreshDisplayedTiles();
                LoadDrawingLayoutForSelectedPart();
                return;
            }

            var fullPart = await _partService.GetPartWithCharacteristicsAsync(part.Id);
            if (gen != _loadCharGeneration) return;

            CharacteristicTiles.Clear();
            CurrentPageIndex = 0;
            _loadedPartId = part.Id;

            var existingChars = fullPart?.Characteristics?
                .Where(c => !c.IsDeleted)
                .Select(c =>
                {
                    DimensionConfig? cfg = null;
                    if (!string.IsNullOrWhiteSpace(c.FormulaJson))
                    {
                        try { cfg = JsonSerializer.Deserialize<DimensionConfig>(c.FormulaJson); }
                        catch { }
                    }
                    return (Ch: c, Cfg: cfg);
                })
                .OrderBy(x => x.Cfg != null && x.Cfg.Index > 0 ? x.Cfg.Index : int.MaxValue)
                .ThenBy(x => x.Ch.Id)
                .ToList() ?? [];

            for (int i = 1; i <= existingChars.Count; i++)
            {
                var (ch, cfg) = existingChars[i - 1];
                string chName = $"Probe {ch.ChannelId:D2}";
                var tile = new CharacteristicTileViewModel(ch, i, ch.Name, chName);
                if (cfg != null)
                {
                    tile.ApplyConfig(cfg);
                }
                else
                {
                    tile.SetResolution(DecimalPlaces);
                }
                if (preservedStates != null && preservedStates.TryGetValue(ch.Id, out var state))
                {
                    tile.RestoreRuntimeState(state);
                }
                CharacteristicTiles.Add(tile);
            }
            RefreshDisplayedTiles();
            LoadDrawingLayoutForSelectedPart();
        }
        catch (Exception ex)
        {
            StatusBannerMessage = $"Failed to load dimensions: {ex.Message}";
        }
    }

    private void UpdateLiveTileReadings()
    {
        if (CharacteristicTiles.Count == 0 || IsBootSweepActive) return;

        // Pass 1: Update all direct (non-formula) probe tiles first so their Zero/Abs/Preset
        // tared CurrentValue is up-to-date before calculated formula dimensions reference them.
        foreach (var tile in CharacteristicTiles)
        {
            if (tile.Config != null && !tile.Config.Enabled) continue;
            if (tile.IsCalculatedFormula && tile.Config?.ParameterMappings.Count > 0) continue;

            int effectiveChannelId = tile.EffectiveChannelId;
            var reading = _acquisitionEngine.GetLatestReading(effectiveChannelId);
            tile.UpdateReading(reading.DisplayValue, reading.Quality, reading.IsFaulted);
        }

        // Pass 2: Evaluate calculated formula dimensions using the matching source dimension's
        // tared CurrentValue (falling back to raw channel reading if no standalone tile exists).
        foreach (var tile in CharacteristicTiles)
        {
            if (tile.Config != null && !tile.Config.Enabled) continue;
            if (!(tile.IsCalculatedFormula && tile.Config?.ParameterMappings.Count > 0)) continue;

            var dict = tile.FormulaParamsBuffer;
            dict.Clear();
            bool hasFault = false;
            SampleQuality quality = SampleQuality.Good;

            foreach (var (paramKey, chId) in tile.Config.ParameterMappings)
            {
                var chReading = _acquisitionEngine.GetLatestReading(chId);
                CharacteristicTileViewModel? sourceTile = null;
                foreach (var candidate in CharacteristicTiles)
                {
                    if (!candidate.IsCalculatedFormula && candidate.EffectiveChannelId == chId)
                    {
                        sourceTile = candidate;
                        break;
                    }
                }

                dict[paramKey] = sourceTile != null
                    ? (double)sourceTile.CurrentValue
                    : (double)chReading.DisplayValue;

                if (chReading.IsFaulted) hasFault = true;
                if (chReading.Quality != SampleQuality.Good) quality = chReading.Quality;
            }
                                                    
            double val = FormulaEngine.Evaluate(tile.Config.FormulaExpression, dict);
            tile.UpdateReading((decimal)val, quality, hasFault);
        }

        bool anyMeasuring = CharacteristicTiles.Any(t => !t.IsFaulted);
        if (IsMeasuring != anyMeasuring)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(() => IsMeasuring = anyMeasuring);
            }
            else
            {
                IsMeasuring = anyMeasuring;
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
        var batch = await _measurementService.StartBatchAsync(SelectedPart.Id, LotInput, ShiftInput, userId, ScannerIdInput);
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
    public Dictionary<string, double> FormulaParamsBuffer { get; } = new(StringComparer.OrdinalIgnoreCase);

    private static readonly string[] PrecisionFormats =
    [
        "0",
        "0.0",
        "0.00",
        "0.000",
        "0.0000",
        "0.00000",
        "0.000000"
    ];

    private static string GetPrecisionFormat(int precision)
    {
        int p = Math.Clamp(precision, 0, 6);
        return PrecisionFormats[p];
    }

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
    private bool _isZeroMode = false;

    [ObservableProperty]
    private bool _isAbsMode = true; // Default to Abs mode as in Spin GCS reference image

    [ObservableProperty]
    private bool _isPresetMode = false;

    [ObservableProperty]
    private string _zeroButtonBackground = "#F5F5F5";

    [ObservableProperty]
    private string _zeroButtonBorder = "#CCCCCC";

    [ObservableProperty]
    private string _zeroButtonForeground = "#000000";

    [ObservableProperty]
    private string _absButtonBackground = "#E3F2FD";

    [ObservableProperty]
    private string _absButtonBorder = "#1976D2";

    [ObservableProperty]
    private string _absButtonForeground = "#000000";

    [ObservableProperty]
    private string _presetButtonBackground = "#F5F5F5";

    [ObservableProperty]
    private string _presetButtonBorder = "#CCCCCC";

    [ObservableProperty]
    private string _presetButtonForeground = "#000000";

    private bool _hasInitialTare;

    [ObservableProperty]
    private string _uslTextColor = "#000000";

    [ObservableProperty]
    private string _lslTextColor = "#000000";

    public DimensionConfig? Config { get; set; }
    public bool HasFormula => Config != null && !string.IsNullOrWhiteSpace(Config.FormulaExpression);

    public int EffectiveChannelId =>
        Config != null && Config.ParameterMappings.Count == 1
            ? Config.ParameterMappings.Values.First()
            : ChannelId;

    public bool IsCalculatedFormula
    {
        get
        {
            if (Config == null || string.IsNullOrWhiteSpace(Config.FormulaExpression)) return false;
            if (string.Equals(Config.DimensionType, "Logic", StringComparison.OrdinalIgnoreCase)) return true;
            if (Config.ParameterMappings.Count > 1) return true;
            string expr = Config.FormulaExpression.Trim();
            return !(expr.Length == 1 && char.IsLetter(expr[0]));
        }
    }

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

    // Column Gauge (Filled Bar Representation from Spin GCS)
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

    // Dial Meter Gauge Properties
    [ObservableProperty]
    private double _dialValue = 0.0;

    [ObservableProperty]
    private double _dialScaleMin = -5.0;

    [ObservableProperty]
    private double _dialScaleMax = 5.0;

    [ObservableProperty]
    private double _dialLsl = -1.0;

    [ObservableProperty]
    private double _dialUsl = 1.0;

    [ObservableProperty]
    private double _dialWarnLow = -0.5;

    [ObservableProperty]
    private double _dialWarnHigh = 0.5;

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
            ZeroButtonForeground = "#000000";

            AbsButtonBackground = "#F5F5F5";
            AbsButtonBorder = "#CCCCCC";
            AbsButtonForeground = "#000000";

            PresetButtonBackground = "#F5F5F5";
            PresetButtonBorder = "#CCCCCC";
            PresetButtonForeground = "#000000";
        }
        else if (IsAbsMode)
        {
            AbsButtonBackground = "#E3F2FD";
            AbsButtonBorder = "#1976D2";
            AbsButtonForeground = "#000000";

            ZeroButtonBackground = "#F5F5F5";
            ZeroButtonBorder = "#CCCCCC";
            ZeroButtonForeground = "#000000";

            PresetButtonBackground = "#F5F5F5";
            PresetButtonBorder = "#CCCCCC";
            PresetButtonForeground = "#000000";
        }
        else if (IsPresetMode)
        {
            PresetButtonBackground = "#E3F2FD";
            PresetButtonBorder = "#1976D2";
            PresetButtonForeground = "#000000";

            ZeroButtonBackground = "#F5F5F5";
            ZeroButtonBorder = "#CCCCCC";
            ZeroButtonForeground = "#000000";

            AbsButtonBackground = "#F5F5F5";
            AbsButtonBorder = "#CCCCCC";
            AbsButtonForeground = "#000000";
        }
    }

    private static decimal GetUnitMultiplier(string? units)
    {
        if (string.IsNullOrWhiteSpace(units)) return 1m;
        return units.Trim().ToLowerInvariant() switch
        {
            "cm" => 0.1m,
            "m" => 0.001m,
            "um" or "µm" or "micron" or "microns" => 1000m,
            "in" or "inch" or "inches" => 1m / 25.4m,
            _ => 1m // mm
        };
    }

    public void ApplyConfig(DimensionConfig cfg)
    {
        Config = cfg;
        DimensionLabel = cfg.Name;
        DisplayMode = string.IsNullOrWhiteSpace(cfg.DisplayMode) ? "Track" : cfg.DisplayMode;
        Resolution = cfg.Resolution;
        Units = string.IsNullOrWhiteSpace(cfg.Units) ? "mm" : cfg.Units.Trim();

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

        if (!cfg.Enabled)
        {
            DisplayValueFormatted = "DISABLED";
            DisplayValueString = "DISABLED";
            StatusBadgeText = "OFF";
            ColumnBarHeight = 0;
            ColumnBarBrush = "#9E9E9E";
        }
    }

    private void ResetPeakTracking()
    {
        MinValue = 999999m;
        MaxValue = -999999m;
        TirValue = 0m;
    }

    [RelayCommand]
    public void Zero()
    {
        decimal scaledRaw = IsCalculatedFormula ? RawDisplayValue : RawDisplayValue * GetUnitMultiplier(Units);
        TareOffset = scaledRaw;
        IsZeroMode = true;
        IsAbsMode = false;
        IsPresetMode = false;
        _hasInitialTare = true;
        ResetPeakTracking();
        UpdateModeStyles();
        UpdateReading(RawDisplayValue, SampleQuality.Good, IsFaulted);
    }

    [RelayCommand]
    public void Abs() => Absolute();

    [RelayCommand]
    public void Absolute()
    {
        TareOffset = 0m;
        IsZeroMode = false;
        IsAbsMode = true;
        IsPresetMode = false;
        ResetPeakTracking();
        UpdateModeStyles();
        UpdateReading(RawDisplayValue, SampleQuality.Good, IsFaulted);
    }

    [RelayCommand]
    public void Preset()
    {
        decimal scaledRaw = IsCalculatedFormula ? RawDisplayValue : RawDisplayValue * GetUnitMultiplier(Units);
        TareOffset = scaledRaw - Nominal;
        IsZeroMode = false;
        IsAbsMode = false;
        IsPresetMode = true;
        ResetPeakTracking();
        UpdateModeStyles();
        UpdateReading(RawDisplayValue, SampleQuality.Good, IsFaulted);
    }

    public void SetCustomPreset(decimal presetValue)
    {
        decimal upperTol = Usl - Nominal;
        decimal lowerTol = Nominal - Lsl;
        if (upperTol <= 0) upperTol = 1.0m;
        if (lowerTol <= 0) lowerTol = 1.0m;

        Nominal = presetValue;
        Usl = presetValue + upperTol;
        Lsl = presetValue - lowerTol;

        int dec = Math.Clamp(Resolution, 0, 6);
        string fmt = GetPrecisionFormat(dec);
        NominalString = presetValue.ToString(fmt, CultureInfo.InvariantCulture);

        Preset();
    }

    [RelayCommand]
    public void ClearMinMax()
    {
        MinValue = CurrentValue;
        MaxValue = CurrentValue;
        TirValue = 0m;
        PeakTrackingString = $"Min: {MinValue:F4} | Max: {MaxValue:F4} | TIR: 0.0000";
    }

    public (decimal TareOffset, bool IsZero, bool IsAbs, bool IsPreset, bool HasInitialTare, decimal MinVal, decimal MaxVal, decimal TirVal) CaptureRuntimeState()
        => (TareOffset, IsZeroMode, IsAbsMode, IsPresetMode, _hasInitialTare, MinValue, MaxValue, TirValue);

    public void RestoreRuntimeState((decimal TareOffset, bool IsZero, bool IsAbs, bool IsPreset, bool HasInitialTare, decimal MinVal, decimal MaxVal, decimal TirVal) state)
    {
        TareOffset = state.TareOffset;
        IsZeroMode = state.IsZero;
        IsAbsMode = state.IsAbs;
        IsPresetMode = state.IsPreset;
        _hasInitialTare = state.HasInitialTare;
        MinValue = state.MinVal;
        MaxValue = state.MaxVal;
        TirValue = state.TirVal;
        UpdateModeStyles();
    }

    public void UpdateSweepReading(decimal sweepVal)
    {
        CurrentValue = sweepVal;

        string fmt = GetPrecisionFormat(Resolution);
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
            double halfSpan = (Config.ScaleMax - Config.ScaleMin) / 2.0;
            sMax = (double)effectiveNominal + halfSpan;
            sMin = (double)effectiveNominal - halfSpan;

            // Sliding Scale: re-center the scale window if the live/displayed value moves outside it
            if (!Config.IsStandardScale && ((double)sweepVal < sMin || (double)sweepVal > sMax))
            {
                sMax = (double)sweepVal + halfSpan;
                sMin = (double)sweepVal - halfSpan;
            }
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

        DialScaleMin = sMin;
        DialScaleMax = sMax;
        DialLsl = (double)effectiveLsl;
        DialUsl = (double)effectiveUsl;
        DialWarnLow = (double)warnLower;
        DialWarnHigh = (double)warnUpper;
        DialValue = (double)sweepVal;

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
        string fmt = GetPrecisionFormat(Resolution);

        decimal effectiveVal;
        if (isFault)
        {
            // Keep scale ticks, limits, and Preset center updated even when no probe is connected
            effectiveVal = IsPresetMode ? Nominal : 0m;
            CurrentValue = effectiveVal;
        }
        else
        {
            decimal scaledRaw = IsCalculatedFormula ? rawVal : rawVal * GetUnitMultiplier(Units);

            if (IsZeroMode && !_hasInitialTare)
            {
                TareOffset = scaledRaw;
                _hasInitialTare = true;
            }

            effectiveVal = scaledRaw - TareOffset;
            CurrentValue = effectiveVal;

            if (MinValue == 999999m || effectiveVal < MinValue) MinValue = effectiveVal;
            if (MaxValue == -999999m || effectiveVal > MaxValue) MaxValue = effectiveVal;
            TirValue = (MaxValue >= MinValue) ? (MaxValue - MinValue) : 0m;
            PeakTrackingString = $"Min: {MinValue:F4} | Max: {MaxValue:F4} | TIR: {TirValue:F4}";
        }

        decimal valueToDisplay = effectiveVal;
        if (DisplayMode == "Peak+") valueToDisplay = MaxValue;
        else if (DisplayMode == "Peak-") valueToDisplay = MinValue;
        else if (DisplayMode == "Diff") valueToDisplay = TirValue;

        // Evaluate Status and Needle Position:
        // When in Zero mode (Relative measurement mode), reference datum is 0.0000.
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
            devFromTarget = valueToDisplay;
        }
        else
        {
            effectiveNominal = Nominal;
            effectiveUsl = Usl;
            effectiveLsl = Lsl;
            devFromTarget = valueToDisplay - Nominal;
        }

        decimal warnUpper = effectiveNominal + (upperTol * (decimal)(WarningPercent / 100.0));
        decimal warnLower = effectiveNominal - (lowerTol * (decimal)(WarningPercent / 100.0));

        string okColor = Config != null && !string.IsNullOrWhiteSpace(Config.Colour) ? Config.Colour : "#43A047";
        string warnColor = Config != null && !string.IsNullOrWhiteSpace(Config.WarningColour) ? Config.WarningColour : "#FFA000";
        string failColor = Config != null && !string.IsNullOrWhiteSpace(Config.FailColour) ? Config.FailColour : "#E53935";

        if (valueToDisplay >= effectiveUsl || valueToDisplay <= effectiveLsl)
        {
            Status = MeasurementStatus.Reject;
            StatusBadgeText = "FAIL";
            StatusColorKey = "BrushStatusReject";
            ColumnBarBrush = failColor;
        }
        else if (valueToDisplay >= warnUpper || valueToDisplay <= warnLower)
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

        // Column Gauge (Filled Bar Representation from Spin GCS)
        // Canvas Height=300: Column Top=24, Bottom=264, Span=240px
        double colTop = 24.0;
        double colBottom = 264.0;
        double colHeight = 240.0;

        double sMax;
        double sMin;
        if (Config != null && Config.ScaleMax > Config.ScaleMin)
        {
            double halfSpan = (Config.ScaleMax - Config.ScaleMin) / 2.0;
            sMax = (double)effectiveNominal + halfSpan;
            sMin = (double)effectiveNominal - halfSpan;

            // Sliding Scale: re-center the scale window if the live/displayed value moves outside it
            if (!Config.IsStandardScale && ((double)valueToDisplay < sMin || (double)valueToDisplay > sMax))
            {
                sMax = (double)valueToDisplay + halfSpan;
                sMin = (double)valueToDisplay - halfSpan;
            }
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

        double readingRatio = Math.Clamp(((double)valueToDisplay - sMin) / span, 0.0, 1.0);
        ColumnBarHeight = readingRatio * colHeight;
        ColumnBarTopY = colBottom - ColumnBarHeight;
        ColumnLiveLineY = ColumnBarTopY;

        DialScaleMin = sMin;
        DialScaleMax = sMax;
        DialLsl = (double)effectiveLsl;
        DialUsl = (double)effectiveUsl;
        DialWarnLow = (double)warnLower;
        DialWarnHigh = (double)warnUpper;
        DialValue = (double)valueToDisplay;

        double targetUslY = Math.Clamp(colBottom - ((((double)effectiveUsl - sMin) / span) * colHeight), colTop, colBottom);
        if (Math.Abs(ColumnUslY - targetUslY) > 0.1)
        {
            ColumnUslY = targetUslY;
            ColumnUslLabelTopY = targetUslY - 6.0;
        }

        double targetWarnHighY = Math.Clamp(colBottom - ((((double)warnUpper - sMin) / span) * colHeight), colTop, colBottom);
        if (Math.Abs(ColumnWarnHighY - targetWarnHighY) > 0.1)
        {
            ColumnWarnHighY = targetWarnHighY;
        }

        double targetWarnLowY = Math.Clamp(colBottom - ((((double)warnLower - sMin) / span) * colHeight), colTop, colBottom);
        if (Math.Abs(ColumnWarnLowY - targetWarnLowY) > 0.1)
        {
            ColumnWarnLowY = targetWarnLowY;
        }

        double targetLslY = Math.Clamp(colBottom - ((((double)effectiveLsl - sMin) / span) * colHeight), colTop, colBottom);
        if (Math.Abs(ColumnLslY - targetLslY) > 0.1)
        {
            ColumnLslY = targetLslY;
            ColumnLslLabelTopY = targetLslY - 6.0;
        }

        string maxText = Math.Abs(sMax) >= 1000 ? $"{sMax:+0.00E0;-0.00E0;0.00E0}" : $"{sMax:F4}";
        if (ColumnScaleMaxText != maxText) ColumnScaleMaxText = maxText;

        string minText = Math.Abs(sMin) >= 1000 ? $"{sMin:+0.00E0;-0.00E0;0.00E0}" : $"{sMin:F4}";
        if (ColumnScaleMinText != minText) ColumnScaleMinText = minText;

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
