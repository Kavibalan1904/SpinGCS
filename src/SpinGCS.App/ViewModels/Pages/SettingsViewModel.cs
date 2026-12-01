using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.Application.Security;
using SpinGCS.Application.Services;
using SpinGCS.Domain.Common;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;

namespace SpinGCS.App.ViewModels.Pages;

public partial class SettingsViewModel : ViewModelBase
{
    private readonly IAuthService _authService;
    private readonly IDatabaseBackupService _backupService;
    private readonly IAppSessionService _sessionService;
    private readonly IUserPreferencesService? _userPreferences;

    public override string Title => "Application Settings & Administration";

    [ObservableProperty]
    private ObservableCollection<User> _users = [];

    [ObservableProperty]
    private string _newUsername = string.Empty;

    [ObservableProperty]
    private string _newPassword = string.Empty;

    [ObservableProperty]
    private UserRole _newRole = UserRole.Operator;

    [ObservableProperty]
    private bool _newCanCalibrate;

    [ObservableProperty]
    private bool _newCanManageParts;

    [ObservableProperty]
    private bool _newCanManageDevices;

    [ObservableProperty]
    private bool _newCanExportReports = true;

    [ObservableProperty]
    private bool _newCanViewAudit;

    [ObservableProperty]
    private bool _newCanManageSettings;

    partial void OnNewRoleChanged(UserRole value)
    {
        if (value == UserRole.Admin)
        {
            NewCanCalibrate = false;
            NewCanManageParts = true;
            NewCanManageDevices = true;
            NewCanExportReports = true;
            NewCanViewAudit = true;
            NewCanManageSettings = true;
        }
        else if (value == UserRole.Supervisor)
        {
            NewCanCalibrate = false;
            NewCanManageParts = true;
            NewCanManageDevices = false;
            NewCanExportReports = true;
            NewCanViewAudit = true;
            NewCanManageSettings = false;
        }
        else
        {
            NewCanCalibrate = false;
            NewCanManageParts = false;
            NewCanManageDevices = false;
            NewCanExportReports = true;
            NewCanViewAudit = false;
            NewCanManageSettings = false;
        }
    }

    public UserRole[] AvailableRoles => IsDeveloper
        ? [UserRole.Operator, UserRole.Supervisor, UserRole.Admin]
        : [UserRole.Operator, UserRole.Supervisor];

    // Login / Switch User & Change Password
    [ObservableProperty]
    private string _currentUserDisplay = "Administrator (Admin)";

    [ObservableProperty]
    private string _loginUsername = string.Empty;

    [ObservableProperty]
    private string _loginPassword = string.Empty;

    [ObservableProperty]
    private string _oldPassword = string.Empty;

    [ObservableProperty]
    private string _newAccountPassword = string.Empty;

    // Global Measurement Defaults
    public int[] AvailableDecimalPlaces { get; } = [0, 1, 2, 3, 4, 5, 6];
    public string[] AvailableUnits { get; } = ["mm", "cm", "um", "in"];
    public string[] AvailableDisplayModes { get; } = ["Column", "Vertical", "Dro", "Horizontal", "Dial"];
    public int[] AvailableExpiryDays { get; } = [30, 90, 180, 365];

    [ObservableProperty]
    private int _defaultDecimalPlaces = 3;

    [ObservableProperty]
    private string _defaultUnits = "mm";

    [ObservableProperty]
    private string _defaultShift = "Shift 1";

    [ObservableProperty]
    private string _defaultDisplayMode = "Column";

    // Calibration & SPC Policies
    [ObservableProperty]
    private int _calibrationExpiryDays = 180;

    [ObservableProperty]
    private bool _autoBackupOnExit;

    [ObservableProperty]
    private bool _rejectAlertEnabled = true;

    // Database Diagnostics
    [ObservableProperty]
    private string _databasePath = string.Empty;

    [ObservableProperty]
    private string _databaseSizeText = string.Empty;

    [ObservableProperty]
    private string _backupStatus = string.Empty;

    [ObservableProperty]
    private string _lastBackupPath = string.Empty;

    [ObservableProperty]
    private string _integrityStatus = "Not Checked";

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private string _sessionStatusMessage = string.Empty;

    [ObservableProperty]
    private bool _isSessionStatusError;

    [ObservableProperty]
    private bool _isLoading;

