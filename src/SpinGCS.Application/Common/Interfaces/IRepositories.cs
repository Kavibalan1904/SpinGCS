using System.Linq.Expressions;
using SpinGCS.Domain.Entities;

namespace SpinGCS.Application.Common.Interfaces;

public interface IRepository<T> where T : EntityBase
{
    Task<T?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default);
    Task<IReadOnlyList<T>> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default);
    Task<T> AddAsync(T entity, CancellationToken ct = default);
    Task UpdateAsync(T entity, CancellationToken ct = default);
    Task SoftDeleteAsync(int id, CancellationToken ct = default);
}

public interface IUserRepository : IRepository<User>
{
    Task<User?> GetByNameAsync(string name, CancellationToken ct = default);
}

public interface IDeviceRepository : IRepository<Device>
{
    Task<IReadOnlyList<Device>> GetEnabledWithChannelsAsync(CancellationToken ct = default);
}

public interface IChannelRepository : IRepository<Channel>
{
    Task<IReadOnlyList<Channel>> GetByDeviceIdAsync(int deviceId, CancellationToken ct = default);
}

public interface ICalibrationRepository : IRepository<Calibration>
{
    Task<Calibration?> GetActiveByChannelIdAsync(int channelId, CancellationToken ct = default);
}

public interface IPartRepository : IRepository<Part>
{
    Task<Part?> GetWithCharacteristicsAsync(int partId, CancellationToken ct = default);
}

public interface ICharacteristicRepository : IRepository<Characteristic>
{
    Task<IReadOnlyList<Characteristic>> GetByPartIdAsync(int partId, CancellationToken ct = default);
}

public interface IBatchRepository : IRepository<Batch>
{
    Task<Batch?> GetActiveBatchAsync(CancellationToken ct = default);
}

public interface IMeasurementRepository : IRepository<Measurement>
{
    Task<IReadOnlyList<Measurement>> GetByBatchIdAsync(int batchId, CancellationToken ct = default);
    Task<IReadOnlyList<Measurement>> GetByCharacteristicIdAsync(int characteristicId, int limit, CancellationToken ct = default);
    Task AddRangeAsync(IEnumerable<Measurement> measurements, CancellationToken ct = default);
}

public interface IAuditRepository
{
    Task LogAsync(AuditEvent auditEvent, CancellationToken ct = default);
    Task<IReadOnlyList<AuditEvent>> GetRecentAsync(int limit = 100, CancellationToken ct = default);
    Task<IReadOnlyList<AuditEvent>> QueryAsync(
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        string? entityType = null,
        string? action = null,
        int? userId = null,
        int limit = 500,
        CancellationToken ct = default);
}

public interface IUnitOfWork
{
    IUserRepository Users { get; }
    IDeviceRepository Devices { get; }
    IChannelRepository Channels { get; }
    ICalibrationRepository Calibrations { get; }
    IPartRepository Parts { get; }
    ICharacteristicRepository Characteristics { get; }
    IBatchRepository Batches { get; }
    IMeasurementRepository Measurements { get; }
    IAuditRepository Audit { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
