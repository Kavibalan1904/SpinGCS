using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SpinGCS.Application.Security;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Infrastructure.Persistence;
using SpinGCS.Infrastructure.Repositories;
using SpinGCS.Infrastructure.Security;
using Xunit;

namespace SpinGCS.Application.Tests;

public class AuthServiceTests : IDisposable
{
    private readonly SpinGcsDbContext _db;
    private readonly SqliteConnection _connection;
    private readonly UnitOfWork _uow;
    private readonly Argon2idPasswordHasher _hasher;
    private readonly AuthService _service;

    public AuthServiceTests()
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
        _service = new AuthService(_uow, _hasher, NullLogger<AuthService>.Instance);
    }

    [Fact]
    public void Argon2idPasswordHasher_HashesAndVerifiesPasswordCorrectly()
    {
        string password = "SecretIndustrialPassword!2026";
        string hash = _hasher.HashPassword(password);

        hash.Should().StartWith("$argon2id$");
        _hasher.VerifyPassword(password, hash).Should().BeTrue();
        _hasher.VerifyPassword("WrongPassword", hash).Should().BeFalse();
        _hasher.VerifyPassword("", hash).Should().BeFalse();
    }

    [Fact]
    public async Task AuthenticateAsync_ValidCredentials_ReturnsUser()
    {
        var user = await _service.CreateUserAsync("OperatorBob", "P@ss123", UserRole.Operator, currentUserId: 1);

        var authenticated = await _service.AuthenticateAsync("OperatorBob", "P@ss123");
        authenticated.Should().NotBeNull();
        authenticated!.Id.Should().Be(user.Id);
        authenticated.Role.Should().Be(UserRole.Operator);

        // Wrong password fails
        var wrongPass = await _service.AuthenticateAsync("OperatorBob", "WrongPass");
        wrongPass.Should().BeNull();

        // Inactive user fails
        await _service.SetUserActiveStatusAsync(user.Id, false, currentUserId: 1);
        var inactive = await _service.AuthenticateAsync("OperatorBob", "P@ss123");
        inactive.Should().BeNull();
    }

    [Fact]
    public async Task CreateUserAsync_DuplicateUsername_ThrowsInvalidOperationException()
    {
        await _service.CreateUserAsync("UniqueUser", "P@ss123", UserRole.Supervisor, currentUserId: 1);

        var act = async () => await _service.CreateUserAsync("UniqueUser", "AnotherPass", UserRole.Operator, currentUserId: 1);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task ChangePasswordAsync_ValidOldPassword_UpdatesHashAndVerifies()
    {
        var user = await _service.CreateUserAsync("SupervisorAlice", "InitialPass1", UserRole.Supervisor, currentUserId: 1);

        // Wrong old password fails
        bool failedChange = await _service.ChangePasswordAsync(user.Id, "WrongOldPass", "NewSecretPass2", currentUserId: user.Id);
        failedChange.Should().BeFalse();

        // Valid old password succeeds
        bool successChange = await _service.ChangePasswordAsync(user.Id, "InitialPass1", "NewSecretPass2", currentUserId: user.Id);
        successChange.Should().BeTrue();

        var authWithNew = await _service.AuthenticateAsync("SupervisorAlice", "NewSecretPass2");
        authWithNew.Should().NotBeNull();

        var authWithOld = await _service.AuthenticateAsync("SupervisorAlice", "InitialPass1");
        authWithOld.Should().BeNull();
    }

    [Fact]
    public void HasRole_ValidatesHierarchyAccurately()
    {
        var op = new User { Role = UserRole.Operator, IsActive = true };
        var sup = new User { Role = UserRole.Supervisor, IsActive = true };
        var admin = new User { Role = UserRole.Admin, IsActive = true };
        var inactive = new User { Role = UserRole.Admin, IsActive = false };

        // Operator check: Operator, Supervisor, Admin all pass
        _service.HasRole(op, UserRole.Operator).Should().BeTrue();
        _service.HasRole(sup, UserRole.Operator).Should().BeTrue();
        _service.HasRole(admin, UserRole.Operator).Should().BeTrue();

        // Supervisor check: Operator fails, Supervisor and Admin pass
        _service.HasRole(op, UserRole.Supervisor).Should().BeFalse();
        _service.HasRole(sup, UserRole.Supervisor).Should().BeTrue();
        _service.HasRole(admin, UserRole.Supervisor).Should().BeTrue();

        // Admin check: Operator and Supervisor fail, Admin passes
        _service.HasRole(op, UserRole.Admin).Should().BeFalse();
        _service.HasRole(sup, UserRole.Admin).Should().BeFalse();
        _service.HasRole(admin, UserRole.Admin).Should().BeTrue();

        // Inactive users always fail
        _service.HasRole(inactive, UserRole.Operator).Should().BeFalse();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }
}
