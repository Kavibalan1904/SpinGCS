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
            return null;
        }

        if (!_passwordHasher.VerifyPassword(password, user.PasswordHash))
        {
            _logger.LogWarning("Authentication failed: Incorrect password for user {Username}", username);
            return null;
        }

        _logger.LogInformation("User {Username} (Role: {Role}) authenticated successfully", user.Name, user.Role);
        return user;
    }

    public async Task<User> CreateUserAsync(string username, string password, UserRole role, int currentUserId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        var existing = await _uow.Users.FindAsync(u => u.Name == username, ct);
        if (existing.Count > 0)
        {
            throw new InvalidOperationException($"User with name '{username}' already exists.");
        }

        string hash = _passwordHasher.HashPassword(password);
        var user = new User
        {
            Name = username,
            Role = role,
            PasswordHash = hash,
            IsActive = true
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
            AfterJson = JsonSerializer.Serialize(new { user.Name, user.Role, user.IsActive })
        }, ct);

        await _uow.SaveChangesAsync(ct);
        _logger.LogInformation("Created new user {Username} with role {Role} by user ID {UserId}", username, role, currentUserId);
        return user;
    }

    public async Task<bool> ChangePasswordAsync(int userId, string oldPassword, string newPassword, int currentUserId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newPassword);

        var user = await _uow.Users.GetByIdAsync(userId, ct);
        if (user == null) return false;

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
        var user = await _uow.Users.GetByIdAsync(userId, ct);
        if (user == null) return false;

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
}
