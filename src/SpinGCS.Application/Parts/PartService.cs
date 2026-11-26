using System.Text.Json;
using Microsoft.Extensions.Logging;
using SpinGCS.Application.Common.Interfaces;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;

namespace SpinGCS.Application.Parts;

public class PartService : IPartService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<PartService> _logger;

    public PartService(IUnitOfWork unitOfWork, ILogger<PartService> logger)
    {
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<IReadOnlyList<Part>> GetAllPartsAsync(bool activeOnly = true, CancellationToken ct = default)
    {
        if (activeOnly)
        {
            return await _unitOfWork.Parts.FindAsync(p => p.Active, ct);
        }
        return await _unitOfWork.Parts.GetAllAsync(ct);
    }

    public async Task<Part?> GetPartWithCharacteristicsAsync(int partId, CancellationToken ct = default)
    {
        return await _unitOfWork.Parts.GetWithCharacteristicsAsync(partId, ct);
    }

    public async Task<Part> SavePartAsync(Part part, int userId, CancellationToken ct = default)
    {
        Part saved;
        string? beforeJson = null;

        if (part.Id == 0)
        {
            part.CreatedAtUtc = DateTime.UtcNow;
            saved = await _unitOfWork.Parts.AddAsync(part, ct);
        }
        else
        {
            var existing = await _unitOfWork.Parts.GetByIdAsync(part.Id, ct)
                ?? throw new KeyNotFoundException($"Part {part.Id} not found.");

            beforeJson = JsonSerializer.Serialize(new
            {
                existing.Id,
                existing.Name,
                existing.Revision,
                existing.DrawingRef,
                existing.Active
            });

            existing.Name = part.Name;
            existing.Revision = part.Revision;
            existing.DrawingRef = part.DrawingRef;
            existing.Active = part.Active;
            existing.UpdatedAtUtc = DateTime.UtcNow;

            await _unitOfWork.Parts.UpdateAsync(existing, ct);
            saved = existing;
        }

        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = part.Id == 0 ? "PART_CREATED" : "PART_UPDATED",
            EntityType = "Part",
            EntityId = saved.Id,
            BeforeJson = beforeJson,
            AfterJson = JsonSerializer.Serialize(new
            {
                saved.Id,
                saved.Name,
                saved.Revision,
                saved.DrawingRef,
                saved.Active
            })
        };
        await _unitOfWork.Audit.LogAsync(audit, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Saved part {PartId} ('{PartName}' Rev {Rev}) by user {UserId}.",
            saved.Id, saved.Name, saved.Revision, userId);

        return saved;
    }

    public async Task DeletePartAsync(int partId, int userId, CancellationToken ct = default)
    {
        var existing = await _unitOfWork.Parts.GetByIdAsync(partId, ct)
            ?? throw new KeyNotFoundException($"Part {partId} not found.");

        await _unitOfWork.Parts.SoftDeleteAsync(partId, ct);

        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = "PART_DELETED",
            EntityType = "Part",
            EntityId = partId,
            BeforeJson = JsonSerializer.Serialize(new { existing.Id, existing.Name, existing.Revision }),
            AfterJson = null
        };
        await _unitOfWork.Audit.LogAsync(audit, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Soft-deleted part {PartId} by user {UserId}.", partId, userId);
    }

    public Task<Characteristic> SaveCharacteristicAsync(Characteristic characteristic, int userId, CancellationToken ct = default)
        => SaveCharacteristicAsync(characteristic, userId, allowSharedChannel: false, ct);

    public async Task<Characteristic> SaveCharacteristicAsync(Characteristic characteristic, int userId, bool allowSharedChannel, CancellationToken ct = default)
    {
        var part = await _unitOfWork.Parts.GetWithCharacteristicsAsync(characteristic.PartId, ct)
            ?? throw new KeyNotFoundException($"Part {characteristic.PartId} not found.");

        var existingList = part.Characteristics.Where(c => c.Id != characteristic.Id);
        var validation = ValidateCharacteristic(characteristic, existingList, allowSharedChannel);
        if (!validation.IsValid)
        {
            throw new ArgumentException(validation.ErrorMessage);
        }

        Characteristic saved;
        string? beforeJson = null;

        var repo = _unitOfWork.Characteristics;
        if (characteristic.Id == 0)
        {
            characteristic.CreatedAtUtc = DateTime.UtcNow;
            saved = await repo.AddAsync(characteristic, ct);
        }
        else
        {
            var existing = await repo.GetByIdAsync(characteristic.Id, ct)
                ?? throw new KeyNotFoundException($"Characteristic {characteristic.Id} not found.");

            beforeJson = JsonSerializer.Serialize(new
            {
                existing.Id,
                existing.PartId,
                existing.Name,
                existing.ChannelId,
                existing.Nominal,
                existing.Usl,
                existing.Lsl,
                existing.SubgroupSize
            });

            existing.Name = characteristic.Name;
            existing.ChannelId = characteristic.ChannelId;
            existing.Nominal = characteristic.Nominal;
            existing.Usl = characteristic.Usl;
            existing.Lsl = characteristic.Lsl;
            existing.WarningPercent = characteristic.WarningPercent;
            existing.SubgroupSize = characteristic.SubgroupSize;
            existing.FormulaJson = characteristic.FormulaJson;
            existing.UpdatedAtUtc = DateTime.UtcNow;

            await repo.UpdateAsync(existing, ct);
            saved = existing;
        }

        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = characteristic.Id == 0 ? "CHARACTERISTIC_CREATED" : "CHARACTERISTIC_UPDATED",
            EntityType = "Characteristic",
            EntityId = saved.Id,
            BeforeJson = beforeJson,
            AfterJson = JsonSerializer.Serialize(new
            {
                saved.Id,
                saved.PartId,
                saved.Name,
                saved.ChannelId,
                saved.Nominal,
                saved.Usl,
                saved.Lsl,
                saved.SubgroupSize
            })
        };
        await _unitOfWork.Audit.LogAsync(audit, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Saved characteristic {CharId} ('{CharName}') for part {PartId} by user {UserId}.",
            saved.Id, saved.Name, saved.PartId, userId);

        return saved;
    }

    public async Task DeleteCharacteristicAsync(int characteristicId, int userId, CancellationToken ct = default)
    {
        var existing = await _unitOfWork.Characteristics.GetByIdAsync(characteristicId, ct)
            ?? throw new KeyNotFoundException($"Characteristic {characteristicId} not found.");

        await _unitOfWork.Characteristics.SoftDeleteAsync(characteristicId, ct);

        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = "CHARACTERISTIC_DELETED",
            EntityType = "Characteristic",
            EntityId = characteristicId,
            BeforeJson = JsonSerializer.Serialize(new { existing.Id, existing.PartId, existing.Name }),
            AfterJson = null
        };
        await _unitOfWork.Audit.LogAsync(audit, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        _logger.LogInformation("Soft-deleted characteristic {CharId} by user {UserId}.", characteristicId, userId);
    }

    public CharacteristicValidationResult ValidateCharacteristic(
        Characteristic characteristic,
        IEnumerable<Characteristic> existingCharacteristics,
        bool allowSharedChannel = false)
    {
        if (string.IsNullOrWhiteSpace(characteristic.Name))
        {
            return new CharacteristicValidationResult(false, "Characteristic name cannot be empty.");
        }

        if (characteristic.Lsl >= characteristic.Usl)
        {
            return new CharacteristicValidationResult(false, "Lower Specification Limit (LSL) must be strictly less than Upper Specification Limit (USL).");
        }

        if (characteristic.Nominal < characteristic.Lsl || characteristic.Nominal > characteristic.Usl)
        {
            return new CharacteristicValidationResult(false, "Nominal value must lie inside specification limits [LSL, USL].");
        }

        if (characteristic.SubgroupSize < 1 || characteristic.SubgroupSize > 10)
        {
            return new CharacteristicValidationResult(false, "Subgroup size must be between 1 and 10.");
        }

        if (characteristic.WarningPercent <= 0 || characteristic.WarningPercent >= 100)
        {
            return new CharacteristicValidationResult(false, "Warning limit percent must be between 0% and 100% (default 80%).");
        }

        if (!allowSharedChannel && characteristic.ChannelId > 0)
        {
            bool channelInUse = existingCharacteristics.Any(c => c.ChannelId == characteristic.ChannelId && c.Id != characteristic.Id);
            if (channelInUse)
            {
                return new CharacteristicValidationResult(false, $"Channel ID {characteristic.ChannelId} is already assigned to another characteristic in this part.");
            }
        }

        return new CharacteristicValidationResult(true, null);
    }

    public ToleranceLimits ComputeLimitsFromTolerances(decimal nominal, decimal upperTol, decimal lowerTol)
    {
        // Tol entry e.g. Nominal = 25.0, UpperTol = +0.02, LowerTol = -0.01 (or 0.01)
        // If lowerTol is entered positive (like 0.02 for ±0.02), subtract it
        decimal lsl = lowerTol > 0 && upperTol > 0 ? nominal - lowerTol : nominal + lowerTol;
        decimal usl = nominal + upperTol;
        return new ToleranceLimits(nominal, usl, lsl);
    }

    public MeasurementStatus EvaluateStatus(decimal value, decimal nominal, decimal usl, decimal lsl, double warningPercent = 80.0)
    {
        // 1. Reject checks
        if (value > usl || value < lsl)
        {
            return MeasurementStatus.Reject;
        }

        // 2. Warning boundary checks (percentage of half-tolerance)
        // Upper warning limit: Nominal + (USL - Nominal) * (warningPercent / 100)
        // Lower warning limit: Nominal - (Nominal - LSL) * (warningPercent / 100)
        decimal factor = (decimal)(warningPercent / 100.0);
        decimal upperWarn = nominal + (usl - nominal) * factor;
        decimal lowerWarn = nominal - (nominal - lsl) * factor;

        if (value > upperWarn || value < lowerWarn)
        {
            return MeasurementStatus.Warning;
        }

        return MeasurementStatus.Ok;
    }
}
