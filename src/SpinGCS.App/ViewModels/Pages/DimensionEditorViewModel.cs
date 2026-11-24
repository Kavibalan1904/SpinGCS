using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.Application.Devices;
using SpinGCS.Application.Formulas;
using SpinGCS.Application.Parts;
using SpinGCS.Application.Services;
using SpinGCS.Domain.Entities;

namespace SpinGCS.App.ViewModels.Pages;

public partial class DimensionRowViewModel : ObservableObject
{
    [ObservableProperty]
    private int _index;

    [ObservableProperty]
    private string _dimensionName = "Dimension 1";

    [ObservableProperty]
    private string _dimensionType = "Readout"; // "Readout" or "Logic"

    public DimensionConfig Config { get; set; } = new();

    public DimensionRowViewModel(int index, string name, string type, DimensionConfig? config = null)
    {
        _index = index;
        _dimensionName = name;
        _dimensionType = type;
        Config = config ?? new DimensionConfig { Index = index, Name = name, DimensionType = type };
    }
}

public partial class ParameterRowViewModel : ObservableObject
{
    [ObservableProperty]
    private string _parameterName = "A";

    [ObservableProperty]
    private ChannelOption? _selectedChannel;

    public ObservableCollection<ChannelOption> AvailableChannels { get; }

    public ParameterRowViewModel(string paramName, ChannelOption? selected, ObservableCollection<ChannelOption> channels)
    {
        _parameterName = paramName;
        _selectedChannel = selected;
        AvailableChannels = channels;
    }
}

public record ChannelOption(int? Id, string DisplayName);

public partial class DimensionEditorViewModel : ObservableObject
{
    private readonly IPartService _partService;
    private readonly IDeviceManagementService _deviceService;
    private readonly IAppSessionService _sessionService;

    // Available Probe / Channel options (e.g. None, Probe 01, Probe 02, etc.)
    public ObservableCollection<ChannelOption> ChannelOptions { get; } = [];

    // Left List of Dimensions
    public ObservableCollection<DimensionRowViewModel> DimensionsList { get; } = [];

    [ObservableProperty]
    private DimensionRowViewModel? _selectedDimension;

    // Top Right Settings
    [ObservableProperty]
    private string _dimensionName = "Dimension 1";

    [ObservableProperty]
    private string _displayMode = "Track"; // Track, Peak+, Peak-, Diff

    [ObservableProperty]
    private bool _isEnabled = true;

    [ObservableProperty]
    private bool _isVisible = true;

    [ObservableProperty]
    private bool _isStandardScale = true;

    [ObservableProperty]
    private double _scaleMax = 5.0;

    [ObservableProperty]
    private double _scaleMin = -5.0;

    [ObservableProperty]
    private int _resolution = 4;

    [ObservableProperty]
    private double _preset;

    [ObservableProperty]
    private string _colour = "#2E7D32"; // Green

    // Formula Presets & Expression
    public static IReadOnlyList<FormulaPreset> FormulaPresets => FormulaEngine.StandardPresets;

    [ObservableProperty]
    private FormulaPreset? _selectedFormulaPreset;

    [ObservableProperty]
    private string _formulaName = "None";

    [ObservableProperty]
    private string _formulaExpression = "A";

    // Parameters Table
    public ObservableCollection<ParameterRowViewModel> ParametersList { get; } = [];

    // Bottom Limit Sections
    [ObservableProperty]
    private bool _warningLimitEnabled = true;

    [ObservableProperty]
    private double _warningMax = 0.5;

    [ObservableProperty]
    private double _warningMin = -0.5;

    [ObservableProperty]
    private string _warningColour = "#F57C00"; // Amber

    [ObservableProperty]
    private bool _failLimitEnabled = true;

    [ObservableProperty]
    private double _failMax = 1.0;

    [ObservableProperty]
    private double _failMin = -1.0;

    [ObservableProperty]
    private string _failColour = "#D32F2F"; // Red

    [ObservableProperty]
    private bool _peakTrackingEnabled = true;

    [ObservableProperty]
    private string _peakPlusColour = "#000000";

    [ObservableProperty]
    private string _peakMinusColour = "#000000";

    [ObservableProperty]
    private string _dimensionUnits = "mm";

    [ObservableProperty]
    private string _statusFeedback = string.Empty;

    public int? CurrentPartId { get; private set; }

    public DimensionEditorViewModel(
        IPartService partService,
        IDeviceManagementService deviceService,
        IAppSessionService sessionService)
    {
        _partService = partService;
        _deviceService = deviceService;
        _sessionService = sessionService;

        _selectedFormulaPreset = FormulaPresets.Count > 0 ? FormulaPresets[0] : null;
    }

