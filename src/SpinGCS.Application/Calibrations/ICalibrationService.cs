using SpinGCS.Domain.Entities;

namespace SpinGCS.Application.Calibrations;

public record CalibrationResult(
    bool Success,
    double Gain,
    double Offset,
    string? LinearityTableJson,
    string? ErrorMessage,
    double SensitivityDeviationPercent);

public record DueDateStatus(
    bool IsExpired,
    bool IsExpiringSoon,
    TimeSpan RemainingTime,
    DateTime ExpiresUtc);

public record ChannelCalibrationStatus(
    int ChannelId,
    string ChannelName,
    int DeviceId,
    bool HasCalibration,
    DateTime? CalibratedAtUtc,
    DateTime? ExpiresUtc,
    double Gain,
    double Offset,
    bool IsExpired,
    bool IsExpiringSoon,
    TimeSpan? TimeRemaining);

public interface ICalibrationService
{
    /// <summary>
    /// Computes two-point calibration parameters (Gain and Offset) such that:
    /// ConvertedValue = Gain * (RawValue - Offset).
    /// Validates that Gain does not deviate from nominal sensitivity by more than maxDeviationPercent.
    /// </summary>
    CalibrationResult ComputeTwoPoint(
        double lowRaw,
        double lowTrue,
        double highRaw,
        double highTrue,
        double nominalSensitivity = 1.0,
        double maxDeviationPercent = 10.0);

    /// <summary>
    /// Computes multi-point calibration with piecewise linear interpolation table.
    /// </summary>
    CalibrationResult ComputeMultiPoint(
        IReadOnlyList<CalibrationPoint> points,
        double nominalSensitivity = 1.0,
        double maxDeviationPercent = 10.0);

    /// <summary>
    /// Computes new offset for Quick Zero / Preset to master value.
    /// For a target true value targetTrue and current raw reading currentRaw:
    /// targetTrue = Gain * (currentRaw - newOffset) => newOffset = currentRaw - (targetTrue / Gain).
    /// </summary>
    double ComputeQuickZeroOffset(double currentRaw, double targetTrue, double currentGain);

    /// <summary>
    /// Checks calibration expiration and warning status.
    /// </summary>
    DueDateStatus CheckDueDate(DateTime expiresUtc, TimeSpan? warningThreshold = null);

    /// <summary>
    /// Commits a new calibration record to database, deactivating previous calibrations for this channel,
    /// and logs an audit record.
    /// </summary>
    Task<SpinGCS.Domain.Entities.Calibration> SaveCalibrationAsync(
        int channelId,
        int userId,
        IReadOnlyList<CalibrationPoint> points,
        double gain,
        double offset,
        string? linearityTableJson,
        DateTime expiresUtc,
        CancellationToken ct = default);

    /// <summary>
    /// Quick zero / preset: updates the active calibration's offset (or creates a zero-calibration) and logs audit event.
    /// </summary>
    Task<SpinGCS.Domain.Entities.Calibration> QuickZeroAsync(
        int channelId,
        int userId,
        double currentRaw,
        double targetTrue,
        CancellationToken ct = default);

    /// <summary>
    /// Logs a supervisor override for an expired calibration so measurements can proceed.
    /// </summary>
    Task<bool> AuthorizeSupervisorOverrideAsync(
        int channelId,
        int supervisorUserId,
        string reason,
        CancellationToken ct = default);

    /// <summary>
    /// Retrieves calibration status for all active channels.
    /// </summary>
    Task<IReadOnlyList<ChannelCalibrationStatus>> GetAllChannelStatusesAsync(CancellationToken ct = default);
}
