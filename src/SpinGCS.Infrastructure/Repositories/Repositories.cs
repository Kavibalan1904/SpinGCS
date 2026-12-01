using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SpinGCS.Application.Common.Interfaces;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Infrastructure.Persistence;

namespace SpinGCS.Infrastructure.Repositories;

public class Repository<T> : IRepository<T> where T : EntityBase
{
    protected SpinGcsDbContext Context { get; }
    protected DbSet<T> DbSet { get; }

    public Repository(SpinGcsDbContext context)
    {
        Context = context;
        DbSet = context.Set<T>();
    }

    public virtual async Task<T?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        return await DbSet.FirstOrDefaultAsync(e => e.Id == id, ct);
    }

    public virtual async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default)
    {
        return await DbSet.ToListAsync(ct);
    }

    public virtual async Task<IReadOnlyList<T>> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default)
    {
        return await DbSet.Where(predicate).ToListAsync(ct);
    }

    public virtual async Task<T> AddAsync(T entity, CancellationToken ct = default)
    {
        entity.CreatedAtUtc = DateTime.UtcNow;
        var entry = await DbSet.AddAsync(entity, ct);
        return entry.Entity;
    }

    public virtual Task UpdateAsync(T entity, CancellationToken ct = default)
    {
        entity.UpdatedAtUtc = DateTime.UtcNow;
        DbSet.Update(entity);
        return Task.CompletedTask;
    }

    public virtual async Task SoftDeleteAsync(int id, CancellationToken ct = default)
    {
        var entity = await GetByIdAsync(id, ct);
        if (entity != null)
        {
            entity.IsDeleted = true;
            entity.UpdatedAtUtc = DateTime.UtcNow;
            DbSet.Update(entity);
        }
    }
}

public class UserRepository(SpinGcsDbContext context) : Repository<User>(context), IUserRepository
{
    public async Task<User?> GetByNameAsync(string name, CancellationToken ct = default)
    {
        return await DbSet.FirstOrDefaultAsync(u => u.Name == name, ct);
    }
}

public class DeviceRepository(SpinGcsDbContext context) : Repository<Device>(context), IDeviceRepository
{
    public async Task<IReadOnlyList<Device>> GetEnabledWithChannelsAsync(CancellationToken ct = default)
    {
        return await DbSet
            .AsNoTracking()
            .Include(d => d.Channels)
            .Where(d => d.Enabled)
            .ToListAsync(ct);
    }
}

public class ChannelRepository(SpinGcsDbContext context) : Repository<Channel>(context), IChannelRepository
{
    public async Task<IReadOnlyList<Channel>> GetByDeviceIdAsync(int deviceId, CancellationToken ct = default)
    {
        return await DbSet
            .AsNoTracking()
            .Where(c => c.DeviceId == deviceId)
            .ToListAsync(ct);
    }
}

public class CalibrationRepository(SpinGcsDbContext context) : Repository<Calibration>(context), ICalibrationRepository
{
    public async Task<Calibration?> GetActiveByChannelIdAsync(int channelId, CancellationToken ct = default)
    {
        return await DbSet
            .Where(c => c.ChannelId == channelId && c.IsActive)
            .OrderByDescending(c => c.TimestampUtc)
            .FirstOrDefaultAsync(ct);
    }
}

public class PartRepository(SpinGcsDbContext context) : Repository<Part>(context), IPartRepository
{
    public async Task<Part?> GetWithCharacteristicsAsync(int partId, CancellationToken ct = default)
    {
        return await DbSet
            .AsNoTracking()
            .Include(p => p.Characteristics)
            .FirstOrDefaultAsync(p => p.Id == partId, ct);
    }
}

public class CharacteristicRepository(SpinGcsDbContext context) : Repository<Characteristic>(context), ICharacteristicRepository
{
    public async Task<IReadOnlyList<Characteristic>> GetByPartIdAsync(int partId, CancellationToken ct = default)
    {
        return await DbSet
            .AsNoTracking()
            .Where(c => c.PartId == partId)
            .ToListAsync(ct);
    }
}

