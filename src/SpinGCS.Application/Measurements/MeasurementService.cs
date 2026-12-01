using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SpinGCS.Application.Acquisition;
using SpinGCS.Application.Calibrations;
using SpinGCS.Application.Common.Interfaces;
using SpinGCS.Application.Parts;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;

namespace SpinGCS.Application.Measurements;

public class MeasurementService : IMeasurementService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAcquisitionEngine _acquisitionEngine;
    private readonly IPartService _partService;
    private readonly ICalibrationService _calibrationService;
    private readonly ILogger<MeasurementService> _logger;

    public MeasurementService(
        IUnitOfWork unitOfWork,
        IAcquisitionEngine acquisitionEngine,
        IPartService partService,
        ICalibrationService calibrationService,
        ILogger<MeasurementService> logger)
    {
        _unitOfWork = unitOfWork;
        _acquisitionEngine = acquisitionEngine;
        _partService = partService;
        _calibrationService = calibrationService;
        _logger = logger;
    }

    public async Task<Batch?> GetActiveBatchAsync(CancellationToken ct = default)
    {
        return await _unitOfWork.Batches.GetActiveBatchAsync(ct);
    }

    public async Task<Batch> StartBatchAsync(int partId, string lot, string shift, int userId, string scannerId = "", CancellationToken ct = default)
    {
        var existing = await _unitOfWork.Batches.GetActiveBatchAsync(ct);
        if (existing != null)
        {
            await EndBatchAsync(existing.Id, userId, ct);
        }

        var part = await _unitOfWork.Parts.GetByIdAsync(partId, ct)
            ?? throw new KeyNotFoundException($"Part {partId} not found.");

        var batch = new Batch
        {
            PartId = partId,
            Lot = string.IsNullOrWhiteSpace(lot) ? "LOT-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmm", System.Globalization.CultureInfo.InvariantCulture) : lot.Trim(),
            Shift = string.IsNullOrWhiteSpace(shift) ? "Shift 1" : shift.Trim(),
            ScannerId = scannerId?.Trim() ?? string.Empty,
            UserId = userId,
            StartUtc = DateTime.UtcNow,
            CreatedAtUtc = DateTime.UtcNow
        };

        var saved = await _unitOfWork.Batches.AddAsync(batch, ct);

        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = "BATCH_STARTED",
            EntityType = "Batch",
            EntityId = saved.Id,
            BeforeJson = null,
            AfterJson = JsonSerializer.Serialize(new
            {
                saved.Id,
                saved.PartId,
                saved.Lot,
                saved.Shift,
                saved.ScannerId,
                saved.StartUtc
            })
        };
        await _unitOfWork.Audit.LogAsync(audit, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Started batch {BatchId} for Part {PartId} (Lot: {Lot}, Shift: {Shift}) by user {UserId}.",
            saved.Id, partId, saved.Lot, saved.Shift, userId);

        return saved;
    }

    public async Task<Batch> EndBatchAsync(int batchId, int userId, CancellationToken ct = default)
    {
        var batch = await _unitOfWork.Batches.GetByIdAsync(batchId, ct)
            ?? throw new KeyNotFoundException($"Batch {batchId} not found.");

        batch.EndUtc = DateTime.UtcNow;
        batch.UpdatedAtUtc = DateTime.UtcNow;

        await _unitOfWork.Batches.UpdateAsync(batch, ct);

        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = "BATCH_ENDED",
            EntityType = "Batch",
            EntityId = batchId,
            BeforeJson = JsonSerializer.Serialize(new { batch.Id, batch.PartId, batch.Lot, batch.StartUtc }),
            AfterJson = JsonSerializer.Serialize(new { batch.Id, batch.PartId, batch.Lot, batch.StartUtc, batch.EndUtc })
        };
        await _unitOfWork.Audit.LogAsync(audit, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Ended batch {BatchId} at {EndUtc:u} by user {UserId}.", batchId, batch.EndUtc, userId);
        return batch;
    }

    public async Task<SubgroupCaptureResult> CaptureSubgroupAsync(
        int batchId,
        int subgroupNo,
        CancellationToken ct = default)
    {
        var batch = await _unitOfWork.Batches.GetByIdAsync(batchId, ct)
            ?? throw new KeyNotFoundException($"Batch {batchId} not found.");

        var part = await _unitOfWork.Parts.GetWithCharacteristicsAsync(batch.PartId, ct)
            ?? throw new KeyNotFoundException($"Part {batch.PartId} not found.");

        if (part.Characteristics.Count == 0)
        {
            throw new InvalidOperationException($"Part {part.Name} has no characteristics configured for measurement.");
        }

        var sw = Stopwatch.StartNew();
        var capturedReadings = new List<CapturedCharacteristicReading>();
        var measurementsToPersist = new List<Domain.Entities.Measurement>();
        var nowUtc = DateTime.UtcNow;

        // Perform synchronized channel snapshot
        foreach (var ch in part.Characteristics)
        {
            // Verify calibration validity
            var activeCal = await _unitOfWork.Calibrations.GetActiveByChannelIdAsync(ch.ChannelId, ct);
            if (activeCal == null)
            {
                throw new InvalidOperationException($"Channel {ch.ChannelId} on characteristic '{ch.Name}' has no active calibration.");
            }

            var dueStatus = _calibrationService.CheckDueDate(activeCal.ExpiresUtc);
            if (dueStatus.IsExpired)
            {
                // Check if supervisor override was logged
                var recentAudits = await _unitOfWork.Audit.GetRecentAsync(50, ct);
                bool hasOverride = recentAudits.Any(a => a.Action == "CALIBRATION_EXPIRY_OVERRIDE" && a.EntityId == ch.ChannelId);
                if (!hasOverride)
                {
                    throw new InvalidOperationException(
                        $"Measurement blocked: Calibration for Channel {ch.ChannelId} expired on {activeCal.ExpiresUtc:yyyy-MM-dd}. Supervisor override required.");
                }
            }

            var live = _acquisitionEngine.GetLatestReading(ch.ChannelId);
            decimal displayVal = live.DisplayValue;

            var status = _partService.EvaluateStatus(displayVal, ch.Nominal, ch.Usl, ch.Lsl, ch.WarningPercent);

            capturedReadings.Add(new CapturedCharacteristicReading(
                ch.Id, ch.Name, ch.ChannelId, displayVal, status, live.TimestampUtc, activeCal.Id));

            measurementsToPersist.Add(new Domain.Entities.Measurement
            {
                BatchId = batchId,
                CharacteristicId = ch.Id,
                Value = displayVal,
                Status = status,
                TimestampUtc = nowUtc,
                SubgroupNo = subgroupNo,
                CalibrationId = activeCal.Id,
                CreatedAtUtc = nowUtc
            });
        }

        sw.Stop();
        long spreadMicroseconds = (long)(sw.Elapsed.TotalMilliseconds * 1000.0);

        await _unitOfWork.Measurements.AddRangeAsync(measurementsToPersist, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        // Compute subgroup statistics (X-bar and Range) across captured readings
        double xBar = 0.0;
        double range = 0.0;
        if (capturedReadings.Count > 0)
        {
            var doubleValues = capturedReadings.Select(r => (double)r.Value).ToList();
            xBar = doubleValues.Average();
            range = doubleValues.Max() - doubleValues.Min();
        }

        _logger.LogInformation("Captured subgroup {SubgroupNo} for Batch {BatchId} ({Count} characteristics, XBar={XBar:F4}, R={Range:F4}, Spread={Spread}us).",
            subgroupNo, batchId, capturedReadings.Count, xBar, range, spreadMicroseconds);

        return new SubgroupCaptureResult(
            subgroupNo, batchId, capturedReadings, xBar, range, nowUtc, spreadMicroseconds);
    }

    public async Task<IReadOnlyList<Domain.Entities.Measurement>> GetBatchMeasurementsAsync(int batchId, CancellationToken ct = default)
    {
        return await _unitOfWork.Measurements.GetByBatchIdAsync(batchId, ct);
    }
}
