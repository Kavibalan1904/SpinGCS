using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SpinGCS.Application.Parts;
using SpinGCS.Application.Spc;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Infrastructure.Persistence;
using SpinGCS.Spc;

namespace SpinGCS.App.ViewModels.Pages;

public partial class ChartsViewModel : ViewModelBase
{
    private readonly ISpcAnalysisService _spcService;
    private readonly IPartService _partService;
    private readonly IServiceScopeFactory _scopeFactory;

    public override string Title => "Statistical Process Control (SPC) Charts & Capability";

    // Parts & Characteristics
    public ObservableCollection<Part> AvailableParts { get; } = [];
    public ObservableCollection<Characteristic> AvailableCharacteristics { get; } = [];

    [ObservableProperty]
    private Part? _selectedPart;

    [ObservableProperty]
    private Characteristic? _selectedCharacteristic;

    // Active Chart Tab View: "All", "XBar", "Range", "Histogram"
    [ObservableProperty]
    private string _activeChartTab = "All";

    [ObservableProperty]
    private bool _isAllTab = true;

    [ObservableProperty]
    private bool _isXBarTab;

    [ObservableProperty]
    private bool _isRangeTab;

    [ObservableProperty]
    private bool _isHistogramTab;

    // SPC Chart Data Models
    [ObservableProperty]
    private XBarRChartData? _xBarData;

    [ObservableProperty]
    private IMrChartData? _iMrData;

    [ObservableProperty]
    private CapabilityMetrics? _capability;

    [ObservableProperty]
    private double _nominalValue;

    [ObservableProperty]
    private double _uslValue;

    [ObservableProperty]
    private double _lslValue;

    [ObservableProperty]
    private double _rBar;

    [ObservableProperty]
    private double _rUcl;

    [ObservableProperty]
    private double _rLcl;

    // Analysis Metrics Display
    [ObservableProperty]
    private string _chartType = "X̄-R Chart";

    [ObservableProperty]
    private string _controlStatusText = "IN CONTROL";

    [ObservableProperty]
    private string _controlStatusColor = "BrushStatusOk";

