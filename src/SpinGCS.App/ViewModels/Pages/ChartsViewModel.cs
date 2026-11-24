using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.Application.Parts;
using SpinGCS.Application.Spc;
using SpinGCS.Domain.Entities;
using SpinGCS.Spc;

namespace SpinGCS.App.ViewModels.Pages;

public partial class ChartsViewModel : ViewModelBase
{
    private readonly ISpcAnalysisService _spcService;
    private readonly IPartService _partService;

    public override string Title => "Statistical Process Control (SPC) Charts & Capability";

    // Parts & Characteristics
    public ObservableCollection<Part> AvailableParts { get; } = [];
    public ObservableCollection<Characteristic> AvailableCharacteristics { get; } = [];

    [ObservableProperty]
    private Part? _selectedPart;

    [ObservableProperty]
    private Characteristic? _selectedCharacteristic;

    // Analysis Metrics Display
    [ObservableProperty]
    private string _chartType = "X̄-R Chart";

    [ObservableProperty]
    private string _controlStatusText = "IN CONTROL";

    [ObservableProperty]
    private string _controlStatusColor = "BrushStatusOk";

    [ObservableProperty]
    private int _sampleCount;

    [ObservableProperty]
    private double _cp;

    [ObservableProperty]
    private double _cpk;

    [ObservableProperty]
    private double _pp;

    [ObservableProperty]
    private double _ppk;

    [ObservableProperty]
    private double _mean;

    [ObservableProperty]
    private double _stdDevWithin;

    [ObservableProperty]
    private double _stdDevOverall;

    [ObservableProperty]
    private double _ucl;

    [ObservableProperty]
    private double _lcl;

    [ObservableProperty]
    private double _centerLine;

    // Run Rule Violations Table
    public ObservableCollection<RunRuleViolationItem> ViolationsList { get; } = [];

    // Latest Analysis Result
    public SpcAnalysisResult? CurrentAnalysis { get; private set; }

    public event Action? ChartDataUpdated;

    public ChartsViewModel(ISpcAnalysisService spcService, IPartService partService)
    {
        _spcService = spcService;
        _partService = partService;

        _ = LoadInitialDataAsync();
    }

    [RelayCommand]
    public async Task LoadInitialDataAsync()
    {
        try
        {
            var parts = await _partService.GetAllPartsAsync(activeOnly: true);
            AvailableParts.Clear();
            foreach (var p in parts)
            {
                AvailableParts.Add(p);
            }

            if (SelectedPart == null && AvailableParts.Count > 0)
            {
                SelectedPart = AvailableParts[0];
            }
        }
        catch (Exception ex)
        {
            ControlStatusText = $"Error: {ex.Message}";
        }
    }

    partial void OnSelectedPartChanged(Part? value)
    {
        _ = LoadCharacteristicsAsync(value);
    }

    private async Task LoadCharacteristicsAsync(Part? part)
    {
        AvailableCharacteristics.Clear();
        if (part == null) return;

        var fullPart = await _partService.GetPartWithCharacteristicsAsync(part.Id);
        if (fullPart?.Characteristics != null)
        {
            foreach (var c in fullPart.Characteristics)
            {
                AvailableCharacteristics.Add(c);
            }

            if (AvailableCharacteristics.Count > 0)
            {
                SelectedCharacteristic = AvailableCharacteristics[0];
            }
        }
    }

    partial void OnSelectedCharacteristicChanged(Characteristic? value)
    {
        if (value != null)
        {
            _ = RefreshAnalysisAsync();
        }
    }

    [RelayCommand]
    public async Task RefreshAnalysisAsync()
    {
        if (SelectedCharacteristic == null) return;

        try
        {
            var result = await _spcService.AnalyzeCharacteristicAsync(SelectedCharacteristic.Id, limit: 300);
            CurrentAnalysis = result;

            SampleCount = result.TotalMeasurements;
            Cp = result.Capability.Cp;
            Cpk = result.Capability.Cpk;
            Pp = result.Capability.Pp;
            Ppk = result.Capability.Ppk;
            Mean = result.Capability.Mean;
            StdDevWithin = result.Capability.StdDevWithin;
            StdDevOverall = result.Capability.StdDevOverall;

            if (result.IsSubgrouped && result.XBarRChart != null)
            {
                ChartType = $"X̄-R Chart (Subgroup n={SelectedCharacteristic.SubgroupSize})";
                Ucl = result.XBarRChart.XBarUcl;
                Lcl = result.XBarRChart.XBarLcl;
                CenterLine = result.XBarRChart.XDoubleBar;
            }
            else if (result.IMrChart != null)
            {
                ChartType = "I-MR Chart (Individual Readings n=1)";
                Ucl = result.IMrChart.IndividualUcl;
                Lcl = result.IMrChart.IndividualLcl;
                CenterLine = result.IMrChart.Mean;
            }

            // Violations
            ViolationsList.Clear();
            foreach (var v in result.AllViolations)
            {
                ViolationsList.Add(new RunRuleViolationItem(v));
            }

            if (result.IsInControl)
            {
                ControlStatusText = "PROCESS IN CONTROL";
                ControlStatusColor = "BrushStatusOk";
            }
            else
            {
                ControlStatusText = $"{result.AllViolations.Count} OUT-OF-CONTROL VIOLATIONS DETECTED";
                ControlStatusColor = "BrushStatusReject";
            }

            ChartDataUpdated?.Invoke();
        }
        catch (Exception ex)
        {
            ControlStatusText = $"Analysis error: {ex.Message}";
        }
    }
}

public class RunRuleViolationItem
{
    public string RuleName { get; }
    public int PointIndex { get; }
    public string ValueText { get; }
    public string Description { get; }

    public RunRuleViolationItem(RunRuleViolation v)
    {
        RuleName = v.Rule.ToString().Replace("Rule", "Rule ", StringComparison.Ordinal);
        PointIndex = v.PointIndex;
        ValueText = v.Value.ToString("F4", CultureInfo.InvariantCulture);
        Description = v.Description;
    }
}
