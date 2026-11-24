using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SpinGCS.Application.Audit;
using SpinGCS.Infrastructure.Persistence;
using SpinGCS.Infrastructure.Repositories;
using Xunit;

namespace SpinGCS.Application.Tests;

public class AuditServiceTests : IDisposable
{
    private readonly SpinGcsDbContext _db;
    private readonly SqliteConnection _connection;
    private readonly UnitOfWork _uow;
    private readonly AuditService _service;

    public AuditServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<SpinGcsDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new SpinGcsDbContext(options);
        _db.Database.EnsureCreated();
        _uow = new UnitOfWork(_db);
        _service = new AuditService(_uow, NullLogger<AuditService>.Instance);
    }

    [Fact]
    public async Task LogEventAndQuery_AppendsAndFiltersEvents()
    {
        // 1. Log two events
        await _service.LogEventAsync(
            userId: 1,
            action: "OverrideCalibration",
            entityType: "Channel",
            entityId: "1",
            before: new { Status = "Expired" },
            after: new { Status = "Overridden", Reason = "Emergency production run" });

        await _service.LogEventAsync(
            userId: 2,
            action: "UpdateLimits",
            entityType: "Characteristic",
            entityId: "5",
            before: new { USL = 10.05 },
            after: new { USL = 10.04 });

        // 2. Query all
        var allEvents = await _service.QueryAuditEventsAsync();
        allEvents.Should().HaveCount(2);

        // 3. Filter by Action
        var overrides = await _service.QueryAuditEventsAsync(action: "OverrideCalibration");
        overrides.Should().HaveCount(1);
        overrides[0].EntityType.Should().Be("Channel");
        overrides[0].AfterJson.Should().Contain("Emergency production run");

        // 4. Filter by EntityType
        var chars = await _service.QueryAuditEventsAsync(entityType: "Characteristic");
        chars.Should().HaveCount(1);
        chars[0].Action.Should().Be("UpdateLimits");
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }
}
