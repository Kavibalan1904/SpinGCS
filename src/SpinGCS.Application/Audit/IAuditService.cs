using SpinGCS.Domain.Entities;

namespace SpinGCS.Application.Audit;

public interface IAuditService
{
    Task<IReadOnlyList<AuditEvent>> QueryAuditEventsAsync(
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        string? entityType = null,
        string? action = null,
        int? userId = null,
        int limit = 500,
        CancellationToken ct = default);

    Task LogEventAsync(
        int userId,
        string action,
        string entityType,
        string entityId,
        object? before = null,
        object? after = null,
        CancellationToken ct = default);
}
