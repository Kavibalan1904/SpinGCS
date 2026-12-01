using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;

namespace SpinGCS.Application.Measurements;

public record CapturedCharacteristicReading(
    int CharacteristicId,
    string CharacteristicName,
    int ChannelId,
    decimal Value,
    MeasurementStatus Status,
    DateTime TimestampUtc,
    int CalibrationId);

public record SubgroupCaptureResult(
    int SubgroupNo,
    int BatchId,
    IReadOnlyList<CapturedCharacteristicReading> Readings,
    double XBar,
    double Range,
    DateTime TimestampUtc,
    long LatencySpreadMicroseconds);

public interface IMeasurementService
{
    Task<Batch?> GetActiveBatchAsync(CancellationToken ct = default);
    Task<Batch> StartBatchAsync(int partId, string lot, string shift, int userId, string scannerId = "", CancellationToken ct = default);
    Task<Batch> EndBatchAsync(int batchId, int userId, CancellationToken ct = default);

    /// <summary>
    /// Captures a synchronized snapshot across all characteristics belonging to the active part,
    /// evaluating tolerances, storing measurements in the database with their respective calibration IDs,
    /// and computing subgroup statistics (X-bar, Range).
    /// </summary>
    Task<SubgroupCaptureResult> CaptureSubgroupAsync(
        int batchId,
        int subgroupNo,
        CancellationToken ct = default);

    /// <summary>
    /// Gets all measurements for a batch.
    /// </summary>
    Task<IReadOnlyList<Domain.Entities.Measurement>> GetBatchMeasurementsAsync(int batchId, CancellationToken ct = default);
}