    private static readonly SolidColorBrush StatusOkBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(46, 125, 50)));
    private static readonly SolidColorBrush StatusAlertBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(211, 47, 47)));
    private static readonly SolidColorBrush StatusNeutralBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(117, 117, 117)));

    private static SolidColorBrush FreezeBrush(SolidColorBrush b) { b.Freeze(); return b; }

    [ObservableProperty]
    private Brush _controlStatusBrush = StatusOkBrush;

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

    public ChartsViewModel(
        ISpcAnalysisService spcService,
        IPartService partService,
        IServiceScopeFactory scopeFactory)
    {
        _spcService = spcService;
        _partService = partService;
        _scopeFactory = scopeFactory;

        _ = LoadInitialDataAsync();
    }

    [RelayCommand]
    public void SetChartTab(string tab)
    {
        ActiveChartTab = tab;
        IsAllTab = tab == "All";
        IsXBarTab = tab == "XBar";
        IsRangeTab = tab == "Range";
        IsHistogramTab = tab == "Histogram";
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

            XBarData = result.XBarRChart;
            IMrData = result.IMrChart;
            Capability = result.Capability;
            NominalValue = (double)SelectedCharacteristic.Nominal;
            UslValue = (double)SelectedCharacteristic.Usl;
            LslValue = (double)SelectedCharacteristic.Lsl;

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
                RBar = result.XBarRChart.RBar;
                RUcl = result.XBarRChart.RUcl;
                RLcl = result.XBarRChart.RLcl;
            }
            else if (result.IMrChart != null)
            {
                ChartType = "I-MR Chart (Individual Readings n=1)";
                Ucl = result.IMrChart.IndividualUcl;
                Lcl = result.IMrChart.IndividualLcl;
                CenterLine = result.IMrChart.Mean;
                RBar = result.IMrChart.MrBar;
                RUcl = result.IMrChart.MrUcl;
                RLcl = result.IMrChart.MrLcl;
            }

            // Violations
            ViolationsList.Clear();
            foreach (var v in result.AllViolations)
            {
                ViolationsList.Add(new RunRuleViolationItem(v));
            }

            if (result.TotalMeasurements == 0)
            {
                ControlStatusText = "NO DATA";
                ControlStatusColor = "BrushTextSecondary";
                ControlStatusBrush = StatusNeutralBrush;
            }
            else if (result.IsInControl)
            {
                ControlStatusText = "PROCESS IN CONTROL";
                ControlStatusColor = "BrushStatusOk";
                ControlStatusBrush = StatusOkBrush;
            }
            else
            {
                ControlStatusText = $"{result.AllViolations.Count} OUT-OF-CONTROL VIOLATIONS DETECTED";
                ControlStatusColor = "BrushStatusReject";
                ControlStatusBrush = StatusAlertBrush;
            }

            ChartDataUpdated?.Invoke();
        }
        catch (Exception ex)
        {
            ControlStatusText = $"Analysis error: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task GenerateDemoSubgroupsAsync()
    {
        if (SelectedPart == null || SelectedCharacteristic == null) return;

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<SpinGcsDbContext>();

            var batch = new Batch
            {
                PartId = SelectedPart.Id,
                Lot = $"SPC-RUN-{DateTime.UtcNow:MMdd-HHmm}",
                Shift = "Shift 1",
                UserId = 1,
                StartUtc = DateTime.UtcNow
            };
            await db.Batches.AddAsync(batch);
            await db.SaveChangesAsync();

            int n = SelectedCharacteristic.SubgroupSize > 0 ? SelectedCharacteristic.SubgroupSize : 5;
            double nom = (double)SelectedCharacteristic.Nominal;
            double upperTol = (double)SelectedCharacteristic.Usl - nom;
            if (upperTol <= 0) upperTol = 0.0200;
            double sigma = upperTol / 3.8; // Cpk around 1.25 - 1.35

            var rnd = new Random();
            var measurements = new List<Measurement>();

            for (int sub = 1; sub <= 25; sub++)
            {
                // Subtle subgroup mean drift
                double subCenter = nom + (rnd.NextDouble() * 2.0 - 1.0) * (sigma * 0.35);

                for (int item = 0; item < n; item++)
                {
                    // Box-Muller transform for true Gaussian bell curve
                    double u1 = Math.Max(1e-9, rnd.NextDouble());
                    double u2 = rnd.NextDouble();
                    double z = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
                    double val = subCenter + (z * sigma);

                    measurements.Add(new Measurement
                    {
                        BatchId = batch.Id,
                        CharacteristicId = SelectedCharacteristic.Id,
                        Value = Math.Round((decimal)val, 4),
                        Status = MeasurementStatus.Ok,
                        TimestampUtc = DateTime.UtcNow.AddMinutes(-125 + (sub * 5) + item),
                        SubgroupNo = sub,
                        CalibrationId = 1
                    });
                }
            }

            await db.Measurements.AddRangeAsync(measurements);
            await db.SaveChangesAsync();

            ControlStatusText = $"Generated 25 subgroups ({measurements.Count} samples) in lot '{batch.Lot}'.";
            await RefreshAnalysisAsync();
        }
        catch (Exception ex)
        {
            ControlStatusText = $"Demo data error: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task ClearChartDataAsync()
    {
        if (SelectedPart == null) return;

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<SpinGcsDbContext>();

            int deletedCount = 0;
            if (SelectedCharacteristic != null)
            {
                var ms = await db.Measurements
                    .Where(m => m.CharacteristicId == SelectedCharacteristic.Id)
                    .ToListAsync();
                deletedCount = ms.Count;
                if (ms.Count > 0)
                {
                    db.Measurements.RemoveRange(ms);
                    await db.SaveChangesAsync();
                }
            }
            else
            {
                var charIds = SelectedPart.Characteristics?.Select(c => c.Id).ToList() ?? new List<int>();
                var ms = await db.Measurements
                    .Where(m => charIds.Contains(m.CharacteristicId))
                    .ToListAsync();
                deletedCount = ms.Count;
                if (ms.Count > 0)
                {
                    db.Measurements.RemoveRange(ms);
                    await db.SaveChangesAsync();
                }
            }

            // Reset chart view models to empty state
            XBarData = null;
            IMrData = null;
            Capability = null;
            SampleCount = 0;
            Cp = 0;
            Cpk = 0;
            Pp = 0;
            Ppk = 0;
            Mean = 0;
            Ucl = 0;
            Lcl = 0;
            CenterLine = 0;
            RBar = 0;
            RUcl = 0;
            RLcl = 0;
            ViolationsList.Clear();

            ControlStatusText = $"CLEARED ({deletedCount} SAMPLES REMOVED)";
            ControlStatusColor = "BrushTextSecondary";
            ControlStatusBrush = StatusNeutralBrush;

            ChartDataUpdated?.Invoke();
        }
        catch (Exception ex)
        {
            ControlStatusText = $"Clear error: {ex.Message}";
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
