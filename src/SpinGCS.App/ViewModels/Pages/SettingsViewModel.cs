using System.Collections.ObjectModel;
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
    private string _backupStatus = string.Empty;

    [ObservableProperty]
    private string _lastBackupPath = string.Empty;

    [ObservableProperty]
    private string _integrityStatus = "Not Checked";

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    public bool IsAdmin => _sessionService.CurrentUser?.Role == UserRole.Admin;

    public SettingsViewModel(
        IAuthService authService,
        IDatabaseBackupService backupService,
        IAppSessionService sessionService)
    {
        _authService = authService;
        _backupService = backupService;
        _sessionService = sessionService;
    }

    [RelayCommand]
    public async Task LoadUsersAsync()
    {
        IsLoading = true;
        try
        {
            var users = await _authService.GetAllUsersAsync();
            Users = new ObservableCollection<User>(users);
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
        if (string.IsNullOrWhiteSpace(NewUsername) || string.IsNullOrWhiteSpace(NewPassword))
        {
            StatusMessage = "Username and password cannot be empty.";
            return;
        }

        int currentUserId = _sessionService.CurrentUser?.Id ?? 1;
        try
        {
            await _authService.CreateUserAsync(NewUsername.Trim(), NewPassword, NewRole, currentUserId);
            StatusMessage = $"User '{NewUsername}' created successfully.";
            NewUsername = string.Empty;
            NewPassword = string.Empty;
            await LoadUsersAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to create user: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task ToggleUserActiveAsync(User user)
    {
        if (user == null) return;
        int currentUserId = _sessionService.CurrentUser?.Id ?? 1;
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
}
