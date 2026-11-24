using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;

namespace SpinGCS.Application.Security;

public interface IAuthService
{
    Task<User?> AuthenticateAsync(string username, string password, CancellationToken ct = default);
    Task<User> CreateUserAsync(string username, string password, UserRole role, int currentUserId, CancellationToken ct = default);
    Task<bool> ChangePasswordAsync(int userId, string oldPassword, string newPassword, int currentUserId, CancellationToken ct = default);
    Task<bool> SetUserActiveStatusAsync(int userId, bool isActive, int currentUserId, CancellationToken ct = default);
    Task<IReadOnlyList<User>> GetAllUsersAsync(CancellationToken ct = default);
    bool HasRole(User? user, UserRole minimumRole);
}