    public async Task InitializeAsync(int partId)
    {
        CurrentPartId = partId;
        await LoadChannelOptionsAsync();
        await LoadDimensionsFromPartAsync(partId);
    }

    private async Task LoadChannelOptionsAsync()
    {
        ChannelOptions.Clear();
        ChannelOptions.Add(new ChannelOption(null, "None"));

        var devices = await _deviceService.GetDevicesAsync();
        foreach (var dev in devices)
        {
            var channels = await _deviceService.GetChannelsByDeviceIdAsync(dev.Id);
            foreach (var ch in channels.OrderBy(c => c.InputIndex))
            {
                ChannelOptions.Add(new ChannelOption(ch.Id, $"Probe {ch.Id:D2} ({ch.Name})"));
            }
        }
    }

    public async Task LoadDimensionsFromPartAsync(int partId)
    {
        DimensionsList.Clear();
        var part = await _partService.GetPartWithCharacteristicsAsync(partId);
        if (part?.Characteristics != null && part.Characteristics.Count > 0)
        {
            int index = 1;
            foreach (var ch in part.Characteristics.OrderBy(c => c.ChannelId))
            {
                DimensionConfig config;
                if (!string.IsNullOrWhiteSpace(ch.FormulaJson))
                {
                    try
                    {
                        config = JsonSerializer.Deserialize<DimensionConfig>(ch.FormulaJson) ?? new DimensionConfig();
                    }
                    catch
                    {
                        config = CreateDefaultConfigFromCharacteristic(index, ch);
                    }
                }
                else
                {
                    config = CreateDefaultConfigFromCharacteristic(index, ch);
                }

                config.Index = index;
                var row = new DimensionRowViewModel(index, ch.Name, config.DimensionType, config);
                DimensionsList.Add(row);
                index++;
            }
        }
        else
        {
            // Populate standard Orbit GCS 8 dimensions if empty
            for (int i = 1; i <= 8; i++)
            {
                var config = new DimensionConfig
                {
                    Index = i,
                    Name = $"Dimension {i}",
                    DimensionType = "Readout",
                    FormulaName = "None",
                    FormulaExpression = "A",
                    ParameterMappings = new Dictionary<string, int> { ["A"] = i },
                    ScaleMax = 5.0,
                    ScaleMin = -5.0,
                    Resolution = 4,
                    Preset = 0.0,
                    WarningMax = 0.5,
                    WarningMin = -0.5,
                    FailMax = 1.0,
                    FailMin = -1.0,
                    Units = "mm"
                };
                DimensionsList.Add(new DimensionRowViewModel(i, $"Dimension {i}", "Readout", config));
            }
        }

        if (DimensionsList.Count > 0)
        {
            SelectedDimension = DimensionsList[0];
        }
    }

    private static DimensionConfig CreateDefaultConfigFromCharacteristic(int index, Characteristic ch)
    {
        return new DimensionConfig
        {
            Index = index,
            Name = ch.Name,
            DimensionType = "Readout",
            DisplayMode = "Track",
            Enabled = true,
            Visible = true,
            ScaleMax = 5.0,
            ScaleMin = -5.0,
            Resolution = 4,
            Preset = (double)ch.Nominal,
            FormulaName = "None",
            FormulaExpression = "A",
            ParameterMappings = new Dictionary<string, int> { ["A"] = ch.ChannelId },
            WarningLimitEnabled = true,
            WarningMax = (double)(ch.Usl - ch.Nominal) * (ch.WarningPercent / 100.0),
            WarningMin = -(double)(ch.Nominal - ch.Lsl) * (ch.WarningPercent / 100.0),
            FailLimitEnabled = true,
            FailMax = (double)(ch.Usl - ch.Nominal),
            FailMin = -(double)(ch.Nominal - ch.Lsl),
            Units = "mm"
        };
    }

