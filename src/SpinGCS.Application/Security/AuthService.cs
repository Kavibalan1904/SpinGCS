using System.Text.Json;
using Microsoft.Extensions.Logging;
using SpinGCS.Application.Common.Interfaces;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;

namespace SpinGCS.Application.Security;

public class AuthService : IAuthService
{
    private readonly IUnitOfWork _uow;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IUnitOfWork uow,
        IPasswordHasher passwordHasher,
        ILogger<AuthService> logger)
    {
        _uow = uow;
        _passwordHasher = passwordHasher;
        _logger = logger;
    }

    public async Task<User?> AuthenticateAsync(string username, string password, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            return null;

        var users = await _uow.Users.FindAsync(u => u.Name == username && u.IsActive, ct);
        var user = users.Count > 0 ? users[0] : null;

        if (user == null)
        {
            _logger.LogWarning("Authentication failed: User {Username} not found or inactive", username);
            await LogAuthAuditAsync(0, "LoginFailed", 0, new { Username = username, Reason = "UserNotFoundOrInactive" }, ct);
            return null;
        }

        if (!_passwordHasher.VerifyPassword(password, user.PasswordHash))
        {
            _logger.LogWarning("Authentication failed: Incorrect password for user {Username}", username);
            await LogAuthAuditAsync(user.Id, "LoginFailed", user.Id, new { Username = username, Reason = "InvalidPassword" }, ct);
            return null;
        }

        await LogAuthAuditAsync(user.Id, "LoginSuccess", user.Id, new { user.Name, user.Role }, ct);
        _logger.LogInformation("User {Username} (Role: {Role}) authenticated successfully", user.Name, user.Role);
        return user;
    }

    private async Task LogAuthAuditAsync(int userId, string action, int entityId, object details, CancellationToken ct)
    {
        await _uow.Audit.LogAsync(new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = userId,
            Action = action,
            EntityType = nameof(User),
            EntityId = entityId,
            BeforeJson = null,
            AfterJson = JsonSerializer.Serialize(details)
        }, ct);
        await _uow.SaveChangesAsync(ct);
    }

    private static bool IsDeveloperUser(User? user) =>
        user != null && string.Equals(user.Name, "Developer", StringComparison.OrdinalIgnoreCase);

    private async Task<User> EnsureAdminAsync(int currentUserId, CancellationToken ct)
    {
        var actor = await _uow.Users.GetByIdAsync(currentUserId, ct);
        if (actor == null || (!HasRole(actor, UserRole.Admin) && !IsDeveloperUser(actor)))
        {
            throw new UnauthorizedAccessException("Administrator privileges are required for this operation.");
        }
        return actor;
    }

    private async Task EnsureCanManageTargetUserAsync(User target, int currentUserId, CancellationToken ct)
    {
        var actor = await EnsureAdminAsync(currentUserId, ct);
        if (IsDeveloperUser(target) && !IsDeveloperUser(actor))
        {
            throw new UnauthorizedAccessException("The Developer account cannot be modified by other users.");
        }
        if (target.Role == UserRole.Admin && !IsDeveloperUser(actor))
        {
            throw new UnauthorizedAccessException("Only Developer can modify Administrator accounts.");
        }
    }

    public Task<User> CreateUserAsync(string username, string password, UserRole role, int currentUserId, CancellationToken ct = default)
    {
        var defaultPermissions = new UserPermissionSet(
            CanCalibrate: false,
            CanManageParts: role is UserRole.Supervisor or UserRole.Admin,
            CanManageDevices: role == UserRole.Admin,
            CanExportReports: true,
            CanViewAudit: role is UserRole.Supervisor or UserRole.Admin,
            CanManageSettings: role == UserRole.Admin);

        return CreateUserAsync(username, password, role, currentUserId, defaultPermissions, ct);
    }

    public async Task<User> CreateUserAsync(string username, string password, UserRole role, int currentUserId, UserPermissionSet permissions, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        var allUsers = await _uow.Users.GetAllAsync(ct);
        if (allUsers.Count > 0)
        {
            var actor = await EnsureAdminAsync(currentUserId, ct);
            if (role == UserRole.Admin && !IsDeveloperUser(actor))
            {
                throw new UnauthorizedAccessException("Only Developer can create Administrator accounts.");
            }
            if (permissions.CanCalibrate && !IsDeveloperUser(actor))
            {
                throw new UnauthorizedAccessException("Only Developer can grant Calibration permission.");
            }
        }

        bool nameExists = allUsers.Any(u => string.Equals(u.Name, username, StringComparison.OrdinalIgnoreCase));
        if (nameExists || string.Equals(username, "Developer", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"User with name '{username}' already exists or is reserved.");
        }

        string hash = _passwordHasher.HashPassword(password);
        var user = new User
        {
            Name = username,
            Role = role,
            PasswordHash = hash,
            IsActive = true,
            CanCalibrate = permissions.CanCalibrate,
            CanManageParts = permissions.CanManageParts,
            CanManageDevices = permissions.CanManageDevices,
            CanExportReports = permissions.CanExportReports,
            CanViewAudit = permissions.CanViewAudit,
            CanManageSettings = permissions.CanManageSettings
        };

        await _uow.Users.AddAsync(user, ct);
        await _uow.SaveChangesAsync(ct);

        await _uow.Audit.LogAsync(new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = currentUserId,
            Action = "CreateUser",
            EntityType = nameof(User),
            EntityId = user.Id,
            BeforeJson = null,
            AfterJson = JsonSerializer.Serialize(new
            {
                user.Name,
                user.Role,
                user.IsActive,
                user.CanCalibrate,
                user.CanManageParts,
                user.CanManageDevices,
                user.CanExportReports,
                user.CanViewAudit,
                user.CanManageSettings
            })
        }, ct);

        await _uow.SaveChangesAsync(ct);
        _logger.LogInformation("Created new user {Username} with role {Role} by user ID {UserId}", username, role, currentUserId);
        return user;
    }

    public async Task<bool> UpdateUserPermissionsAsync(int userId, UserPermissionSet permissions, int currentUserId, CancellationToken ct = default)
    {
        var actor = await EnsureAdminAsync(currentUserId, ct);

        var user = await _uow.Users.GetByIdAsync(userId, ct);
        if (user == null) return false;

        await EnsureCanManageTargetUserAsync(user, currentUserId, ct);

        if (permissions.CanCalibrate != user.CanCalibrate && !IsDeveloperUser(actor))
        {
            throw new UnauthorizedAccessException("Only Developer can grant or revoke Calibration permission.");
        }

        var before = new
        {
            user.CanCalibrate,
            user.CanManageParts,
            user.CanManageDevices,
            user.CanExportReports,
            user.CanViewAudit,
            user.CanManageSettings
        };

        var effectivePerms = IsDeveloperUser(user) ? UserPermissionSet.All : permissions;
        user.CanCalibrate = effectivePerms.CanCalibrate;
        user.CanManageParts = effectivePerms.CanManageParts;
        user.CanManageDevices = effectivePerms.CanManageDevices;
        user.CanExportReports = effectivePerms.CanExportReports;
        user.CanViewAudit = effectivePerms.CanViewAudit;
        user.CanManageSettings = effectivePerms.CanManageSettings;
        user.UpdatedAtUtc = DateTime.UtcNow;

        await _uow.Users.UpdateAsync(user, ct);
        await _uow.Audit.LogAsync(new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = currentUserId,
            Action = "UpdateUserPermissions",
            EntityType = nameof(User),
            EntityId = userId,
            BeforeJson = JsonSerializer.Serialize(before),
            AfterJson = JsonSerializer.Serialize(effectivePerms)
        }, ct);

        await _uow.SaveChangesAsync(ct);
        _logger.LogInformation("Updated permissions for user {Username} (ID: {UserId}) by user ID {CurrentUserId}", user.Name, userId, currentUserId);
        return true;
    }

    public async Task<bool> ChangePasswordAsync(int userId, string oldPassword, string newPassword, int currentUserId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newPassword);

        if (currentUserId != userId)
        {
            await EnsureAdminAsync(currentUserId, ct);
        }

        var user = await _uow.Users.GetByIdAsync(userId, ct);
        if (user == null) return false;

        if (currentUserId != userId || IsDeveloperUser(user) || user.Role == UserRole.Admin)
        {
            // Users can change their own password; managing other users or Admin/Developer requires hierarchy check
            if (currentUserId != userId)
            {
                await EnsureCanManageTargetUserAsync(user, currentUserId, ct);
            }
        }

        // If user is changing own password, old password must match; Admin can reset directly
        if (currentUserId == userId && !_passwordHasher.VerifyPassword(oldPassword, user.PasswordHash))
        {
            _logger.LogWarning("Password change rejected for user ID {UserId}: Old password does not match", userId);
            return false;
        }

        user.PasswordHash = _passwordHasher.HashPassword(newPassword);
        await _uow.Users.UpdateAsync(user, ct);

        await _uow.Audit.LogAsync(new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = currentUserId,
            Action = "ChangePassword",
            EntityType = nameof(User),
            EntityId = userId,
            BeforeJson = null,
            AfterJson = JsonSerializer.Serialize(new { user.Name, Action = "PasswordUpdated" })
        }, ct);

        await _uow.SaveChangesAsync(ct);
        _logger.LogInformation("Password updated for user ID {UserId} by operator {CurrentUserId}", userId, currentUserId);
        return true;
    }

    public async Task<bool> SetUserActiveStatusAsync(int userId, bool isActive, int currentUserId, CancellationToken ct = default)
    {
        var actor = await EnsureAdminAsync(currentUserId, ct);

        var user = await _uow.Users.GetByIdAsync(userId, ct);
        if (user == null) return false;

        await EnsureCanManageTargetUserAsync(user, currentUserId, ct);

        user.IsActive = isActive;
        await _uow.Users.UpdateAsync(user, ct);

        await _uow.Audit.LogAsync(new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = currentUserId,
            Action = isActive ? "ActivateUser" : "DeactivateUser",
            EntityType = nameof(User),
            EntityId = userId,
            BeforeJson = null,
            AfterJson = JsonSerializer.Serialize(new { user.Name, user.IsActive })
        }, ct);

        await _uow.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> DeleteUserAsync(int userId, int currentUserId, CancellationToken ct = default)
    {
        await EnsureAdminAsync(currentUserId, ct);

        if (userId == currentUserId)
            throw new InvalidOperationException("Cannot remove the currently logged-in user.");

        var user = await _uow.Users.GetByIdAsync(userId, ct);
        if (user == null) return false;

        if (currentUserId != userId || IsDeveloperUser(user) || user.Role == UserRole.Admin)
        {
            // Users can change their own password; managing other users or Admin/Developer requires hierarchy check
            if (currentUserId != userId)
            {
                await EnsureCanManageTargetUserAsync(user, currentUserId, ct);
            }
        }

        if (user.Role == UserRole.Admin && user.IsActive)
        {
            var otherAdmins = await _uow.Users.FindAsync(u => u.Role == UserRole.Admin && u.IsActive && u.Id != userId, ct);
            if (otherAdmins.Count == 0)
                throw new InvalidOperationException("Cannot remove the last active Admin account.");
        }

        await _uow.Users.SoftDeleteAsync(userId, ct);
        await _uow.Audit.LogAsync(new AuditEvent
        {
            TimestampUtc = DateTime.UtcNow,
            UserId = currentUserId,
            Action = "DeleteUser",
            EntityType = nameof(User),
            EntityId = userId,
            BeforeJson = JsonSerializer.Serialize(new { user.Name, user.Role, user.IsActive }),
            AfterJson = null
        }, ct);

        await _uow.SaveChangesAsync(ct);
        _logger.LogInformation("Removed user {Username} (ID: {UserId}) by operator {CurrentUserId}", user.Name, userId, currentUserId);
        return true;
    }

    public async Task<IReadOnlyList<User>> GetAllUsersAsync(CancellationToken ct = default)
    {
        return await _uow.Users.GetAllAsync(ct);
    }

    public bool HasRole(User? user, UserRole minimumRole)
    {
        if (user == null || !user.IsActive) return false;

        return minimumRole switch
        {
            UserRole.Operator => true, // Operator, Supervisor, Admin all satisfy Operator
            UserRole.Supervisor => user.Role is UserRole.Supervisor or UserRole.Admin,
            UserRole.Admin => user.Role is UserRole.Admin,
            _ => false
        };
    }

    public bool HasPermission(User? user, PermissionKind permission)
    {
        if (user == null || !user.IsActive) return false;
        if (IsDeveloperUser(user)) return true;

        return permission switch
        {
            PermissionKind.Calibrate => user.CanCalibrate,
            PermissionKind.ManageParts => user.CanManageParts,
            PermissionKind.ManageDevices => user.CanManageDevices,
            PermissionKind.ExportReports => user.CanExportReports,
            PermissionKind.ViewAudit => user.CanViewAudit,
            PermissionKind.ManageSettings => user.CanManageSettings,
            _ => false
        };
    }
}
