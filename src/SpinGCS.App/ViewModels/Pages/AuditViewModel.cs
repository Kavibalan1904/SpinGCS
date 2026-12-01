using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.Application.Audit;
using SpinGCS.Domain.Entities;

namespace SpinGCS.App.ViewModels.Pages;

public partial class AuditViewModel : ViewModelBase
{
    private readonly IAuditService _auditService;

    public override string Title => "System & Security Audit Log";

    [ObservableProperty]
    private ObservableCollection<AuditEvent> _events = [];

    [ObservableProperty]
    private string _filterEntityType = string.Empty;

    [ObservableProperty]
    private string _filterAction = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    public AuditViewModel(IAuditService auditService)
    {
        _auditService = auditService;
        _ = RefreshEventsAsync();
    }

    [RelayCommand]
    public async Task RefreshEventsAsync()
    {
        IsLoading = true;
        try
        {
            string? entity = string.IsNullOrWhiteSpace(FilterEntityType) ? null : FilterEntityType.Trim();
            string? action = string.IsNullOrWhiteSpace(FilterAction) ? null : FilterAction.Trim();

            var list = await _auditService.QueryAuditEventsAsync(
                entityType: entity,
                action: action,
                limit: 500);

            Events = new ObservableCollection<AuditEvent>(list);
            StatusMessage = $"Loaded {Events.Count} audit records";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error loading audit log: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task ClearFiltersAsync()
    {
        FilterEntityType = string.Empty;
        FilterAction = string.Empty;
        await RefreshEventsAsync();
    }
}
