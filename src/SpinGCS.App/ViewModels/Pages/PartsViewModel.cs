using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.Application.Devices;
using SpinGCS.Application.Parts;
using SpinGCS.Application.Services;
using SpinGCS.Domain.Entities;

namespace SpinGCS.App.ViewModels.Pages;

public partial class PartsViewModel : ViewModelBase
{
    private readonly IPartService _partService;
    private readonly IDeviceManagementService _deviceService;
    private readonly IAppSessionService _sessionService;
    private readonly IPartScreenLayoutService _screenLayoutService;
    private readonly IServiceProvider _serviceProvider;

    public override string Title => "Part Programs & Characteristics Editor";

    public DimensionEditorViewModel DimensionEditor { get; }

    // Parts List
    public ObservableCollection<Part> PartsList { get; } = [];

    [ObservableProperty]
    private Part? _selectedPart;

    // Characteristics List for Selected Part
    public ObservableCollection<Characteristic> CharacteristicsList { get; } = [];

    [ObservableProperty]
    private Characteristic? _selectedCharacteristic;

    // Available Channels for selection
    public ObservableCollection<Channel> AvailableChannels { get; } = [];

    // Part Form Editing
    [ObservableProperty]
    private string _editingPartName = "New Part";

    [ObservableProperty]
    private string _editingPartRevision = "1.0";

    [ObservableProperty]
    private string _editingPartDrawingRef = "DWG-1000";

    [ObservableProperty]
    private bool _editingPartActive = true;

    // ------------------------------------------------------------------
    // SOLARTRON ORBIT GCS INSPIRED SCREEN LAYOUT & READOUT CONFIGURATION
    // ------------------------------------------------------------------
    [ObservableProperty]
    private int _verticalBarsReadoutCount = 6;

    [ObservableProperty]
    private int _horizontalBarsReadoutCount = 6;

    [ObservableProperty]
    private int _numericReadoutCount = 6;

    [ObservableProperty]
    private string _selectedPartSettingsTab = "Screen"; // "Controls", "Logging", "Screen", "View Logs", "Mastering", "Clear Mastering", "SPC"

