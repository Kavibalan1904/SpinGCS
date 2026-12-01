namespace SpinGCS.Application.Reports;

public record BatchReportSummary(
    int BatchId,
    string PartName,
    string DrawingRef,
    string Revision,
    string Lot,
    string Shift,
    string OperatorName,
    DateTime StartUtc,
    DateTime? EndUtc,
    int TotalMeasurements,
    int OkCount,
    int WarningCount,
    int RejectCount,
    IReadOnlyList<CharacteristicReportData> Characteristics,
    string ScannerId = "");

public record CharacteristicReportData(
    int CharacteristicId,
    string Name,
    string ChannelName,
    decimal Nominal,
    decimal Usl,
    decimal Lsl,
    int ReadingCount,
    double Mean,
    double StdDev,
    double Range,
    double? Cp,
    double? Cpk,
    int OkCount,
    int WarningCount,
    int RejectCount);

public interface IReportService
{
    Task<BatchReportSummary> GetBatchSummaryAsync(int batchId, CancellationToken ct = default);
    Task<byte[]> GenerateBatchPdfReportAsync(int batchId, CancellationToken ct = default);
    Task<string> ExportBatchCsvAsync(int batchId, CancellationToken ct = default);
    Task<string> ExportMeasurementsCsvAsync(int characteristicId, int? batchId = null, CancellationToken ct = default);
}
