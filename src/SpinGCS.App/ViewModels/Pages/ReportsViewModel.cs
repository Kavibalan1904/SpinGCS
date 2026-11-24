using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpinGCS.Application.Common.Interfaces;
using SpinGCS.Application.Reports;
using SpinGCS.Application.Services;
using SpinGCS.Domain.Entities;

namespace SpinGCS.App.ViewModels.Pages;

public partial class ReportsViewModel : ViewModelBase
{
    private readonly IReportService _reportService;
    private readonly IUnitOfWork _uow;
    private readonly IAppSessionService _sessionService;

    public override string Title => "Inspection Reports & CSV Export";

    [ObservableProperty]
    private ObservableCollection<Batch> _batches = [];

    [ObservableProperty]
    private Batch? _selectedBatch;

    [ObservableProperty]
    private BatchReportSummary? _summary;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    public ReportsViewModel(
        IReportService reportService,
        IUnitOfWork uow,
        IAppSessionService sessionService)
    {
        _reportService = reportService;
        _uow = uow;
        _sessionService = sessionService;
    }

    [RelayCommand]
    public async Task LoadBatchesAsync()
    {
        IsLoading = true;
        try
        {
            var batches = await _uow.Batches.GetAllAsync();
            Batches = new ObservableCollection<Batch>(batches.OrderByDescending(b => b.StartUtc));
            if (Batches.Count > 0 && SelectedBatch == null)
            {
                SelectedBatch = Batches[0];
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    partial void OnSelectedBatchChanged(Batch? value)
    {
        if (value != null)
        {
            _ = LoadSummaryAsync(value.Id);
        }
    }

    private async Task LoadSummaryAsync(int batchId)
    {
        IsLoading = true;
        try
        {
            Summary = await _reportService.GetBatchSummaryAsync(batchId);
            StatusMessage = $"Loaded summary for Batch #{batchId:D5}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error loading summary: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task GeneratePdfAsync()
    {
        if (SelectedBatch == null) return;
        IsLoading = true;
        try
        {
            var bytes = await _reportService.GenerateBatchPdfReportAsync(SelectedBatch.Id);
            string reportsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Reports");
            Directory.CreateDirectory(reportsDir);
            string filePath = Path.Combine(reportsDir, $"Batch_{SelectedBatch.Id:D5}_{SelectedBatch.Lot}_{DateTime.UtcNow:yyyyMMddHHmmss}.pdf");
            await File.WriteAllBytesAsync(filePath, bytes);
            StatusMessage = $"PDF Certificate generated successfully: {filePath}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to generate PDF: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task ExportCsvAsync()
    {
        if (SelectedBatch == null) return;
        IsLoading = true;
        try
        {
            var csv = await _reportService.ExportBatchCsvAsync(SelectedBatch.Id);
            string reportsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Reports");
            Directory.CreateDirectory(reportsDir);
            string filePath = Path.Combine(reportsDir, $"Batch_{SelectedBatch.Id:D5}_{SelectedBatch.Lot}_{DateTime.UtcNow:yyyyMMddHHmmss}.csv");
            await File.WriteAllTextAsync(filePath, csv);
            StatusMessage = $"CSV data exported successfully: {filePath}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to export CSV: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }
}
