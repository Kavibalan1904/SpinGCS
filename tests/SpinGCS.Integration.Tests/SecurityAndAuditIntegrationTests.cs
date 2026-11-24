using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SpinGCS.Application.Audit;
using SpinGCS.Application.Security;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Infrastructure.Persistence;
using SpinGCS.Infrastructure.Repositories;
using SpinGCS.Infrastructure.Security;
using Xunit;

namespace SpinGCS.Integration.Tests;

public class SecurityAndAuditIntegrationTests : IDisposable
{
    private readonly SpinGcsDbContext _db;
    private readonly SqliteConnection _connection;
    private readonly UnitOfWork _uow;
    private readonly Argon2idPasswordHasher _hasher;
    private readonly AuthService _authService;
    private readonly AuditService _auditService;
    private readonly SqliteBackupService _backupService;
    private readonly string _tempBackupDir;

    public SecurityAndAuditIntegrationTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<SpinGcsDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new SpinGcsDbContext(options);
        _db.Database.EnsureCreated();
        _uow = new UnitOfWork(_db);
        _hasher = new Argon2idPasswordHasher();
        _authService = new AuthService(_uow, _hasher, NullLogger<AuthService>.Instance);
        _auditService = new AuditService(_uow, NullLogger<AuditService>.Instance);
        _backupService = new SqliteBackupService(_db, NullLogger<SqliteBackupService>.Instance);

        _tempBackupDir = Path.Combine(Path.GetTempPath(), "SpinGCS_Tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempBackupDir);
    }

    [Fact]
    public async Task EndToEndSecurityAuditAndBackupWorkflow_SucceedsWithIntegrityVerification()
    {
        // 1. Seed initial Administrator
        var admin = new User
        {
            Name = "SystemAdmin",
            Role = UserRole.Admin,
            PasswordHash = _hasher.HashPassword("AdminPass#2026"),
            IsActive = true
        };
        await _uow.Users.AddAsync(admin);
        await _uow.SaveChangesAsync();

        // 2. Admin authenticates
        var authenticatedAdmin = await _authService.AuthenticateAsync("SystemAdmin", "AdminPass#2026");
        authenticatedAdmin.Should().NotBeNull();
        _authService.HasRole(authenticatedAdmin, UserRole.Admin).Should().BeTrue();

        // 3. Admin creates a new Supervisor
        var supervisor = await _authService.CreateUserAsync("QualitySupervisor", "SuperPass#2026", UserRole.Supervisor, authenticatedAdmin!.Id);
        supervisor.Should().NotBeNull();
        supervisor.Role.Should().Be(UserRole.Supervisor);

        // 4. Supervisor authenticates
        var authenticatedSupervisor = await _authService.AuthenticateAsync("QualitySupervisor", "SuperPass#2026");
        authenticatedSupervisor.Should().NotBeNull();
        _authService.HasRole(authenticatedSupervisor, UserRole.Supervisor).Should().BeTrue();
        _authService.HasRole(authenticatedSupervisor, UserRole.Admin).Should().BeFalse();

        // 5. Supervisor performs an audit-logged operational action
        await _auditService.LogEventAsync(
            userId: authenticatedSupervisor!.Id,
            action: "OverrideCalibrationExpiry",
            entityType: "Channel",
            entityId: "1",
            before: new { Status = "Expired", ExpiryUtc = DateTime.UtcNow.AddDays(-1) },
            after: new { Status = "Overridden", Reason = "Urgent aerospace lot inspection run" });

        // 6. Verify audit records in DB
        var audits = await _auditService.QueryAuditEventsAsync();
        audits.Should().HaveCountGreaterOrEqualTo(2); // CreateUser + OverrideCalibrationExpiry
        audits.Should().Contain(a => a.Action == "CreateUser" && a.EntityType == "User");
        audits.Should().Contain(a => a.Action == "OverrideCalibrationExpiry" && a.UserId == authenticatedSupervisor.Id);

        // 7. Perform online database backup snapshot
        string backupFile = await _backupService.BackupDatabaseAsync(_tempBackupDir);
        File.Exists(backupFile).Should().BeTrue();
        new FileInfo(backupFile).Length.Should().BeGreaterThan(0);

        // 8. Verify SQLite database integrity check passes
        bool isIntegrityOk = await _backupService.VerifyIntegrityAsync();
        isIntegrityOk.Should().BeTrue();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempBackupDir))
            {
                Directory.Delete(_tempBackupDir, recursive: true);
            }
        }
        catch
        {
            // best-effort temp directory cleanup
        }

        _db.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }
}
