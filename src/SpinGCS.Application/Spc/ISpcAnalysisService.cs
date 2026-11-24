using SpinGCS.Domain.Entities;
using SpinGCS.Spc;

namespace SpinGCS.Application.Spc;

public record SpcAnalysisResult(
    int CharacteristicId,
    string CharacteristicName,
    int TotalMeasurements,
    bool IsSubgrouped,
    XBarRChartData? XBarRChart,
    IMrChartData? IMrChart,
    CapabilityMetrics Capability,
    IReadOnlyList<RunRuleViolation> AllViolations,
    bool IsInControl);

public interface ISpcAnalysisService
{
    Task<SpcAnalysisResult> AnalyzeCharacteristicAsync(
        int characteristicId,
        int? batchId = null,
        int limit = 200,
        CancellationToken ct = default);

    Task<IReadOnlyList<Measurement>> GetCharacteristicHistoryAsync(
        int characteristicId,
        int limit = 200,
        CancellationToken ct = default);
}