    partial void OnSelectedDimensionChanged(DimensionRowViewModel? value)
    {
        if (value == null) return;

        var cfg = value.Config;
        DimensionName = cfg.Name;
        DisplayMode = cfg.DisplayMode;
        IsEnabled = cfg.Enabled;
        IsVisible = cfg.Visible;
        IsStandardScale = cfg.IsStandardScale;
        ScaleMax = cfg.ScaleMax;
        ScaleMin = cfg.ScaleMin;
        Resolution = cfg.Resolution;
        Preset = cfg.Preset;
        Colour = cfg.Colour;

        FormulaName = cfg.FormulaName;
        FormulaExpression = cfg.FormulaExpression;
        SelectedFormulaPreset = FormulaPresets.FirstOrDefault(p =>
            string.Equals(p.Expression, cfg.FormulaExpression, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(p.Name, cfg.FormulaName, StringComparison.OrdinalIgnoreCase)) ?? FormulaPresets.Last();

        WarningLimitEnabled = cfg.WarningLimitEnabled;
        WarningMax = cfg.WarningMax;
        WarningMin = cfg.WarningMin;
        WarningColour = cfg.WarningColour;

        FailLimitEnabled = cfg.FailLimitEnabled;
        FailMax = cfg.FailMax;
        FailMin = cfg.FailMin;
        FailColour = cfg.FailColour;

        PeakTrackingEnabled = cfg.PeakTrackingEnabled;
        PeakPlusColour = cfg.PeakPlusColour;
        PeakMinusColour = cfg.PeakMinusColour;
        DimensionUnits = cfg.Units;

        PopulateParametersList(cfg);
    }

    private void PopulateParametersList(DimensionConfig cfg)
    {
        ParametersList.Clear();
        var paramNames = FormulaEngine.ExtractParameters(cfg.FormulaExpression);

        foreach (var p in paramNames)
        {
            cfg.ParameterMappings.TryGetValue(p, out int chId);
            var selectedOption = ChannelOptions.FirstOrDefault(c => c.Id == chId) ?? ChannelOptions.FirstOrDefault();
            ParametersList.Add(new ParameterRowViewModel(p, selectedOption, ChannelOptions));
        }
    }

    [RelayCommand]
    public void SetDisplayMode(string mode)
    {
        DisplayMode = mode;
        if (SelectedDimension != null)
        {
            SelectedDimension.Config.DisplayMode = mode;
        }
    }

    partial void OnSelectedFormulaPresetChanged(FormulaPreset? value)
    {
        if (value != null && !string.IsNullOrWhiteSpace(value.Expression))
        {
            FormulaName = value.Name;
            FormulaExpression = value.Expression;
        }
    }

    [RelayCommand]
    public void SetFormula()
    {
        if (SelectedDimension == null) return;

        SelectedDimension.Config.FormulaName = FormulaName;
        SelectedDimension.Config.FormulaExpression = FormulaExpression;

        // Auto-extract parameters from expression
        PopulateParametersList(SelectedDimension.Config);
        StatusFeedback = $"Formula '{FormulaExpression}' set successfully. Parameters updated.";
    }

    [RelayCommand]
    public void SetParameters()
    {
        if (SelectedDimension == null) return;

        SelectedDimension.Config.ParameterMappings.Clear();
        foreach (var paramRow in ParametersList)
        {
            if (paramRow.SelectedChannel?.Id != null)
            {
                SelectedDimension.Config.ParameterMappings[paramRow.ParameterName] = paramRow.SelectedChannel.Id.Value;
            }
        }

        StatusFeedback = "Parameter channel mappings updated successfully.";
    }

    [RelayCommand]
    public void AddDimension()
    {
        int newIdx = DimensionsList.Count + 1;
        string name = $"Dimension {newIdx}";
        var cfg = new DimensionConfig
        {
            Index = newIdx,
            Name = name,
            DimensionType = "Readout",
            FormulaName = "None",
            FormulaExpression = "A",
            ParameterMappings = new Dictionary<string, int> { ["A"] = Math.Min(newIdx, 8) }
        };
        var row = new DimensionRowViewModel(newIdx, name, "Readout", cfg);
        DimensionsList.Add(row);
        SelectedDimension = row;
        StatusFeedback = $"Added '{name}'.";
    }

    [RelayCommand]
    public void AddLogic()
    {
        int newIdx = DimensionsList.Count + 1;
        string name = $"Logic {newIdx}";
        var cfg = new DimensionConfig
        {
            Index = newIdx,
            Name = name,
            DimensionType = "Logic",
            FormulaName = "Pass/Fail Logic",
            FormulaExpression = "A & B"
        };
        var row = new DimensionRowViewModel(newIdx, name, "Logic", cfg);
        DimensionsList.Add(row);
        SelectedDimension = row;
        StatusFeedback = $"Added '{name}' (Logic).";
    }

    [RelayCommand]
    public void CopyDimension()
    {
        if (SelectedDimension == null) return;

        int newIdx = DimensionsList.Count + 1;
        string json = JsonSerializer.Serialize(SelectedDimension.Config);
        var copiedConfig = JsonSerializer.Deserialize<DimensionConfig>(json) ?? new DimensionConfig();
        copiedConfig.Index = newIdx;
        copiedConfig.Name = $"{SelectedDimension.DimensionName} (Copy)";

        var row = new DimensionRowViewModel(newIdx, copiedConfig.Name, copiedConfig.DimensionType, copiedConfig);
        DimensionsList.Add(row);
        SelectedDimension = row;
        StatusFeedback = $"Copied '{SelectedDimension.DimensionName}'.";
    }

    [RelayCommand]
    public void DeleteDimension()
    {
        if (SelectedDimension == null) return;
        string name = SelectedDimension.DimensionName;
        int idx = DimensionsList.IndexOf(SelectedDimension);
        DimensionsList.Remove(SelectedDimension);

        if (DimensionsList.Count > 0)
        {
            SelectedDimension = DimensionsList[Math.Clamp(idx, 0, DimensionsList.Count - 1)];
        }
        else
        {
            SelectedDimension = null;
        }

        StatusFeedback = $"Deleted '{name}'.";
    }

    [RelayCommand]
    public void DeleteAllDimensions()
    {
        DimensionsList.Clear();
        SelectedDimension = null;
        StatusFeedback = "All dimensions removed.";
    }

    [RelayCommand]
    public void MoveUp()
    {
        if (SelectedDimension == null) return;
        int idx = DimensionsList.IndexOf(SelectedDimension);
        if (idx > 0)
        {
            DimensionsList.Move(idx, idx - 1);
            ReindexDimensions();
        }
    }

    [RelayCommand]
    public void MoveDown()
    {
        if (SelectedDimension == null) return;
        int idx = DimensionsList.IndexOf(SelectedDimension);
        if (idx < DimensionsList.Count - 1)
        {
            DimensionsList.Move(idx, idx + 1);
            ReindexDimensions();
        }
    }

    private void ReindexDimensions()
    {
        for (int i = 0; i < DimensionsList.Count; i++)
        {
            DimensionsList[i].Index = i + 1;
            DimensionsList[i].Config.Index = i + 1;
        }
    }

    [RelayCommand]
    public async Task SaveAllAsync()
    {
        if (CurrentPartId == null)
        {
            StatusFeedback = "No Part Program selected.";
            return;
        }

        // Commit current editing fields into SelectedDimension
        if (SelectedDimension != null)
        {
            var cfg = SelectedDimension.Config;
            cfg.Name = DimensionName;
            SelectedDimension.DimensionName = DimensionName;
            cfg.DisplayMode = DisplayMode;
            cfg.Enabled = IsEnabled;
            cfg.Visible = IsVisible;
            cfg.IsStandardScale = IsStandardScale;
            cfg.ScaleMax = ScaleMax;
            cfg.ScaleMin = ScaleMin;
            cfg.Resolution = Resolution;
            cfg.Preset = Preset;
            cfg.Colour = Colour;
            cfg.FormulaName = FormulaName;
            cfg.FormulaExpression = FormulaExpression;
            cfg.WarningLimitEnabled = WarningLimitEnabled;
            cfg.WarningMax = WarningMax;
            cfg.WarningMin = WarningMin;
            cfg.WarningColour = WarningColour;
            cfg.FailLimitEnabled = FailLimitEnabled;
            cfg.FailMax = FailMax;
            cfg.FailMin = FailMin;
            cfg.FailColour = FailColour;
            cfg.PeakTrackingEnabled = PeakTrackingEnabled;
            cfg.Units = DimensionUnits;

            cfg.ParameterMappings.Clear();
            foreach (var p in ParametersList)
            {
                if (p.SelectedChannel?.Id != null)
                {
                    cfg.ParameterMappings[p.ParameterName] = p.SelectedChannel.Id.Value;
                }
            }
        }

        int userId = _sessionService.CurrentUser?.Id ?? 1;

        try
        {
            // Persist to characteristics in the database
            foreach (var dim in DimensionsList)
            {
                var cfg = dim.Config;
                int defaultChannelId = 0;
                foreach (var mappedId in cfg.ParameterMappings.Values)
                {
                    defaultChannelId = mappedId;
                    break;
                }
                if (defaultChannelId == 0) defaultChannelId = dim.Index;

                double rawWarnPercent = 80.0;
                if (cfg.FailMax > 0 && cfg.WarningMax > 0)
                {
                    rawWarnPercent = (cfg.WarningMax / cfg.FailMax) * 100.0;
                }
                double safeWarnPercent = Math.Clamp(rawWarnPercent, 1.0, 99.0);

                var ch = new Characteristic
                {
                    PartId = CurrentPartId.Value,
                    Name = cfg.Name,
                    ChannelId = defaultChannelId,
                    Nominal = (decimal)cfg.Preset,
                    Usl = (decimal)(cfg.Preset + cfg.FailMax),
                    Lsl = (decimal)(cfg.Preset + cfg.FailMin),
                    WarningPercent = safeWarnPercent,
                    SubgroupSize = 5,
                    FormulaJson = JsonSerializer.Serialize(cfg)
                };

                await _partService.SaveCharacteristicAsync(ch, userId);
            }

            StatusFeedback = $"Successfully saved {DimensionsList.Count} dimensions to Part Program.";
        }
        catch (Exception ex)
        {
            StatusFeedback = $"Error saving dimensions: {ex.Message}";
        }
    }
}
