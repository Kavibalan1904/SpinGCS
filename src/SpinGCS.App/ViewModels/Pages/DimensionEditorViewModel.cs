using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.Application.Acquisition;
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

    public int CharacteristicId { get; set; }

    public DimensionConfig Config { get; set; } = new();

    public DimensionRowViewModel(int index, string name, string type, DimensionConfig? config = null, int characteristicId = 0)
    {
        _index = index;
        _dimensionName = name;
        _dimensionType = type;
        CharacteristicId = characteristicId;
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

public partial class ParameterMappingItemViewModel : ObservableObject
{
    [ObservableProperty]
    private string _parameter = "A";

    [ObservableProperty]
    private int? _mappedChannelId;

    [ObservableProperty]
    private string _mappedName = "None";

    [ObservableProperty]
    private string _mappedDescription = "Unassigned";

    public ParameterMappingItemViewModel(string parameter, int? mappedChannelId, string mappedName, string mappedDescription)
    {
        _parameter = parameter;
        _mappedChannelId = mappedChannelId;
        _mappedName = mappedName;
        _mappedDescription = mappedDescription;
    }
}

public partial class ProbeModuleItemViewModel : ObservableObject
{
    public int ChannelId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string HardwareId { get; init; } = string.Empty;
    public string DeviceType { get; init; } = "DP";
    public string Units { get; init; } = "mm";

    [ObservableProperty]
    private double _liveValue;

    [ObservableProperty]
    private string _liveValueDisplay = "+0.0000 mm";

    public ProbeModuleItemViewModel(int channelId, string name, string hardwareId, string deviceType, string units)
    {
        ChannelId = channelId;
        Name = name;
        HardwareId = hardwareId;
        DeviceType = deviceType;
        Units = units;
    }

    public void UpdateLiveValue(double val)
    {
        LiveValue = val;
        LiveValueDisplay = $"{(val >= 0 ? "+" : "")}{val:F4} {Units}";
    }
}

public partial class DimensionEditorViewModel : ObservableObject
{
    private readonly IPartService _partService;
    private readonly IDeviceManagementService _deviceService;
    private readonly IAppSessionService _sessionService;
    private readonly IAcquisitionEngine? _acquisitionEngine;
    private int _loadGeneration;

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

    private static double ParseDoubleSafe(string? text, double fallback = 0.0)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        string normalized = text.Trim().Replace(',', '.');
        if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
        {
            return val;
        }
        return fallback;
    }

    [ObservableProperty]
    private string _scaleMaxText = "5.0";

    [ObservableProperty]
    private string _scaleMinText = "-5.0";

    [ObservableProperty]
    private int _resolution = 3;

    [ObservableProperty]
    private string _presetText = "0.0";

    partial void OnScaleMaxTextChanged(string value) => OnPropertyChanged(nameof(ScaleMax));
    partial void OnScaleMinTextChanged(string value) => OnPropertyChanged(nameof(ScaleMin));
    partial void OnPresetTextChanged(string value) => OnPropertyChanged(nameof(Preset));

    public double ScaleMax
    {
        get => ParseDoubleSafe(ScaleMaxText, 5.0);
        set => ScaleMaxText = value.ToString("G", CultureInfo.InvariantCulture);
    }

    public double ScaleMin
    {
        get => ParseDoubleSafe(ScaleMinText, -5.0);
        set => ScaleMinText = value.ToString("G", CultureInfo.InvariantCulture);
    }

    public double Preset
    {
        get => ParseDoubleSafe(PresetText, 0.0);
        set => PresetText = value.ToString("G", CultureInfo.InvariantCulture);
    }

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

    // Parameters Table (Quick View)
    public ObservableCollection<ParameterRowViewModel> ParametersList { get; } = [];

    // -------------------------------------------------------------
    // MODAL DIALOG 1: FORMULA BUILDER (Ametek Metrology Inspiration)
    // -------------------------------------------------------------
    [ObservableProperty]
    private bool _isFormulaBuilderOpen;

    [ObservableProperty]
    private string _builderFormulaName = "Custom Formula";

    [ObservableProperty]
    private string _builderFormulaExpression = "A + B";

    [ObservableProperty]
    private string _builderFormulaStatus = "Valid syntax";

    [ObservableProperty]
    private bool _isBuilderFormulaValid = true;

    [ObservableProperty]
    private bool _workInDegrees;

    [ObservableProperty]
    private FormulaPreset? _selectedBuilderPreset;

    // -------------------------------------------------------------
    // MODAL DIALOG 2: PARAMETER MAPPING (Spin GCS Inspiration)
    // -------------------------------------------------------------
    [ObservableProperty]
    private bool _isParameterMappingOpen;

    [ObservableProperty]
    private string _mappingHeaderTitle = "Formula: A + B";

    public ObservableCollection<ParameterMappingItemViewModel> MappingParameters { get; } = [];

    [ObservableProperty]
    private ParameterMappingItemViewModel? _selectedMappingParameter;

    public ObservableCollection<ProbeModuleItemViewModel> AvailableProbes { get; } = [];

    [ObservableProperty]
    private ProbeModuleItemViewModel? _selectedProbe;

    [ObservableProperty]
    private string _mappingStatusMessage = string.Empty;

    // Bottom Limit Sections
    [ObservableProperty]
    private bool _warningLimitEnabled = true;

    [ObservableProperty]
    private string _warningMaxText = "0.5";

    [ObservableProperty]
    private string _warningMinText = "-0.5";

    [ObservableProperty]
    private string _warningColour = "#F57C00"; // Amber

    [ObservableProperty]
    private bool _failLimitEnabled = true;

    [ObservableProperty]
    private string _failMaxText = "1.0";

    [ObservableProperty]
    private string _failMinText = "-1.0";

    partial void OnWarningMaxTextChanged(string value) => OnPropertyChanged(nameof(WarningMax));
    partial void OnWarningMinTextChanged(string value) => OnPropertyChanged(nameof(WarningMin));
    partial void OnFailMaxTextChanged(string value) => OnPropertyChanged(nameof(FailMax));
    partial void OnFailMinTextChanged(string value) => OnPropertyChanged(nameof(FailMin));

    public double WarningMax
    {
        get => ParseDoubleSafe(WarningMaxText, 0.5);
        set => WarningMaxText = value.ToString("G", CultureInfo.InvariantCulture);
    }

    public double WarningMin
    {
        get => ParseDoubleSafe(WarningMinText, -0.5);
        set => WarningMinText = value.ToString("G", CultureInfo.InvariantCulture);
    }

    public double FailMax
    {
        get => ParseDoubleSafe(FailMaxText, 1.0);
        set => FailMaxText = value.ToString("G", CultureInfo.InvariantCulture);
    }

    public double FailMin
    {
        get => ParseDoubleSafe(FailMinText, -1.0);
        set => FailMinText = value.ToString("G", CultureInfo.InvariantCulture);
    }

    [ObservableProperty]
    private string _failColour = "#D32F2F"; // Red

    [ObservableProperty]
    private bool _peakTrackingEnabled = true;

    [ObservableProperty]
    private string _peakPlusColour = "#000000";

    [ObservableProperty]
    private string _peakMinusColour = "#000000";

    // -------------------------------------------------------------
    // MODAL DIALOG 3: COLOR PICKER (Custom Color Selection)
    // -------------------------------------------------------------
    [ObservableProperty]
    private bool _isColorPickerOpen;

    [ObservableProperty]
    private string _colorPickerTarget = "Colour"; // "Colour", "WarningColour", "FailColour", "PeakPlusColour", "PeakMinusColour"

    [ObservableProperty]
    private string _colorPickerTitle = "Select Dimension Colour";

    [ObservableProperty]
    private string _selectedColorHex = "#2E7D32";

    public ObservableCollection<string> PaletteColors { get; } =
    [
        // Row 1: Metrology Standards
        "#2E7D32", "#4CAF50", "#81C784", "#1B5E20", "#388E3C", "#00C853", "#64DD17", "#76FF03",
        // Row 2: Warnings & Alarms
        "#F57C00", "#FF9800", "#FFB74D", "#E65100", "#FF6D00", "#FFD600", "#FBC02D", "#FFF176",
        // Row 3: Rejects & Failures
        "#D32F2F", "#F44336", "#E57373", "#B71C1C", "#FF1744", "#C2185B", "#E91E63", "#880E4F",
        // Row 4: Blues & Cyans
        "#1976D2", "#2196F3", "#64B5F6", "#0D47A1", "#0288D1", "#00BCD4", "#00E5FF", "#00838F",
        // Row 5: Purples & Magentas
        "#7B1FA2", "#9C27B0", "#BA68C8", "#4A148C", "#651FFF", "#3F51B5", "#303F9F", "#1A237E",
        // Row 6: Monochrome & Grayscale
        "#000000", "#212121", "#424242", "#616161", "#9E9E9E", "#BDBDBD", "#E0E0E0", "#FFFFFF"
    ];

    [ObservableProperty]
    private string _dimensionUnits = "mm";

    [ObservableProperty]
    private string _statusFeedback = string.Empty;

    public int? CurrentPartId { get; private set; }
    public bool HasSavedChanges { get; private set; }

    public DimensionEditorViewModel(
        IPartService partService,
        IDeviceManagementService deviceService,
        IAppSessionService sessionService,
        IAcquisitionEngine? acquisitionEngine = null)
    {
        _partService = partService;
        _deviceService = deviceService;
        _sessionService = sessionService;
        _acquisitionEngine = acquisitionEngine;

        _selectedFormulaPreset = FormulaPresets.Count > 0 ? FormulaPresets[0] : null;
    }

    public async Task InitializeAsync(int partId)
    {
        int gen = Interlocked.Increment(ref _loadGeneration);
        CurrentPartId = partId;
        HasSavedChanges = false;
        StatusFeedback = string.Empty;
        await LoadChannelOptionsAsync(gen);
        if (gen != _loadGeneration) return;
        await LoadDimensionsFromPartAsync(partId, gen);
    }

    private async Task LoadChannelOptionsAsync(int? expectedGen = null)
    {
        var loadedOptions = new List<ChannelOption> { new(null, "None") };

        var devices = await _deviceService.GetDevicesAsync();
        foreach (var dev in devices)
        {
            var channels = await _deviceService.GetChannelsByDeviceIdAsync(dev.Id);
            foreach (var ch in channels.OrderBy(c => c.InputIndex))
            {
                loadedOptions.Add(new ChannelOption(ch.Id, $"Probe {ch.Id:D2} ({ch.Name})"));
            }
        }

        if (expectedGen.HasValue && expectedGen.Value != _loadGeneration) return;

        ChannelOptions.Clear();
        foreach (var opt in loadedOptions)
        {
            ChannelOptions.Add(opt);
        }
    }

    public async Task LoadDimensionsFromPartAsync(int partId, int? expectedGen = null)
    {
        var part = await _partService.GetPartWithCharacteristicsAsync(partId);
        if (expectedGen.HasValue && expectedGen.Value != _loadGeneration) return;

        DimensionsList.Clear();
        var activeCharacteristics = part?.Characteristics?
            .Where(c => !c.IsDeleted)
            .OrderBy(c => c.Id)
            .ToList() ?? [];

        if (activeCharacteristics.Count > 0)
        {
            var loaded = new List<(Characteristic Ch, DimensionConfig Config)>(activeCharacteristics.Count);
            int fallbackIndex = 1;
            foreach (var ch in activeCharacteristics)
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
                        config = CreateDefaultConfigFromCharacteristic(fallbackIndex, ch);
                    }
                }
                else
                {
                    config = CreateDefaultConfigFromCharacteristic(fallbackIndex, ch);
                }

                config.Name = ch.Name;
                loaded.Add((ch, config));
                fallbackIndex++;
            }

            // Preserve user-saved Reorder index first, falling back to DB Id
            var ordered = loaded
                .OrderBy(x => x.Config.Index > 0 ? x.Config.Index : int.MaxValue)
                .ThenBy(x => x.Ch.Id)
                .ToList();

            for (int i = 0; i < ordered.Count; i++)
            {
                int index = i + 1;
                var (ch, config) = ordered[i];
                config.Index = index;
                var row = new DimensionRowViewModel(index, ch.Name, config.DimensionType, config, ch.Id);
                DimensionsList.Add(row);
            }
        }
        else
        {
            // Populate standard 8 dimensions by default when part has no characteristics yet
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
                    Resolution = 3,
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

        SelectedDimension = DimensionsList.Count > 0 ? DimensionsList[0] : null;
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
            Resolution = 3,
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

    private bool _isLoadingDimension;

    partial void OnSelectedDimensionChanged(DimensionRowViewModel? value)
    {
        if (value == null) return;

        _isLoadingDimension = true;
        try
        {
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
        finally
        {
            _isLoadingDimension = false;
        }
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
        if (_isLoadingDimension) return;
        if (value != null && !string.IsNullOrWhiteSpace(value.Expression))
        {
            FormulaName = value.Name;
            if (SelectedDimension != null)
            {
                SelectedDimension.Config.FormulaName = value.Name;
            }
            FormulaExpression = value.Expression;
        }
    }

    partial void OnFormulaExpressionChanged(string value)
    {
        if (_isLoadingDimension || SelectedDimension == null) return;

        var cfg = SelectedDimension.Config;
        // Preserve any channel mappings already chosen in the inline table
        foreach (var row in ParametersList)
        {
            if (row.SelectedChannel?.Id != null)
            {
                cfg.ParameterMappings[row.ParameterName] = row.SelectedChannel.Id.Value;
            }
        }

        cfg.FormulaExpression = value;
        PopulateParametersList(cfg);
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

    // -------------------------------------------------------------
    // FORMULA BUILDER COMMANDS (Ametek Metrology Inspiration)
    // -------------------------------------------------------------
    [RelayCommand]
    public void OpenFormulaBuilder()
    {
        BuilderFormulaName = string.IsNullOrWhiteSpace(FormulaName) || FormulaName == "None" ? "Custom Formula" : FormulaName;
        BuilderFormulaExpression = string.IsNullOrWhiteSpace(FormulaExpression) ? "A + B" : FormulaExpression;
        SelectedBuilderPreset = FormulaPresets.FirstOrDefault(p =>
            string.Equals(p.Expression, BuilderFormulaExpression, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(p.Name, BuilderFormulaName, StringComparison.OrdinalIgnoreCase));

        ValidateBuilderFormula();
        IsFormulaBuilderOpen = true;
    }

    [RelayCommand]
    public void CloseFormulaBuilder()
    {
        IsFormulaBuilderOpen = false;
    }

    partial void OnBuilderFormulaExpressionChanged(string value)
    {
        ValidateBuilderFormula();
    }

    partial void OnSelectedBuilderPresetChanged(FormulaPreset? value)
    {
        if (value != null)
        {
            BuilderFormulaName = value.Name;
            BuilderFormulaExpression = value.Expression;
            ValidateBuilderFormula();
        }
    }

    private void ValidateBuilderFormula()
    {
        if (string.IsNullOrWhiteSpace(BuilderFormulaExpression))
        {
            IsBuilderFormulaValid = false;
            BuilderFormulaStatus = "Expression cannot be empty.";
            return;
        }

        var (isValid, errorMessage) = FormulaEngine.Validate(BuilderFormulaExpression);
        IsBuilderFormulaValid = isValid;
        if (isValid)
        {
            var detected = FormulaEngine.ExtractParameters(BuilderFormulaExpression);
            BuilderFormulaStatus = detected.Count > 0
                ? $"Valid: Detected {detected.Count} parameter(s): [{string.Join(", ", detected)}]"
                : "Valid constant expression";
        }
        else
        {
            BuilderFormulaStatus = $"Syntax Error: {errorMessage}";
        }
    }

    [RelayCommand]
    public void InsertToken(string token)
    {
        if (string.IsNullOrEmpty(token)) return;

        // Smart whitespace spacing
        if (string.IsNullOrWhiteSpace(BuilderFormulaExpression))
        {
            BuilderFormulaExpression = token;
        }
        else
        {
            bool isOp = token is "+" or "-" or "*" or "/" or "=" or "!=" or "<" or ">" or "<=" or ">=" or "&" or "|";
            if (isOp)
            {
                BuilderFormulaExpression = $"{BuilderFormulaExpression.TrimEnd()} {token} ";
            }
            else
            {
                BuilderFormulaExpression += token;
            }
        }
        ValidateBuilderFormula();
    }

    [RelayCommand]
    public void DeleteLastToken()
    {
        if (string.IsNullOrEmpty(BuilderFormulaExpression)) return;

        string trimmed = BuilderFormulaExpression.TrimEnd();
        if (trimmed.Length <= 1)
        {
            BuilderFormulaExpression = string.Empty;
        }
        else
        {
            BuilderFormulaExpression = trimmed.Substring(0, trimmed.Length - 1).TrimEnd();
        }
        ValidateBuilderFormula();
    }

    [RelayCommand]
    public void ClearBuilderFormula()
    {
        BuilderFormulaExpression = string.Empty;
        ValidateBuilderFormula();
    }

    [RelayCommand]
    public void ApplyFormulaBuilder()
    {
        if (!IsBuilderFormulaValid) return;

        FormulaName = BuilderFormulaName;
        FormulaExpression = BuilderFormulaExpression;

        if (SelectedDimension != null)
        {
            SelectedDimension.Config.FormulaName = FormulaName;
            SelectedDimension.Config.FormulaExpression = FormulaExpression;
            PopulateParametersList(SelectedDimension.Config);
        }

        IsFormulaBuilderOpen = false;
        StatusFeedback = $"Formula updated to '{FormulaExpression}'.";
    }

    [RelayCommand]
    public async Task ApplyFormulaAndOpenMapping()
    {
        ApplyFormulaBuilder();
        await OpenParameterMapping();
    }

    // -------------------------------------------------------------
    // PARAMETER MAPPING COMMANDS (Spin GCS Inspiration)
    // -------------------------------------------------------------
    [RelayCommand]
    public async Task OpenParameterMapping()
    {
        if (SelectedDimension == null) return;

        var cfg = SelectedDimension.Config;
        cfg.FormulaName = FormulaName;
        cfg.FormulaExpression = FormulaExpression;
        MappingHeaderTitle = $"Formula: {cfg.FormulaExpression}";

        // Extract parameters (A, B, C, etc.)
        var paramNames = FormulaEngine.ExtractParameters(cfg.FormulaExpression);
        if (paramNames.Count == 0)
        {
            paramNames.Add("A");
        }

        MappingParameters.Clear();
        foreach (var p in paramNames)
        {
            cfg.ParameterMappings.TryGetValue(p, out int chId);
            string mappedName = "None";
            string mappedDesc = "Unassigned";

            var channelOpt = ChannelOptions.FirstOrDefault(c => c.Id == chId);
            if (channelOpt != null && channelOpt.Id.HasValue)
            {
                mappedName = $"Probe {channelOpt.Id.Value:D2}";
                mappedDesc = channelOpt.DisplayName;
            }

            MappingParameters.Add(new ParameterMappingItemViewModel(p, chId > 0 ? chId : null, mappedName, mappedDesc));
        }

        if (MappingParameters.Count > 0)
        {
            SelectedMappingParameter = MappingParameters[0];
        }

        // Populate available physical probes / modules
        await RefreshAvailableProbesAsync();

        MappingStatusMessage = $"Select parameter and probe module, then click 'Add <<' to map.";
        IsParameterMappingOpen = true;
    }

    private async Task RefreshAvailableProbesAsync()
    {
        AvailableProbes.Clear();
        var devices = await _deviceService.GetDevicesAsync();
        foreach (var dev in devices)
        {
            var channels = await _deviceService.GetChannelsByDeviceIdAsync(dev.Id);
            foreach (var ch in channels.OrderBy(c => c.InputIndex))
            {
                string hwId = $"{dev.DriverId.ToUpperInvariant()}-{ch.Id:D4}";
                var probeItem = new ProbeModuleItemViewModel(ch.Id, ch.Name, hwId, "DP", "mm");

                // If acquisition engine is active, pull latest cached reading
                if (_acquisitionEngine != null)
                {
                    try
                    {
                        var reading = _acquisitionEngine.GetLatestReading(ch.Id);
                        probeItem.UpdateLiveValue(reading.ConvertedValue);
                    }
                    catch
                    {
                        // Default zero if not currently streaming
                    }
                }
                AvailableProbes.Add(probeItem);
            }
        }

        if (AvailableProbes.Count > 0)
        {
            SelectedProbe = AvailableProbes[0];
        }
    }

    [RelayCommand]
    public void AssignSelectedProbe()
    {
        if (SelectedMappingParameter == null)
        {
            MappingStatusMessage = "Please select a parameter on the left (e.g. A or B).";
            return;
        }

        if (SelectedProbe == null)
        {
            MappingStatusMessage = "Please select a probe module on the right.";
            return;
        }

        SelectedMappingParameter.MappedChannelId = SelectedProbe.ChannelId;
        SelectedMappingParameter.MappedName = $"Probe {SelectedProbe.ChannelId:D2}";
        SelectedMappingParameter.MappedDescription = $"{SelectedProbe.Name} [{SelectedProbe.HardwareId}]";

        MappingStatusMessage = $"Mapped Parameter '{SelectedMappingParameter.Parameter}' ➔ {SelectedMappingParameter.MappedName} ({SelectedProbe.Name}).";

        // Auto-advance to next unmapped parameter
        var nextUnmapped = MappingParameters.FirstOrDefault(p => p.MappedChannelId == null);
        if (nextUnmapped != null)
        {
            SelectedMappingParameter = nextUnmapped;
        }
    }

    [RelayCommand]
    public void RemoveSelectedMapping()
    {
        if (SelectedMappingParameter == null) return;

        string param = SelectedMappingParameter.Parameter;
        SelectedMappingParameter.MappedChannelId = null;
        SelectedMappingParameter.MappedName = "None";
        SelectedMappingParameter.MappedDescription = "Unassigned";

        MappingStatusMessage = $"Cleared mapping for Parameter '{param}'.";
    }

    [RelayCommand]
    public void AutoMapProbes()
    {
        if (AvailableProbes.Count == 0 || MappingParameters.Count == 0) return;

        for (int i = 0; i < MappingParameters.Count; i++)
        {
            if (i < AvailableProbes.Count)
            {
                var probe = AvailableProbes[i];
                var param = MappingParameters[i];
                param.MappedChannelId = probe.ChannelId;
                param.MappedName = $"Probe {probe.ChannelId:D2}";
                param.MappedDescription = $"{probe.Name} [{probe.HardwareId}]";
            }
        }

        MappingStatusMessage = $"Auto-mapped {Math.Min(MappingParameters.Count, AvailableProbes.Count)} parameters sequentially (A➔Probe 1, B➔Probe 2...).";
    }

    [RelayCommand]
    public void CloseParameterMapping()
    {
        if (SelectedDimension != null)
        {
            SelectedDimension.Config.ParameterMappings.Clear();
            foreach (var item in MappingParameters)
            {
                if (item.MappedChannelId.HasValue)
                {
                    SelectedDimension.Config.ParameterMappings[item.Parameter] = item.MappedChannelId.Value;
                }
            }

            // Sync quick-view parameters list
            PopulateParametersList(SelectedDimension.Config);
        }

        IsParameterMappingOpen = false;
        StatusFeedback = "Parameter mappings successfully applied to dimension.";
    }

    // -------------------------------------------------------------
    // COLOR PICKER COMMANDS (Custom Color Customization)
    // -------------------------------------------------------------
    [RelayCommand]
    public void OpenColorPicker(string target)
    {
        ColorPickerTarget = target;
        switch (target)
        {
            case "Colour":
                ColorPickerTitle = "Customise Dimension Colour";
                SelectedColorHex = Colour;
                break;
            case "WarningColour":
                ColorPickerTitle = "Customise Warning Limit Colour";
                SelectedColorHex = WarningColour;
                break;
            case "FailColour":
                ColorPickerTitle = "Customise Fail Limit Colour";
                SelectedColorHex = FailColour;
                break;
            case "PeakPlusColour":
                ColorPickerTitle = "Customise Peak+ Colour";
                SelectedColorHex = PeakPlusColour;
                break;
            case "PeakMinusColour":
                ColorPickerTitle = "Customise Peak- Colour";
                SelectedColorHex = PeakMinusColour;
                break;
            default:
                ColorPickerTitle = "Select Colour";
                SelectedColorHex = "#2E7D32";
                break;
        }

        IsColorPickerOpen = true;
    }

    [RelayCommand]
    public void SelectPaletteColor(string hex)
    {
        if (!string.IsNullOrWhiteSpace(hex))
        {
            SelectedColorHex = hex;
        }
    }

    [RelayCommand]
    public void ApplyColorPicker()
    {
        if (string.IsNullOrWhiteSpace(SelectedColorHex))
        {
            SelectedColorHex = "#2E7D32";
        }

        // Normalize hex string
        string hex = SelectedColorHex.Trim();
        if (!hex.StartsWith('#')) hex = "#" + hex;

        switch (ColorPickerTarget)
        {
            case "Colour":
                Colour = hex;
                if (SelectedDimension != null) SelectedDimension.Config.Colour = hex;
                StatusFeedback = $"Dimension Colour updated to {hex}.";
                break;
            case "WarningColour":
                WarningColour = hex;
                if (SelectedDimension != null) SelectedDimension.Config.WarningColour = hex;
                StatusFeedback = $"Warning Limit Colour updated to {hex}.";
                break;
            case "FailColour":
                FailColour = hex;
                if (SelectedDimension != null) SelectedDimension.Config.FailColour = hex;
                StatusFeedback = $"Fail Limit Colour updated to {hex}.";
                break;
            case "PeakPlusColour":
                PeakPlusColour = hex;
                if (SelectedDimension != null) SelectedDimension.Config.PeakPlusColour = hex;
                StatusFeedback = $"Peak+ Colour updated to {hex}.";
                break;
            case "PeakMinusColour":
                PeakMinusColour = hex;
                if (SelectedDimension != null) SelectedDimension.Config.PeakMinusColour = hex;
                StatusFeedback = $"Peak- Colour updated to {hex}.";
                break;
        }

        IsColorPickerOpen = false;
    }

    [RelayCommand]
    public void CloseColorPicker()
    {
        IsColorPickerOpen = false;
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
        string paramLetter = ((char)('A' + Math.Clamp(newIdx - 1, 0, 7))).ToString();
        int channelId = Math.Clamp(newIdx, 1, 8);
        var cfg = new DimensionConfig
        {
            Index = newIdx,
            Name = name,
            DimensionType = "Readout",
            FormulaName = "None",
            FormulaExpression = paramLetter,
            ParameterMappings = new Dictionary<string, int> { [paramLetter] = channelId }
        };
        var row = new DimensionRowViewModel(newIdx, name, "Readout", cfg);
        DimensionsList.Add(row);
        SelectedDimension = row;
        StatusFeedback = $"Added '{name}' ({paramLetter} → Probe {channelId:D2}).";
    }

    [RelayCommand]
    public void AddLogic()
    {
        int newIdx = DimensionsList.Count + 1;
        string name = $"Dimension {newIdx}";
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

        ReindexDimensions();

        int userId = _sessionService.CurrentUser?.Id ?? 1;

        try
        {
            var existingPart = await _partService.GetPartWithCharacteristicsAsync(CurrentPartId.Value);
            var activeExisting = existingPart?.Characteristics?
                .Where(c => !c.IsDeleted)
                .ToList() ?? [];
            var existingIds = activeExisting
                .Select(c => c.Id)
                .ToHashSet();

            // Persist current dimensions first so a validation failure never wipes existing DB rows
            var savedIds = new HashSet<int>();
            foreach (var dim in DimensionsList)
            {
                // Clear stale CharacteristicId if that row no longer exists in DB
                if (dim.CharacteristicId > 0 && !existingIds.Contains(dim.CharacteristicId))
                {
                    dim.CharacteristicId = 0;
                }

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
                    Id = dim.CharacteristicId,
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

                var saved = await _partService.SaveCharacteristicAsync(ch, userId, allowSharedChannel: true);
                dim.CharacteristicId = saved.Id;
                savedIds.Add(saved.Id);
            }

            // Soft-delete any characteristics removed in the editor after new/updated rows are saved
            foreach (var oldChar in activeExisting)
            {
                if (!savedIds.Contains(oldChar.Id))
                {
                    await _partService.DeleteCharacteristicAsync(oldChar.Id, userId);
                }
            }

            HasSavedChanges = true;
            StatusFeedback = $"Successfully saved {DimensionsList.Count} dimensions to Part Program.";
        }
        catch (Exception ex)
        {
            StatusFeedback = $"Error saving dimensions: {ex.Message}";
        }
    }
}