public class BatchRepository(SpinGcsDbContext context) : Repository<Batch>(context), IBatchRepository
{
    public async Task<Batch?> GetActiveBatchAsync(CancellationToken ct = default)
    {
        return await DbSet
            .Where(b => b.EndUtc == null)
            .OrderByDescending(b => b.StartUtc)
            .FirstOrDefaultAsync(ct);
    }
}

public class MeasurementRepository(SpinGcsDbContext context) : Repository<Measurement>(context), IMeasurementRepository
{
    public async Task<IReadOnlyList<Measurement>> GetByBatchIdAsync(int batchId, CancellationToken ct = default)
    {
        return await DbSet
            .AsNoTracking()
            .Where(m => m.BatchId == batchId)
            .OrderBy(m => m.TimestampUtc)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Measurement>> GetByCharacteristicIdAsync(int characteristicId, int limit, CancellationToken ct = default)
    {
        return await DbSet
            .AsNoTracking()
            .Where(m => m.CharacteristicId == characteristicId)
            .OrderByDescending(m => m.TimestampUtc)
            .Take(limit)
            .ToListAsync(ct);
    }

    public async Task AddRangeAsync(IEnumerable<Measurement> measurements, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        foreach (var m in measurements)
        {
            m.CreatedAtUtc = now;
        }
        await DbSet.AddRangeAsync(measurements, ct);
    }
}

public class AuditRepository(SpinGcsDbContext context) : IAuditRepository
{
    public async Task LogAsync(AuditEvent auditEvent, CancellationToken ct = default)
    {
        auditEvent.TimestampUtc = DateTime.UtcNow;
        await context.AuditEvents.AddAsync(auditEvent, ct);
    }

    public async Task<IReadOnlyList<AuditEvent>> GetRecentAsync(int limit = 100, CancellationToken ct = default)
    {
        return await context.AuditEvents
            .AsNoTracking()
            .OrderByDescending(a => a.TimestampUtc)
            .Take(limit)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<AuditEvent>> QueryAsync(
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        string? entityType = null,
        string? action = null,
        int? userId = null,
        int limit = 500,
        CancellationToken ct = default)
    {
        var query = context.AuditEvents.AsNoTracking();
        if (fromUtc.HasValue) query = query.Where(a => a.TimestampUtc >= fromUtc.Value);
        if (toUtc.HasValue) query = query.Where(a => a.TimestampUtc <= toUtc.Value);
        if (!string.IsNullOrEmpty(entityType)) query = query.Where(a => a.EntityType == entityType);
        if (!string.IsNullOrEmpty(action)) query = query.Where(a => a.Action == action);
        if (userId.HasValue) query = query.Where(a => a.UserId == userId.Value);

        return await query.OrderByDescending(a => a.TimestampUtc).Take(limit).ToListAsync(ct);
    }
}

public class UnitOfWork : IUnitOfWork
{
    private readonly SpinGcsDbContext _context;

    public IUserRepository Users { get; }
    public IDeviceRepository Devices { get; }
    public IChannelRepository Channels { get; }
    public ICalibrationRepository Calibrations { get; }
    public IPartRepository Parts { get; }
    public ICharacteristicRepository Characteristics { get; }
    public IBatchRepository Batches { get; }
    public IMeasurementRepository Measurements { get; }
    public IAuditRepository Audit { get; }

    public UnitOfWork(SpinGcsDbContext context)
    {
        _context = context;
        Users = new UserRepository(context);
        Devices = new DeviceRepository(context);
        Channels = new ChannelRepository(context);
        Calibrations = new CalibrationRepository(context);
        Parts = new PartRepository(context);
        Characteristics = new CharacteristicRepository(context);
        Batches = new BatchRepository(context);
        Measurements = new MeasurementRepository(context);
        Audit = new AuditRepository(context);
    }

    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        return await _context.SaveChangesAsync(ct);
    }
}
