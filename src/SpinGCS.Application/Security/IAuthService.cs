using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;

namespace SpinGCS.Application.Security;

public record UserPermissionSet(
    bool CanCalibrate = false,
    bool CanManageParts = false,
    bool CanManageDevices = false,
    bool CanExportReports = false,
    bool CanViewAudit = false,
    bool CanManageSettings = false)
{
    public static UserPermissionSet All => new(true, true, true, true, true, true);
}

public interface IAuthService
{
    Task<User?> AuthenticateAsync(string username, string password, CancellationToken ct = default);
    Task<User> CreateUserAsync(string username, string password, UserRole role, int currentUserId, CancellationToken ct = default);
    Task<User> CreateUserAsync(string username, string password, UserRole role, int currentUserId, UserPermissionSet permissions, CancellationToken ct = default);
    Task<bool> UpdateUserPermissionsAsync(int userId, UserPermissionSet permissions, int currentUserId, CancellationToken ct = default);
    Task<bool> ChangePasswordAsync(int userId, string oldPassword, string newPassword, int currentUserId, CancellationToken ct = default);
    Task<bool> SetUserActiveStatusAsync(int userId, bool isActive, int currentUserId, CancellationToken ct = default);
    Task<bool> DeleteUserAsync(int userId, int currentUserId, CancellationToken ct = default);
    Task<IReadOnlyList<User>> GetAllUsersAsync(CancellationToken ct = default);
    bool HasRole(User? user, UserRole minimumRole);
    bool HasPermission(User? user, PermissionKind permission);
}
