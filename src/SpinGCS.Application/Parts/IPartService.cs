using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;

namespace SpinGCS.Application.Parts;

public record CharacteristicValidationResult(bool IsValid, string? ErrorMessage);

public record ToleranceLimits(decimal Nominal, decimal Usl, decimal Lsl);

public interface IPartService
{
    Task<IReadOnlyList<Part>> GetAllPartsAsync(bool activeOnly = true, CancellationToken ct = default);
    Task<Part?> GetPartWithCharacteristicsAsync(int partId, CancellationToken ct = default);
    Task<Part> SavePartAsync(Part part, int userId, CancellationToken ct = default);
    Task DeletePartAsync(int partId, int userId, CancellationToken ct = default);

    Task<Characteristic> SaveCharacteristicAsync(Characteristic characteristic, int userId, CancellationToken ct = default);
    Task<Characteristic> SaveCharacteristicAsync(Characteristic characteristic, int userId, bool allowSharedChannel, CancellationToken ct = default);
    Task DeleteCharacteristicAsync(int characteristicId, int userId, CancellationToken ct = default);

    /// <summary>
    /// Validates characteristic limits: Lsl < Usl, Nominal inside limits, SubgroupSize between 1 and 10,
    /// Channel uniqueness per part unless explicitly allowed.
    /// </summary>
    CharacteristicValidationResult ValidateCharacteristic(
        Characteristic characteristic,
        IEnumerable<Characteristic> existingCharacteristics,
        bool allowSharedChannel = false);

    /// <summary>
    /// Helper to convert symmetric or asymmetric tolerance (+/- tol) to stored USL/LSL.
    /// </summary>
    ToleranceLimits ComputeLimitsFromTolerances(decimal nominal, decimal upperTol, decimal lowerTol);

    /// <summary>
    /// Evaluates reading against USL/LSL/Warning limits:
    /// Reject if value > USL or < LSL.
    /// Warning if value is beyond WarningPercent of half-tolerance from nominal.
    /// Otherwise OK.
    /// </summary>
    MeasurementStatus EvaluateStatus(decimal value, decimal nominal, decimal usl, decimal lsl, double warningPercent = 80.0);
}
