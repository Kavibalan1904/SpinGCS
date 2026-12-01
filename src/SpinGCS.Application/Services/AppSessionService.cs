using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;

namespace SpinGCS.Application.Services;

public interface IAppSessionService
{
    User? CurrentUser { get; }
    bool IsAuthenticated { get; }
    bool IsAdmin { get; }
    bool IsDeveloper { get; }
    event EventHandler? CurrentUserChanged;
    void SetCurrentUser(User user);
    void ClearSession();
    bool HasPermission(PermissionKind permission);
}

public class AppSessionService : IAppSessionService
{
    public User? CurrentUser { get; private set; }
    public bool IsAuthenticated => CurrentUser != null;
    public bool IsDeveloper => CurrentUser?.IsActive == true &&
        string.Equals(CurrentUser.Name, "Developer", StringComparison.OrdinalIgnoreCase);
    public bool IsAdmin => CurrentUser?.IsActive == true &&
        (CurrentUser.Role == UserRole.Admin || IsDeveloper);
    public event EventHandler? CurrentUserChanged;

    public AppSessionService()
    {
        // Default session for development / initial launch: Administrator (calibration disabled unless granted by Developer)
        CurrentUser = new User
        {
            Id = 1,
            Name = "Administrator",
            Role = UserRole.Admin,
            IsActive = true,
            CanCalibrate = false,
            CanManageParts = true,
            CanManageDevices = true,
            CanExportReports = true,
            CanViewAudit = true,
            CanManageSettings = true
        };
    }

    public void SetCurrentUser(User user)
    {
        CurrentUser = user;
        CurrentUserChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ClearSession()
    {
        CurrentUser = null;
        CurrentUserChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool HasPermission(PermissionKind permission)
    {
        if (CurrentUser == null || !CurrentUser.IsActive) return false;
        if (IsDeveloper) return true;

        return permission switch
        {
            PermissionKind.Calibrate => CurrentUser.CanCalibrate,
            PermissionKind.ManageParts => CurrentUser.CanManageParts,
            PermissionKind.ManageDevices => CurrentUser.CanManageDevices,
            PermissionKind.ExportReports => CurrentUser.CanExportReports,
            PermissionKind.ViewAudit => CurrentUser.CanViewAudit,
            PermissionKind.ManageSettings => CurrentUser.CanManageSettings,
            _ => false
        };
    }
}
