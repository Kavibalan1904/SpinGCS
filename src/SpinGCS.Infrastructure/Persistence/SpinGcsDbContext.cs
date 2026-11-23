using Microsoft.EntityFrameworkCore;
using SpinGCS.Domain.Entities;

namespace SpinGCS.Infrastructure.Persistence;

public class SpinGcsDbContext : DbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<Channel> Channels => Set<Channel>();
    public DbSet<Calibration> Calibrations => Set<Calibration>();
    public DbSet<Part> Parts => Set<Part>();
    public DbSet<Characteristic> Characteristics => Set<Characteristic>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<Measurement> Measurements => Set<Measurement>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public SpinGcsDbContext(DbContextOptions<SpinGcsDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Soft delete query filters
        modelBuilder.Entity<User>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<Device>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<Channel>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<Calibration>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<Part>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<Characteristic>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<Batch>().HasQueryFilter(e => !e.IsDeleted);
        modelBuilder.Entity<Measurement>().HasQueryFilter(e => !e.IsDeleted);

        // Configure indexes
        modelBuilder.Entity<Measurement>()
            .HasIndex(m => m.TimestampUtc);

        modelBuilder.Entity<Measurement>()
            .HasIndex(m => new { m.BatchId, m.CharacteristicId });

        modelBuilder.Entity<AuditEvent>()
            .HasIndex(a => a.TimestampUtc);
    }
}
