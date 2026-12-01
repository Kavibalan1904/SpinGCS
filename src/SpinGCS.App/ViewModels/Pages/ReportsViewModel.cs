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

        _ = LoadBatchesAsync();
    }

    [RelayCommand]
    public async Task LoadBatchesAsync()
    {
        IsLoading = true;
        try
        {
            int? previousId = SelectedBatch?.Id;
            var batches = await _uow.Batches.GetAllAsync();
            Batches = new ObservableCollection<Batch>(batches.OrderByDescending(b => b.StartUtc));
            if (Batches.Count > 0)
            {
                SelectedBatch = (previousId.HasValue ? Batches.FirstOrDefault(b => b.Id == previousId.Value) : null) ?? Batches[0];
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error loading batches: {ex.Message}";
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
            string filePath = BuildSafeReportFilePath($"Batch_{SelectedBatch.Id:D5}_{SanitizeFileToken(SelectedBatch.Lot)}_{DateTime.UtcNow:yyyyMMddHHmmss}.pdf");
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
            string filePath = BuildSafeReportFilePath($"Batch_{SelectedBatch.Id:D5}_{SanitizeFileToken(SelectedBatch.Lot)}_{DateTime.UtcNow:yyyyMMddHHmmss}.csv");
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

    private static string SanitizeFileToken(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "Unknown";
        var invalid = Path.GetInvalidFileNameChars();
        var chars = input.Trim().Select(c => invalid.Contains(c) || c == '/' || c == '\\' ? '_' : c).ToArray();
        string sanitized = new string(chars).Replace("..", "_", StringComparison.Ordinal);
        return string.IsNullOrWhiteSpace(sanitized) ? "Unknown" : sanitized;
    }

    private static string BuildSafeReportFilePath(string fileName)
    {
        string reportsDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Reports"));
        Directory.CreateDirectory(reportsDir);
        string fullPath = Path.GetFullPath(Path.Combine(reportsDir, fileName));
        if (!fullPath.StartsWith(reportsDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Resolved report path escapes the Reports directory.");
        }
        return fullPath;
    }
}
