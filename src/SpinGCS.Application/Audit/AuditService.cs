using System.Text.Json;
using Microsoft.Extensions.Logging;
using SpinGCS.Application.Common.Interfaces;
using SpinGCS.Domain.Entities;

namespace SpinGCS.Application.Audit;

public class AuditService : IAuditService
{
    private readonly IUnitOfWork _uow;
    private readonly ILogger<AuditService> _logger;

    public AuditService(IUnitOfWork uow, ILogger<AuditService> logger)
    {
        _uow = uow;
        _logger = logger;
    }

    public async Task<IReadOnlyList<AuditEvent>> QueryAuditEventsAsync(
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        string? entityType = null,
        string? action = null,
        int? userId = null,
        int limit = 500,
        CancellationToken ct = default)
    {
        return await _uow.Audit.QueryAsync(fromUtc, toUtc, entityType, action, userId, limit, ct);
    }

    public async Task LogEventAsync(
        int userId,
        string action,
        string entityType,
        string entityId,
        object? before = null,
        object? after = null,
        CancellationToken ct = default)
    {
        int.TryParse(entityId, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int numericEntityId);

        var audit = new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = action,
            EntityType = entityType,
            EntityId = numericEntityId,
            BeforeJson = before != null ? JsonSerializer.Serialize(before) : null,
            AfterJson = after != null ? JsonSerializer.Serialize(after) : null
        };

        await _uow.Audit.LogAsync(audit, ct);
        await _uow.SaveChangesAsync(ct);
        _logger.LogInformation("Audit recorded: {Action} on {EntityType} {EntityId} by User {UserId}", action, entityType, entityId, userId);
    }
}