    public bool IsAdmin => _sessionService.IsAdmin;
    public bool IsDeveloper => _sessionService.IsDeveloper;
    public bool CanCalibrate => _sessionService.HasPermission(PermissionKind.Calibrate);
    public bool CanManageSettings => _sessionService.HasPermission(PermissionKind.ManageSettings);
    public bool CanSeeDefaultsSection => CanManageSettings || CanCalibrate;

    public SettingsViewModel(
        IAuthService authService,
        IDatabaseBackupService backupService,
        IAppSessionService sessionService,
        IUserPreferencesService? userPreferences = null)
    {
        _authService = authService;
        _backupService = backupService;
        _sessionService = sessionService;
        _userPreferences = userPreferences;

        _sessionService.CurrentUserChanged += (_, _) => RefreshSessionDisplay();
        RefreshSessionDisplay();
        LoadPreferences();
        RefreshDatabaseDiagnostics();
        _ = LoadUsersAsync();
    }

    private void RefreshSessionDisplay()
    {
        var u = _sessionService.CurrentUser;
        if (u == null)
        {
            CurrentUserDisplay = "Not Logged In";
        }
        else if (_sessionService.IsDeveloper)
        {
            CurrentUserDisplay = $"{u.Name} (Super Admin)";
        }
        else
        {
            CurrentUserDisplay = $"{u.Name} ({u.Role})";
        }
        OnPropertyChanged(nameof(IsAdmin));
        OnPropertyChanged(nameof(IsDeveloper));
        OnPropertyChanged(nameof(AvailableRoles));
        if (!IsDeveloper && NewRole == UserRole.Admin)
        {
            NewRole = UserRole.Operator;
        }
        OnPropertyChanged(nameof(CanCalibrate));
        OnPropertyChanged(nameof(CanManageSettings));
        OnPropertyChanged(nameof(CanSeeDefaultsSection));
    }

    private void LoadPreferences()
    {
        if (_userPreferences == null) return;
        var prefs = _userPreferences.Current;
        DefaultDecimalPlaces = Math.Clamp(prefs.DecimalPlaces, 0, 6);
        DefaultUnits = string.IsNullOrWhiteSpace(prefs.DefaultUnits) ? "mm" : prefs.DefaultUnits;
        DefaultShift = string.IsNullOrWhiteSpace(prefs.SelectedShift) ? "Shift 1" : prefs.SelectedShift;
        DefaultDisplayMode = string.IsNullOrWhiteSpace(prefs.MeasureDisplayMode) ? "Column" : prefs.MeasureDisplayMode;
        CalibrationExpiryDays = prefs.CalibrationExpiryDays > 0 ? prefs.CalibrationExpiryDays : 180;
        AutoBackupOnExit = prefs.AutoBackupOnExit;
        RejectAlertEnabled = prefs.RejectAlertEnabled;
    }

