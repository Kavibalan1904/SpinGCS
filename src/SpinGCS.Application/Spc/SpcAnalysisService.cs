using Microsoft.Extensions.Logging;
using SpinGCS.Application.Common.Interfaces;
using SpinGCS.Domain.Entities;
using SpinGCS.Spc;

namespace SpinGCS.Application.Spc;

public class SpcAnalysisService : ISpcAnalysisService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<SpcAnalysisService> _logger;

    public SpcAnalysisService(IUnitOfWork unitOfWork, ILogger<SpcAnalysisService> logger)
    {
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<IReadOnlyList<Domain.Entities.Measurement>> GetCharacteristicHistoryAsync(
        int characteristicId,
        int limit = 200,
        CancellationToken ct = default)
    {
        return await _unitOfWork.Measurements.GetByCharacteristicIdAsync(characteristicId, limit, ct);
    }

    public async Task<SpcAnalysisResult> AnalyzeCharacteristicAsync(
        int characteristicId,
        int? batchId = null,
        int limit = 200,
        CancellationToken ct = default)
    {
        var characteristic = await _unitOfWork.Characteristics.GetByIdAsync(characteristicId, ct)
            ?? throw new KeyNotFoundException($"Characteristic {characteristicId} not found.");

        IReadOnlyList<Domain.Entities.Measurement> measurements;
        if (batchId.HasValue)
        {
            var batchMeasurements = await _unitOfWork.Measurements.GetByBatchIdAsync(batchId.Value, ct);
            measurements = batchMeasurements.Where(m => m.CharacteristicId == characteristicId).ToList();
        }
        else
        {
            measurements = await _unitOfWork.Measurements.GetByCharacteristicIdAsync(characteristicId, limit, ct);
        }

        // Order chronologically for SPC evaluation
        var chronological = measurements.OrderBy(m => m.TimestampUtc).ToList();
        var doubleValues = chronological.Select(m => (double)m.Value).ToList();

        double usl = (double)characteristic.Usl;
        double lsl = (double)characteristic.Lsl;
        double nominal = (double)characteristic.Nominal;
        int subgroupSize = characteristic.SubgroupSize;

        bool isSubgrouped = subgroupSize > 1;
        XBarRChartData? xBarRChart = null;
        IMrChartData? iMrChart = null;
        var allViolations = new List<RunRuleViolation>();

        if (isSubgrouped)
        {
            // Group by SubgroupNo
            var grouped = chronological
                .GroupBy(m => m.SubgroupNo)
                .Select(g => (IReadOnlyList<double>)g.Select(m => (double)m.Value).ToList())
                .Where(g => g.Count == subgroupSize)
                .ToList();

            if (grouped.Count > 0)
            {
                xBarRChart = SpcEngine.ComputeXBarRChart(grouped);
                allViolations.AddRange(xBarRChart.Violations);
            }
            else
            {
                // Fallback to I-MR if not enough complete subgroups
                iMrChart = SpcEngine.ComputeIMrChart(doubleValues);
                allViolations.AddRange(iMrChart.Violations);
            }
        }
        else
        {
            // n = 1: I-MR Chart
            iMrChart = SpcEngine.ComputeIMrChart(doubleValues);
            allViolations.AddRange(iMrChart.Violations);
        }

        // Capability calculation
        var capability = SpcEngine.ComputeCapability(
            doubleValues, usl, lsl, nominal, isSubgrouped ? subgroupSize : 1, binCount: 10);

        bool isInControl = allViolations.Count == 0;

        _logger.LogInformation("SPC analysis computed for '{CharName}': {Count} measurements, Cp={Cp:F2}, Cpk={Cpk:F2}, Violations={ViolationsCount}.",
            characteristic.Name, doubleValues.Count, capability.Cp, capability.Cpk, allViolations.Count);

        return new SpcAnalysisResult(
            characteristicId,
            characteristic.Name,
            doubleValues.Count,
            isSubgrouped,
            xBarRChart,
            iMrChart,
            capability,
            allViolations,
            isInControl);
    }
}
