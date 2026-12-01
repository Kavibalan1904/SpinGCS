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
        var admin = await _service.CreateUserAsync("AdminUser", "AdminPass1", UserRole.Admin, currentUserId: 1);
        var user = await _service.CreateUserAsync("OperatorBob", "P@ss123", UserRole.Operator, currentUserId: admin.Id);

        var authenticated = await _service.AuthenticateAsync("OperatorBob", "P@ss123");
        authenticated.Should().NotBeNull();
        authenticated!.Id.Should().Be(user.Id);
        authenticated.Role.Should().Be(UserRole.Operator);

        // Wrong password fails
        var wrongPass = await _service.AuthenticateAsync("OperatorBob", "WrongPass");
        wrongPass.Should().BeNull();

        // Inactive user fails
        await _service.SetUserActiveStatusAsync(user.Id, false, currentUserId: admin.Id);
        var inactive = await _service.AuthenticateAsync("OperatorBob", "P@ss123");
        inactive.Should().BeNull();
    }

    [Fact]
    public async Task CreateUserAsync_DuplicateUsername_ThrowsInvalidOperationException()
    {
        var admin = await _service.CreateUserAsync("AdminUser", "AdminPass1", UserRole.Admin, currentUserId: 1);
        await _service.CreateUserAsync("UniqueUser", "P@ss123", UserRole.Supervisor, currentUserId: admin.Id);

        var act = async () => await _service.CreateUserAsync("UniqueUser", "AnotherPass", UserRole.Operator, currentUserId: admin.Id);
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

    [Fact]
    public async Task NonAdminUser_CannotManageUsers_ThrowsUnauthorizedAccessException()
    {
        var admin = await _service.CreateUserAsync("AdminUser", "AdminPass1", UserRole.Admin, currentUserId: 1);
        var op = await _service.CreateUserAsync("OperatorBob", "P@ss123", UserRole.Operator, currentUserId: admin.Id);

        var createAct = async () => await _service.CreateUserAsync("AnotherUser", "P@ss123", UserRole.Operator, currentUserId: op.Id);
        await createAct.Should().ThrowAsync<UnauthorizedAccessException>();

        var toggleAct = async () => await _service.SetUserActiveStatusAsync(admin.Id, false, currentUserId: op.Id);
        await toggleAct.Should().ThrowAsync<UnauthorizedAccessException>();

        var deleteAct = async () => await _service.DeleteUserAsync(admin.Id, currentUserId: op.Id);
        await deleteAct.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task CreateUserWithPermissions_And_UpdateUserPermissions_WorksForAdminAndDeveloper()
    {
        var admin = await _service.CreateUserAsync("AdminUser", "AdminPass1", UserRole.Admin, currentUserId: 1);

        // Neither Operator nor Admin has calibration permission by default
        var opDefault = await _service.CreateUserAsync("OpDefault", "Pass123!", UserRole.Operator, currentUserId: admin.Id);
        _service.HasPermission(opDefault, PermissionKind.Calibrate).Should().BeFalse();
        _service.HasPermission(admin, PermissionKind.Calibrate).Should().BeFalse();

        // Admin can grant non-calibration permissions (Parts, Reports) at creation time
        var customPerms = new UserPermissionSet(
            CanCalibrate: false,
            CanManageParts: true,
            CanManageDevices: false,
            CanExportReports: true,
            CanViewAudit: false,
            CanManageSettings: false);
        var opParts = await _service.CreateUserAsync("OpParts", "Pass123!", UserRole.Operator, currentUserId: admin.Id, customPerms);
        _service.HasPermission(opParts, PermissionKind.Calibrate).Should().BeFalse();
        _service.HasPermission(opParts, PermissionKind.ManageParts).Should().BeTrue();
        _service.HasPermission(opParts, PermissionKind.ManageDevices).Should().BeFalse();
        _service.HasPermission(opParts, PermissionKind.ManageSettings).Should().BeFalse();

        // Non-Developer Admin cannot grant Calibration permission
        var adminGrantCalAct = async () => await _service.UpdateUserPermissionsAsync(
            opDefault.Id,
            new UserPermissionSet(CanCalibrate: true),
            currentUserId: admin.Id);
        await adminGrantCalAct.Should().ThrowAsync<UnauthorizedAccessException>();

        // Admin can update non-calibration permissions later
        bool updated = await _service.UpdateUserPermissionsAsync(
            opDefault.Id,
            new UserPermissionSet(CanManageParts: true, CanManageDevices: true),
            currentUserId: admin.Id);
        updated.Should().BeTrue();
        _service.HasPermission(opDefault, PermissionKind.ManageParts).Should().BeTrue();
        _service.HasPermission(opDefault, PermissionKind.ManageDevices).Should().BeTrue();

        // Non-admin cannot update permissions
        var nonAdminAct = async () => await _service.UpdateUserPermissionsAsync(opDefault.Id, UserPermissionSet.All, currentUserId: opParts.Id);
        await nonAdminAct.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task DatabaseInitializer_SeedsDeveloperUserWithStrongPasswordAndAllPermissions()
    {
        await DatabaseInitializer.InitializeAsync(_db);

        var dev = await _service.AuthenticateAsync("Developer", "Dev@SpinGcs#2026!");
        dev.Should().NotBeNull();
        dev!.Role.Should().Be(UserRole.Admin);
        dev.IsActive.Should().BeTrue();
        _service.HasPermission(dev, PermissionKind.Calibrate).Should().BeTrue();
        _service.HasPermission(dev, PermissionKind.ManageSettings).Should().BeTrue();

        var admin = await _service.AuthenticateAsync("Administrator", "admin");
        admin.Should().NotBeNull();
        _service.HasPermission(admin, PermissionKind.Calibrate).Should().BeFalse();

        var defaultOp = await _service.AuthenticateAsync("Operator", "operator");
        defaultOp.Should().NotBeNull();
        defaultOp!.Role.Should().Be(UserRole.Operator);
        _service.HasPermission(defaultOp, PermissionKind.Calibrate).Should().BeFalse();
        _service.HasPermission(defaultOp, PermissionKind.ManageSettings).Should().BeFalse();

        // Admin has control over Operator (non-calibration permissions)
        bool opUpdated = await _service.UpdateUserPermissionsAsync(
            defaultOp.Id,
            new UserPermissionSet(CanManageParts: true, CanExportReports: true),
            currentUserId: admin!.Id);
        opUpdated.Should().BeTrue();
        _service.HasPermission(defaultOp, PermissionKind.ManageParts).Should().BeTrue();

        // Developer can grant Calibration permission to Administrator or Operator
        bool devGranted = await _service.UpdateUserPermissionsAsync(
            admin.Id,
            UserPermissionSet.All,
            currentUserId: dev.Id);
        devGranted.Should().BeTrue();
        _service.HasPermission(admin, PermissionKind.Calibrate).Should().BeTrue();

        // Admin cannot create another Admin account
        var adminCreateAdminAct = async () => await _service.CreateUserAsync("SecondAdmin", "Pass123!", UserRole.Admin, currentUserId: admin.Id);
        await adminCreateAdminAct.Should().ThrowAsync<UnauthorizedAccessException>();

        // Administrator cannot modify, deactivate, or delete Developer
        var modifyDevAct = async () => await _service.UpdateUserPermissionsAsync(dev.Id, UserPermissionSet.All, currentUserId: admin.Id);
        await modifyDevAct.Should().ThrowAsync<UnauthorizedAccessException>();

        var deactivateDevAct = async () => await _service.SetUserActiveStatusAsync(dev.Id, false, currentUserId: admin.Id);
        await deactivateDevAct.Should().ThrowAsync<UnauthorizedAccessException>();

        var deleteDevAct = async () => await _service.DeleteUserAsync(dev.Id, currentUserId: admin.Id);
        await deleteDevAct.Should().ThrowAsync<UnauthorizedAccessException>();

        // Developer can re-activate Administrator if Administrator was deactivated
        await _service.SetUserActiveStatusAsync(admin!.Id, false, currentUserId: dev.Id);
        (await _service.AuthenticateAsync("Administrator", "admin")).Should().BeNull();

        await _service.SetUserActiveStatusAsync(admin.Id, true, currentUserId: dev.Id);
        (await _service.AuthenticateAsync("Administrator", "admin")).Should().NotBeNull();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }
}