    [RelayCommand]
    public void SetPartSettingsTab(string tab)
    {
        SelectedPartSettingsTab = tab;
        StatusMessage = $"Selected Category: {tab}";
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

    private void SyncScreenLayout()
    {
        if (SelectedPart != null)
        {
            _screenLayoutService.SaveLayout(SelectedPart.Id, new PartScreenLayout
            {
                VerticalBarsCount = VerticalBarsReadoutCount,
                HorizontalBarsCount = HorizontalBarsReadoutCount,
                NumericReadoutCount = NumericReadoutCount
            });
        }
    }

    [RelayCommand]
    public void NavigateToGauge()
    {
        var shell = _serviceProvider.GetService(typeof(ShellViewModel)) as ShellViewModel;
        shell?.NavigateToIndex(0);
    }

    [RelayCommand]
    public void OpenDimensionsEditor()
    {
        if (SelectedPart != null)
        {
            _ = DimensionEditor.InitializeAsync(SelectedPart.Id);
            StatusMessage = $"Opened Dimensions Editor for '{SelectedPart.Name}'.";
        }
    }

    // Characteristic Form Editing
    [ObservableProperty]
    private string _editingCharName = "Outer Diameter";

    [ObservableProperty]
    private int _editingChannelId;

    [ObservableProperty]
    private decimal _editingNominal = 25.0000m;

    [ObservableProperty]
    private decimal _editingUpperTol = 0.0200m;

    [ObservableProperty]
    private decimal _editingLowerTol = 0.0200m;

    [ObservableProperty]
    private decimal _editingUsl = 25.0200m;

    [ObservableProperty]
    private decimal _editingLsl = 24.9800m;

    [ObservableProperty]
    private double _editingWarningPercent = 80.0;

    [ObservableProperty]
    private int _editingSubgroupSize = 5;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    public PartsViewModel(
        IPartService partService,
        IDeviceManagementService deviceService,
        IAppSessionService sessionService,
        IPartScreenLayoutService screenLayoutService,
        IServiceProvider serviceProvider,
        DimensionEditorViewModel dimensionEditor)
    {
        _partService = partService;
        _deviceService = deviceService;
        _sessionService = sessionService;
        _screenLayoutService = screenLayoutService;
        _serviceProvider = serviceProvider;
        DimensionEditor = dimensionEditor;

        _ = LoadInitialDataAsync();
    }

    [RelayCommand]
    public async Task LoadInitialDataAsync()
    {
        try
        {
            await LoadPartsAsync();
            await LoadChannelsAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to load parts: {ex.Message}";
        }
    }

    private async Task LoadPartsAsync()
    {
        var parts = await _partService.GetAllPartsAsync(activeOnly: false);
        PartsList.Clear();
        foreach (var p in parts)
        {
            PartsList.Add(p);
        }

        if (SelectedPart == null && PartsList.Count > 0)
        {
            SelectedPart = PartsList[0];
        }
    }

    private async Task LoadChannelsAsync()
    {
        AvailableChannels.Clear();
        var devices = await _deviceService.GetDevicesAsync();
        foreach (var dev in devices)
        {
            var channels = await _deviceService.GetChannelsByDeviceIdAsync(dev.Id);
            foreach (var ch in channels)
            {
                AvailableChannels.Add(ch);
            }
        }
    }

    partial void OnSelectedPartChanged(Part? value)
    {
        if (value != null)
        {
            EditingPartName = value.Name;
            EditingPartRevision = value.Revision;
            EditingPartDrawingRef = value.DrawingRef;
            EditingPartActive = value.Active;

            var layout = _screenLayoutService.GetLayout(value.Id);
            VerticalBarsReadoutCount = layout.VerticalBarsCount;
            HorizontalBarsReadoutCount = layout.HorizontalBarsCount;
            NumericReadoutCount = layout.NumericReadoutCount;

            _ = LoadCharacteristicsForPartAsync(value.Id);
            _ = DimensionEditor.InitializeAsync(value.Id);
        }
        else
        {
            CharacteristicsList.Clear();
        }
    }

    private async Task LoadCharacteristicsForPartAsync(int partId)
    {
        CharacteristicsList.Clear();
        var partWithChars = await _partService.GetPartWithCharacteristicsAsync(partId);
        if (partWithChars?.Characteristics != null)
        {
            foreach (var ch in partWithChars.Characteristics)
            {
                CharacteristicsList.Add(ch);
            }

            if (CharacteristicsList.Count > 0)
            {
                SelectedCharacteristic = CharacteristicsList[0];
            }
        }
    }

    partial void OnSelectedCharacteristicChanged(Characteristic? value)
    {
        if (value != null)
        {
            EditingCharName = value.Name;
            EditingChannelId = value.ChannelId;
            EditingNominal = value.Nominal;
            EditingUsl = value.Usl;
            EditingLsl = value.Lsl;
            EditingUpperTol = value.Usl - value.Nominal;
            EditingLowerTol = value.Nominal - value.Lsl;
            EditingWarningPercent = value.WarningPercent;
            EditingSubgroupSize = value.SubgroupSize;
        }
    }

    [RelayCommand]
    public void RecalculateLimitsFromTol()
    {
        var limits = _partService.ComputeLimitsFromTolerances(EditingNominal, EditingUpperTol, EditingLowerTol);
        EditingUsl = limits.Usl;
        EditingLsl = limits.Lsl;
    }

    [RelayCommand]
    public async Task SavePartAsync()
    {
        int userId = _sessionService.CurrentUser?.Id ?? 1;
        var part = SelectedPart ?? new Part();

        part.Name = EditingPartName;
        part.Revision = EditingPartRevision;
        part.DrawingRef = EditingPartDrawingRef;
        part.Active = EditingPartActive;

        // Encode screen layout settings in DrawingRef or part config if needed
        var saved = await _partService.SavePartAsync(part, userId);
        _screenLayoutService.SaveLayout(saved.Id, new PartScreenLayout
        {
            VerticalBarsCount = VerticalBarsReadoutCount,
            HorizontalBarsCount = HorizontalBarsReadoutCount,
            NumericReadoutCount = NumericReadoutCount
        });
        StatusMessage = $"Part '{saved.Name}' saved successfully (Screen Layout: {VerticalBarsReadoutCount} Vert, {HorizontalBarsReadoutCount} Horiz, {NumericReadoutCount} DRO).";
        await LoadPartsAsync();
        SelectedPart = PartsList.FirstOrDefault(p => p.Id == saved.Id);
    }

    [RelayCommand]
    public async Task SaveCharacteristicAsync()
    {
        if (SelectedPart == null)
        {
            StatusMessage = "Please select or create a Part first.";
            return;
        }

        int userId = _sessionService.CurrentUser?.Id ?? 1;
        var ch = SelectedCharacteristic ?? new Characteristic { PartId = SelectedPart.Id };

        ch.PartId = SelectedPart.Id;
        ch.Name = EditingCharName;
        ch.ChannelId = EditingChannelId;
        ch.Nominal = EditingNominal;
        ch.Usl = EditingUsl;
        ch.Lsl = EditingLsl;
        ch.WarningPercent = EditingWarningPercent;
        ch.SubgroupSize = EditingSubgroupSize;

        try
        {
            var saved = await _partService.SaveCharacteristicAsync(ch, userId);
            StatusMessage = $"Characteristic '{saved.Name}' saved successfully.";
            await LoadCharacteristicsForPartAsync(SelectedPart.Id);
            SelectedCharacteristic = CharacteristicsList.FirstOrDefault(c => c.Id == saved.Id);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Validation Error: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task DeleteCharacteristicAsync()
    {
        if (SelectedCharacteristic == null || SelectedPart == null) return;

        int userId = _sessionService.CurrentUser?.Id ?? 1;
        await _partService.DeleteCharacteristicAsync(SelectedCharacteristic.Id, userId);
        StatusMessage = $"Characteristic '{SelectedCharacteristic.Name}' deleted.";
        await LoadCharacteristicsForPartAsync(SelectedPart.Id);
    }

    [RelayCommand]
    public void NewPart()
    {
        SelectedPart = null;
        EditingPartName = "New Part Program";
        EditingPartRevision = "1.0";
        EditingPartDrawingRef = "DWG-";
        EditingPartActive = true;
        CharacteristicsList.Clear();
        SelectedCharacteristic = null;
    }

    [RelayCommand]
    public void NewCharacteristic()
    {
        SelectedCharacteristic = null;
        EditingCharName = "New Dimension";
        EditingChannelId = AvailableChannels.FirstOrDefault()?.Id ?? 0;
        EditingNominal = 10.0000m;
        EditingUpperTol = 0.0100m;
        EditingLowerTol = 0.0100m;
        RecalculateLimitsFromTol();
        EditingWarningPercent = 80.0;
        EditingSubgroupSize = 5;
    }
}