    private void RefreshDatabaseDiagnostics()
    {
        string dbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "spingcs.db");
        DatabasePath = dbPath;
        if (File.Exists(dbPath))
        {
            long bytes = new FileInfo(dbPath).Length;
            DatabaseSizeText = bytes >= 1024 * 1024
                ? $"{(bytes / (1024.0 * 1024.0)).ToString("F2", CultureInfo.InvariantCulture)} MB"
                : $"{(bytes / 1024.0).ToString("F1", CultureInfo.InvariantCulture)} KB";
        }
        else
        {
            DatabaseSizeText = "Not found";
        }
    }

    [RelayCommand]
    public async Task SwitchUserAsync()
    {
        if (string.IsNullOrWhiteSpace(LoginUsername) || string.IsNullOrWhiteSpace(LoginPassword))
        {
            IsSessionStatusError = true;
            SessionStatusMessage = "Enter username and password to switch user.";
            StatusMessage = SessionStatusMessage;
            return;
        }

        try
        {
            var user = await _authService.AuthenticateAsync(LoginUsername.Trim(), LoginPassword);
            if (user == null)
            {
                IsSessionStatusError = true;
                SessionStatusMessage = "Invalid username or password (or account is inactive).";
                StatusMessage = SessionStatusMessage;
                return;
            }

            _sessionService.SetCurrentUser(user);
            RefreshSessionDisplay();
            LoginPassword = string.Empty;
            IsSessionStatusError = false;
            SessionStatusMessage = $"Signed in as '{user.Name}' ({(_sessionService.IsDeveloper ? "Super Admin" : user.Role.ToString())}).";
            StatusMessage = SessionStatusMessage;
        }
        catch (Exception ex)
        {
            IsSessionStatusError = true;
            SessionStatusMessage = $"Login error: {ex.Message}";
            StatusMessage = SessionStatusMessage;
        }
    }

    [RelayCommand]
    public async Task ChangePasswordAsync()
    {
        var current = _sessionService.CurrentUser;
        if (current == null)
        {
            StatusMessage = "No active user session.";
            return;
        }
        if (string.IsNullOrWhiteSpace(OldPassword) || string.IsNullOrWhiteSpace(NewAccountPassword))
        {
            StatusMessage = "Enter both current password and new password.";
            return;
        }

        try
        {
            bool ok = await _authService.ChangePasswordAsync(current.Id, OldPassword, NewAccountPassword, current.Id);
            if (ok)
            {
                OldPassword = string.Empty;
                NewAccountPassword = string.Empty;
                StatusMessage = $"Password updated for '{current.Name}'.";
            }
            else
            {
                StatusMessage = "Current password is incorrect.";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Password change failed: {ex.Message}";
        }
    }

    [RelayCommand]
    public void SavePreferences()
    {
        if (!CanManageSettings && !CanCalibrate)
        {
            StatusMessage = "Settings or calibration permission is required to save defaults.";
            return;
        }

        _userPreferences?.Update(p =>
        {
            if (CanManageSettings)
            {
                p.DecimalPlaces = Math.Clamp(DefaultDecimalPlaces, 0, 6);
                p.DefaultUnits = DefaultUnits;
                p.SelectedShift = string.IsNullOrWhiteSpace(DefaultShift) ? "Shift 1" : DefaultShift.Trim();
                p.MeasureDisplayMode = DefaultDisplayMode;
                p.AutoBackupOnExit = AutoBackupOnExit;
                p.RejectAlertEnabled = RejectAlertEnabled;
            }
            if (CanCalibrate)
            {
                p.CalibrationExpiryDays = CalibrationExpiryDays;
            }
        });
        StatusMessage = "Global measurement defaults and policies saved.";
    }

    [RelayCommand]
    public void OpenAccessManagement()
    {
        if (!IsAdmin)
        {
            StatusMessage = "Administrator or Developer privileges are required for Access Management.";
            return;
        }

        _ = LoadUsersAsync();
        var window = new Views.AccessManagementWindow(this)
        {
            Owner = System.Windows.Application.Current?.MainWindow
        };
        window.ShowDialog();
    }

    [RelayCommand]
    public async Task LoadUsersAsync()
    {
        IsLoading = true;
        try
        {
            var users = await _authService.GetAllUsersAsync();
            var visibleUsers = users
                .Where(u => !string.Equals(u.Name, "Developer", StringComparison.OrdinalIgnoreCase))
                .ToList();
            Users = new ObservableCollection<User>(visibleUsers);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error loading users: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task CreateUserAsync()
    {
        if (!IsAdmin || _sessionService.CurrentUser == null)
        {
            StatusMessage = "Administrator privileges are required to create users.";
            return;
        }

        if (string.IsNullOrWhiteSpace(NewUsername) || string.IsNullOrWhiteSpace(NewPassword))
        {
            StatusMessage = "Username and password cannot be empty.";
            return;
        }

        int currentUserId = _sessionService.CurrentUser.Id;
        if (!IsDeveloper && NewRole == UserRole.Admin)
        {
            StatusMessage = "Only Developer can create Administrator accounts.";
            return;
        }
        try
        {
            var permissions = new UserPermissionSet(
                NewCanCalibrate,
                NewCanManageParts,
                NewCanManageDevices,
                NewCanExportReports,
                NewCanViewAudit,
                NewCanManageSettings);

            await _authService.CreateUserAsync(NewUsername.Trim(), NewPassword, NewRole, currentUserId, permissions);
            StatusMessage = $"User '{NewUsername}' created successfully.";
            NewUsername = string.Empty;
            NewPassword = string.Empty;
            OnNewRoleChanged(NewRole);
            await LoadUsersAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to create user: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task SaveUserPermissionsAsync(User user)
    {
        if (user == null) return;
        if (!IsAdmin || _sessionService.CurrentUser == null)
        {
            StatusMessage = "Administrator privileges are required to modify user permissions.";
            await LoadUsersAsync();
            return;
        }

        int currentUserId = _sessionService.CurrentUser.Id;
        if (!IsDeveloper && user.Role == UserRole.Admin)
        {
            StatusMessage = "Only Developer can modify Administrator permissions.";
            await LoadUsersAsync();
            return;
        }
        try
        {
            var perms = new UserPermissionSet(
                user.CanCalibrate,
                user.CanManageParts,
                user.CanManageDevices,
                user.CanExportReports,
                user.CanViewAudit,
                user.CanManageSettings);

            bool updated = await _authService.UpdateUserPermissionsAsync(user.Id, perms, currentUserId);
            if (updated)
            {
                if (user.Id == currentUserId)
                {
                    _sessionService.SetCurrentUser(user);
                }
                StatusMessage = $"Permissions updated for '{user.Name}'.";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to update permissions: {ex.Message}";
            await LoadUsersAsync();
        }
    }

    [RelayCommand]
    public async Task ToggleUserActiveAsync(User user)
    {
        if (user == null) return;
        if (!IsAdmin || _sessionService.CurrentUser == null)
        {
            StatusMessage = "Administrator privileges are required to modify users.";
            return;
        }

        int currentUserId = _sessionService.CurrentUser.Id;
        if (!IsDeveloper && user.Role == UserRole.Admin)
        {
            StatusMessage = "Only Developer can activate or deactivate Administrator accounts.";
            return;
        }
        if (user.Id == currentUserId && user.IsActive)
        {
            StatusMessage = "Cannot deactivate the currently logged-in user.";
            return;
        }
        try
        {
            await _authService.SetUserActiveStatusAsync(user.Id, !user.IsActive, currentUserId);
            await LoadUsersAsync();
            StatusMessage = $"User '{user.Name}' status updated.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to update user status: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task RemoveUserAsync(User user)
    {
        if (user == null) return;
        if (!IsAdmin || _sessionService.CurrentUser == null)
        {
            StatusMessage = "Administrator privileges are required to remove users.";
            return;
        }

        int currentUserId = _sessionService.CurrentUser.Id;
        if (!IsDeveloper && user.Role == UserRole.Admin)
        {
            StatusMessage = "Only Developer can remove Administrator accounts.";
            return;
        }
        if (user.Id == currentUserId)
        {
            StatusMessage = "Cannot remove the currently logged-in user.";
            return;
        }
        try
        {
            bool deleted = await _authService.DeleteUserAsync(user.Id, currentUserId);
            if (deleted)
            {
                await LoadUsersAsync();
                StatusMessage = $"User '{user.Name}' removed.";
            }
            else
            {
                StatusMessage = $"User '{user.Name}' was not found.";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to remove user: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task BackupDatabaseNowAsync()
    {
        IsLoading = true;
        try
        {
            string backupDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Backups");
            string path = await _backupService.BackupDatabaseAsync(backupDir);
            LastBackupPath = path;
            BackupStatus = $"Backup completed at {TimeZoneHelper.FormatIstWithZone(DateTime.UtcNow)}";
            StatusMessage = $"Database snapshot saved to: {path}";
        }
        catch (Exception ex)
        {
            BackupStatus = "Backup failed";
            StatusMessage = $"Backup error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task CheckIntegrityAsync()
    {
        IsLoading = true;
        try
        {
            bool ok = await _backupService.VerifyIntegrityAsync();
            IntegrityStatus = ok ? "PRAGMA integrity_check: PASSED (OK)" : "INTEGRITY CHECK FAILED";
            StatusMessage = IntegrityStatus;
        }
        catch (Exception ex)
        {
            IntegrityStatus = "Check error";
            StatusMessage = $"Integrity check error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public void OpenBackupsFolder() => OpenFolder("Backups");

    [RelayCommand]
    public void OpenReportsFolder() => OpenFolder("Reports");

    [RelayCommand]
    public void OpenLogsFolder() => OpenFolder("logs");

    private void OpenFolder(string subFolder)
    {
        try
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, subFolder);
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo
            {
                FileName = dir,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            StatusMessage = $"Unable to open {subFolder} folder: {ex.Message}";
        }
    }
}
