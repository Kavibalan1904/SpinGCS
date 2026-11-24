using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SpinGCS.Application.Common.Interfaces;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;

namespace SpinGCS.Application.Calibrations;

public class CalibrationService : ICalibrationService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<CalibrationService> _logger;

    public CalibrationService(IUnitOfWork unitOfWork, ILogger<CalibrationService> logger)
    {
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public CalibrationResult ComputeTwoPoint(
        double lowRaw,
        double lowTrue,
        double highRaw,
        double highTrue,
        double nominalSensitivity = 1.0,
        double maxDeviationPercent = 10.0)
    {
        double deltaRaw = highRaw - lowRaw;
        double deltaTrue = highTrue - lowTrue;

        if (Math.Abs(deltaRaw) < 1e-12)
        {
            return new CalibrationResult(
                Success: false,
                Gain: 1.0,
                Offset: 0.0,
                LinearityTableJson: null,
                ErrorMessage: "Low and High raw readings are identical. Cannot compute gain.",
                SensitivityDeviationPercent: 100.0);
        }

        if (Math.Abs(deltaTrue) < 1e-12)
        {
            return new CalibrationResult(
                Success: false,
                Gain: 1.0,
                Offset: 0.0,
                LinearityTableJson: null,
                ErrorMessage: "Low and High master true values are identical. Cannot compute gain.",
                SensitivityDeviationPercent: 100.0);
        }

        // Gain = (t2 - t1) / (r2 - r1)
        double gain = deltaTrue / deltaRaw;

        // Offset = r1 - (t1 / Gain)
        double offset = lowRaw - (lowTrue / gain);

        // Sensitivity deviation check
        double deviationPercent = 0.0;
        if (Math.Abs(nominalSensitivity) > 1e-12)
        {
            deviationPercent = Math.Abs((gain - nominalSensitivity) / nominalSensitivity) * 100.0;
        }

        if (deviationPercent > maxDeviationPercent)
        {
            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "Computed gain {0:F6} deviates by {1:F2}% from nominal sensitivity {2:F6} (allowed max: {3:F2}%).",
                gain, deviationPercent, nominalSensitivity, maxDeviationPercent);

            _logger.LogWarning("Two-point calibration rejected: {Reason}", msg);

            return new CalibrationResult(
                Success: false,
                Gain: gain,
                Offset: offset,
                LinearityTableJson: null,
                ErrorMessage: msg,
                SensitivityDeviationPercent: deviationPercent);
        }

        return new CalibrationResult(
            Success: true,
            Gain: gain,
            Offset: offset,
            LinearityTableJson: null,
            ErrorMessage: null,
            SensitivityDeviationPercent: deviationPercent);
    }

    public CalibrationResult ComputeMultiPoint(
        IReadOnlyList<CalibrationPoint> points,
        double nominalSensitivity = 1.0,
        double maxDeviationPercent = 10.0)
    {
        if (points == null || points.Count < 2)
        {
            return new CalibrationResult(
                Success: false,
                Gain: 1.0,
                Offset: 0.0,
                LinearityTableJson: null,
                ErrorMessage: "At least two calibration points are required for multi-point calibration.",
                SensitivityDeviationPercent: 100.0);
        }

        // Sort by raw value ascending
        var ordered = points.OrderBy(p => p.RawValue).ToList();

        // Check for duplicates
        for (int i = 0; i < ordered.Count - 1; i++)
        {
            if (Math.Abs(ordered[i + 1].RawValue - ordered[i].RawValue) < 1e-12)
            {
                return new CalibrationResult(
                    Success: false,
                    Gain: 1.0,
                    Offset: 0.0,
                    LinearityTableJson: null,
                    ErrorMessage: "Duplicate raw calibration points detected.",
                    SensitivityDeviationPercent: 100.0);
            }
        }

        // Two-point base gain and offset from endpoints
        var low = ordered[0];
        var high = ordered[^1];

        var baseResult = ComputeTwoPoint(
            low.RawValue, low.TrueValue,
            high.RawValue, high.TrueValue,
            nominalSensitivity, maxDeviationPercent);

        if (!baseResult.Success)
        {
            return baseResult;
        }

        // Build linearity correction table: for each point, calculate error between (Gain * (raw - Offset)) and TrueValue
        // Engineering = Gain * (raw - Offset) - correction
        var linearityEntries = ordered.Select(p =>
        {
            double nominalEng = baseResult.Gain * (p.RawValue - baseResult.Offset);
            double error = nominalEng - p.TrueValue;
            return new
            {
                p.RawValue,
                p.TrueValue,
                NominalEngineering = nominalEng,
                ErrorCorrection = error
            };
        }).ToList();

        string json = JsonSerializer.Serialize(linearityEntries);

        return new CalibrationResult(
            Success: true,
            Gain: baseResult.Gain,
            Offset: baseResult.Offset,
            LinearityTableJson: json,
            ErrorMessage: null,
            SensitivityDeviationPercent: baseResult.SensitivityDeviationPercent);
    }

    public double ComputeQuickZeroOffset(double currentRaw, double targetTrue, double currentGain)
    {
        if (Math.Abs(currentGain) < 1e-12)
        {
            currentGain = 1.0;
        }

        // targetTrue = Gain * (currentRaw - newOffset)
        // targetTrue / Gain = currentRaw - newOffset
        // newOffset = currentRaw - (targetTrue / Gain)
        return currentRaw - (targetTrue / currentGain);
    }

    public DueDateStatus CheckDueDate(DateTime expiresUtc, TimeSpan? warningThreshold = null)
    {
        var threshold = warningThreshold ?? TimeSpan.FromDays(7);
        var now = DateTime.UtcNow;
        var remaining = expiresUtc - now;

        bool isExpired = remaining <= TimeSpan.Zero;
        bool isExpiringSoon = !isExpired && remaining <= threshold;

        return new DueDateStatus(
            IsExpired: isExpired,
            IsExpiringSoon: isExpiringSoon,
            RemainingTime: remaining,
            ExpiresUtc: expiresUtc);
    }

    public async Task<Domain.Entities.Calibration> SaveCalibrationAsync(
        int channelId,
        int userId,
        IReadOnlyList<CalibrationPoint> points,
        double gain,
        double offset,
        string? linearityTableJson,
        DateTime expiresUtc,
        CancellationToken ct = default)
    {
        var channel = await _unitOfWork.Channels.GetByIdAsync(channelId, ct)
            ?? throw new KeyNotFoundException($"Channel {channelId} does not exist.");

        // 1. Deactivate existing active calibrations for this channel
        var existing = await _unitOfWork.Calibrations.FindAsync(c => c.ChannelId == channelId && c.IsActive, ct);
        foreach (var c in existing)
        {
            c.IsActive = false;
            c.UpdatedAtUtc = DateTime.UtcNow;
            await _unitOfWork.Calibrations.UpdateAsync(c, ct);
        }

        // 2. Create new active calibration
        var newCal = new Domain.Entities.Calibration
        {
            ChannelId = channelId,
            UserId = userId,
            TimestampUtc = DateTime.UtcNow,
            Gain = gain,
            Offset = offset,
            LinearityTableJson = linearityTableJson,
            PointsJson = JsonSerializer.Serialize(points),
            ExpiresUtc = expiresUtc,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        var saved = await _unitOfWork.Calibrations.AddAsync(newCal, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        // 3. Log audit event
        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = "CALIBRATION_COMPLETED",
            EntityType = "Calibration",
            EntityId = saved.Id,
            BeforeJson = existing.Count > 0 ? JsonSerializer.Serialize(new
            {
                existing[0].Id,
                existing[0].ChannelId,
                existing[0].Gain,
                existing[0].Offset,
                existing[0].ExpiresUtc
            }) : null,
            AfterJson = JsonSerializer.Serialize(new
            {
                saved.Id,
                saved.ChannelId,
                saved.Gain,
                saved.Offset,
                saved.ExpiresUtc
            })
        };
        await _unitOfWork.Audit.LogAsync(audit, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Saved new calibration {CalId} for Channel {ChannelId} by User {UserId}. Gain={Gain:F6}, Offset={Offset:F6}, Expires={Expires:u}",
            saved.Id, channelId, userId, gain, offset, expiresUtc);

        return saved;
    }

    public async Task<Domain.Entities.Calibration> QuickZeroAsync(
        int channelId,
        int userId,
        double currentRaw,
        double targetTrue,
        CancellationToken ct = default)
    {
        var channel = await _unitOfWork.Channels.GetByIdAsync(channelId, ct)
            ?? throw new KeyNotFoundException($"Channel {channelId} does not exist.");

        var activeCal = await _unitOfWork.Calibrations.GetActiveByChannelIdAsync(channelId, ct);
        double gain = activeCal?.Gain ?? 1.0;
        double newOffset = ComputeQuickZeroOffset(currentRaw, targetTrue, gain);
        DateTime expires = activeCal?.ExpiresUtc ?? DateTime.UtcNow.AddMonths(1);

        string beforeJson = activeCal != null ? JsonSerializer.Serialize(new
        {
            activeCal.Id,
            activeCal.ChannelId,
            activeCal.Gain,
            activeCal.Offset,
            activeCal.ExpiresUtc
        }) : "{}";

        if (activeCal != null)
        {
            activeCal.Offset = newOffset;
            activeCal.UpdatedAtUtc = DateTime.UtcNow;
            await _unitOfWork.Calibrations.UpdateAsync(activeCal, ct);
        }
        else
        {
            activeCal = new Domain.Entities.Calibration
            {
                ChannelId = channelId,
                UserId = userId,
                TimestampUtc = DateTime.UtcNow,
                Gain = 1.0,
                Offset = newOffset,
                ExpiresUtc = expires,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };
            activeCal = await _unitOfWork.Calibrations.AddAsync(activeCal, ct);
        }

        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = "QUICK_ZERO_PRESET",
            EntityType = "Calibration",
            EntityId = activeCal.Id,
            BeforeJson = beforeJson,
            AfterJson = JsonSerializer.Serialize(new
            {
                ChannelId = channelId,
                TargetTrue = targetTrue,
                CurrentRaw = currentRaw,
                NewOffset = newOffset
            })
        };
        await _unitOfWork.Audit.LogAsync(audit, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Quick Zero / Preset performed for Channel {ChannelId} by User {UserId}. NewOffset={Offset:F6}, TargetTrue={Target:F4}",
            channelId, userId, newOffset, targetTrue);

        return activeCal;
    }

    public async Task<bool> AuthorizeSupervisorOverrideAsync(
        int channelId,
        int supervisorUserId,
        string reason,
        CancellationToken ct = default)
    {
        var supervisor = await _unitOfWork.Users.GetByIdAsync(supervisorUserId, ct);
        if (supervisor == null || (supervisor.Role != UserRole.Supervisor && supervisor.Role != UserRole.Admin))
        {
            _logger.LogWarning("Supervisor override rejected: User {UserId} is not a Supervisor or Admin.", supervisorUserId);
            return false;
        }

        var activeCal = await _unitOfWork.Calibrations.GetActiveByChannelIdAsync(channelId, ct);

        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = supervisorUserId,
            Action = "CALIBRATION_EXPIRY_OVERRIDE",
            EntityType = "Channel",
            EntityId = channelId,
            BeforeJson = activeCal != null ? JsonSerializer.Serialize(new
            {
                activeCal.Id,
                activeCal.ChannelId,
                activeCal.Gain,
                activeCal.Offset,
                activeCal.ExpiresUtc
            }) : null,
            AfterJson = JsonSerializer.Serialize(new
            {
                ChannelId = channelId,
                SupervisorId = supervisorUserId,
                SupervisorName = supervisor.Name,
                Reason = reason,
                AuthorizedAtUtc = DateTime.UtcNow
            })
        };

        await _unitOfWork.Audit.LogAsync(audit, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Supervisor override authorized for expired Channel {ChannelId} by {Supervisor} ({Role}). Reason: {Reason}",
            channelId, supervisor.Name, supervisor.Role, reason);

        return true;
    }

    public async Task<IReadOnlyList<ChannelCalibrationStatus>> GetAllChannelStatusesAsync(CancellationToken ct = default)
    {
        var channels = await _unitOfWork.Channels.GetAllAsync(ct);
        var list = new List<ChannelCalibrationStatus>();

        foreach (var ch in channels)
        {
            var cal = await _unitOfWork.Calibrations.GetActiveByChannelIdAsync(ch.Id, ct);
            if (cal == null)
            {
                list.Add(new ChannelCalibrationStatus(
                    ChannelId: ch.Id,
                    ChannelName: ch.Name,
                    DeviceId: ch.DeviceId,
                    HasCalibration: false,
                    CalibratedAtUtc: null,
                    ExpiresUtc: null,
                    Gain: 1.0,
                    Offset: 0.0,
                    IsExpired: true,
                    IsExpiringSoon: false,
                    TimeRemaining: null));
            }
            else
            {
                var due = CheckDueDate(cal.ExpiresUtc);
                list.Add(new ChannelCalibrationStatus(
                    ChannelId: ch.Id,
                    ChannelName: ch.Name,
                    DeviceId: ch.DeviceId,
                    HasCalibration: true,
                    CalibratedAtUtc: cal.TimestampUtc,
                    ExpiresUtc: cal.ExpiresUtc,
                    Gain: cal.Gain,
                    Offset: cal.Offset,
                    IsExpired: due.IsExpired,
                    IsExpiringSoon: due.IsExpiringSoon,
                    TimeRemaining: due.RemainingTime));
            }
        }

        return list;
    }
}
