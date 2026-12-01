using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SpinGCS.Application.Common.Interfaces;
using SpinGCS.Application.Reports;
using SpinGCS.Domain.Common;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Spc;

namespace SpinGCS.Infrastructure.Export;

public class ReportService : IReportService
{
    private readonly IUnitOfWork _uow;
    private readonly ILogger<ReportService> _logger;

    static ReportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public ReportService(IUnitOfWork uow, ILogger<ReportService> logger)
    {
        _uow = uow;
        _logger = logger;
    }

    public async Task<BatchReportSummary> GetBatchSummaryAsync(int batchId, CancellationToken ct = default)
    {
        var batch = await _uow.Batches.GetByIdAsync(batchId, ct)
            ?? throw new InvalidOperationException($"Batch ID {batchId} not found.");

        var part = await _uow.Parts.GetByIdAsync(batch.PartId, ct)
            ?? throw new InvalidOperationException($"Part ID {batch.PartId} not found.");

        var user = await _uow.Users.GetByIdAsync(batch.UserId, ct);
        string operatorName = user?.Name ?? "Unknown";

        var characteristics = await _uow.Characteristics.FindAsync(c => c.PartId == part.Id, ct);
        var measurements = await _uow.Measurements.FindAsync(m => m.BatchId == batchId, ct);
        var channels = await _uow.Channels.GetAllAsync(ct);
        var channelMap = channels.ToDictionary(c => c.Id, c => c.Name);

        var charReports = new List<CharacteristicReportData>(characteristics.Count);
        int totalOk = 0;
        int totalWarn = 0;
        int totalRej = 0;

        // Group measurements by CharacteristicId to avoid repeated linear scans
        var measurementsByChar = measurements
            .GroupBy(m => m.CharacteristicId)
            .ToDictionary(g => g.Key, g => g.OrderBy(m => m.TimestampUtc).ToList());

        foreach (var ch in characteristics)
        {
            if (!measurementsByChar.TryGetValue(ch.Id, out var chMeasurements) || chMeasurements == null)
            {
                chMeasurements = new List<Measurement>();
            }

            int count = chMeasurements.Count;
            var values = new List<double>(count);

            int okCount = 0;
            int warnCount = 0;
            int rejCount = 0;
            double sum = 0.0;
            double min = double.MaxValue;
            double max = double.MinValue;

            for (int i = 0; i < count; i++)
            {
                var m = chMeasurements[i];
                double val = (double)m.Value;
                values.Add(val);
                sum += val;
                if (val < min) min = val;
                if (val > max) max = val;

                switch (m.Status)
                {
                    case MeasurementStatus.Ok:
                        okCount++;
                        break;
                    case MeasurementStatus.Warning:
                        warnCount++;
                        break;
                    case MeasurementStatus.Reject:
                        rejCount++;
                        break;
                }
            }

            totalOk += okCount;
            totalWarn += warnCount;
            totalRej += rejCount;

            double mean = count > 0 ? sum / count : 0.0;
            double stdDev = count > 1 ? SpcCalculations.CalculateSampleStdDev(values) : 0.0;
            double range = count > 0 ? max - min : 0.0;

            double? cp = null;
            double? cpk = null;
            if (count >= 5 && (ch.Usl > ch.Lsl))
            {
                var cap = SpcEngine.ComputeCapability(values, (double)ch.Usl, (double)ch.Lsl, (double)ch.Nominal);
                cp = cap.Pp;
                cpk = cap.Ppk;
            }

            string channelName = channelMap.TryGetValue(ch.ChannelId, out var name) ? name : $"Channel {ch.ChannelId}";

            charReports.Add(new CharacteristicReportData(
                ch.Id,
                ch.Name,
                channelName,
                ch.Nominal,
                ch.Usl,
                ch.Lsl,
                count,
                mean,
                stdDev,
                range,
                cp,
                cpk,
                okCount,
                warnCount,
                rejCount));
        }

        return new BatchReportSummary(
            batch.Id,
            part.Name,
            part.DrawingRef,
            part.Revision,
            batch.Lot,
            batch.Shift,
            operatorName,
            batch.StartUtc,
            batch.EndUtc,
            measurements.Count,
            totalOk,
            totalWarn,
            totalRej,
            charReports,
            batch.ScannerId);
    }

    public async Task<byte[]> GenerateBatchPdfReportAsync(int batchId, CancellationToken ct = default)
    {
        var summary = await GetBatchSummaryAsync(batchId, ct);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(1.5f, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(9).FontFamily("Segoe UI").FontColor("#212529"));

                // Header
                page.Header().BorderBottom(1).BorderColor("#CED4DA").PaddingBottom(8).Row(row =>
                {
                    row.RelativeItem().Column(col =>
                    {
                        col.Item().Text("SPIN GCS | INDUSTRIAL QUALITY ASSURANCE").FontSize(14).Bold().FontColor("#007ACC");
                        col.Item().Text("Dimensional Inspection & Statistical Process Certificate").FontSize(10).FontColor("#495057");
                    });

                    row.RelativeItem().AlignRight().Column(col =>
                    {
                        col.Item().Text($"Batch ID: #{summary.BatchId:D5}").Bold();
                        col.Item().Text($"Job Date: {TimeZoneHelper.FormatIstWithZone(summary.StartUtc)}").FontSize(8).FontColor("#495057");
                        col.Item().Text($"Generated: {TimeZoneHelper.FormatIstWithZone(DateTime.UtcNow)}").FontSize(8).FontColor("#6C757D");
                    });
                });

                // Content
                page.Content().PaddingVertical(10).Column(col =>
                {
                    // Batch & Part Overview Table
                    col.Item().Border(1).BorderColor("#DEE2E6").Background("#F8F9FA").Padding(8).Row(r =>
                    {
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text(t => { t.Span("Part Name: ").Bold(); t.Span(summary.PartName); });
                            c.Item().Text(t => { t.Span("Drawing Ref: ").Bold(); t.Span(summary.DrawingRef); });
                            c.Item().Text(t => { t.Span("Revision: ").Bold(); t.Span(summary.Revision); });
                        });

                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text(t => { t.Span("Lot / Batch: ").Bold(); t.Span(summary.Lot); });
                            c.Item().Text(t => { t.Span("Shift: ").Bold(); t.Span(summary.Shift); });
                            c.Item().Text(t => { t.Span("Scanner ID: ").Bold(); t.Span(string.IsNullOrWhiteSpace(summary.ScannerId) ? "-" : summary.ScannerId); });
                            c.Item().Text(t => { t.Span("Inspector: ").Bold(); t.Span(summary.OperatorName); });
                        });

                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text(t => { t.Span("Total Samples: ").Bold(); t.Span(summary.TotalMeasurements.ToString(CultureInfo.InvariantCulture)); });
                            c.Item().Text(t => { t.Span("Passed: ").FontColor("#28A745").Bold(); t.Span(summary.OkCount.ToString(CultureInfo.InvariantCulture)); });
                            c.Item().Text(t => { t.Span("Warning / Reject: ").Bold(); t.Span($"{summary.WarningCount} / {summary.RejectCount}").FontColor(summary.RejectCount > 0 ? "#DC3545" : "#6C757D"); });
                        });
                    });

                    col.Item().PaddingTop(12).Text("CHARACTERISTIC SUMMARY & CAPABILITY").FontSize(11).Bold();

                    // Characteristics Table
                    col.Item().PaddingTop(4).Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn(3); // Name
                            cols.RelativeColumn(2); // Nominal
                            cols.RelativeColumn(2); // Spec (LSL-USL)
                            cols.RelativeColumn(2); // Mean
                            cols.RelativeColumn(2); // StdDev
                            cols.RelativeColumn(2); // Cp
                            cols.RelativeColumn(2); // Cpk
                            cols.RelativeColumn(2); // Status
                        });

                        table.Header(header =>
                        {
                            header.Cell().Background("#E9ECEF").Padding(4).Text("Characteristic").Bold();
                            header.Cell().Background("#E9ECEF").Padding(4).Text("Nominal").Bold();
                            header.Cell().Background("#E9ECEF").Padding(4).Text("Spec Range").Bold();
                            header.Cell().Background("#E9ECEF").Padding(4).Text("Mean").Bold();
                            header.Cell().Background("#E9ECEF").Padding(4).Text("Std Dev").Bold();
                            header.Cell().Background("#E9ECEF").Padding(4).Text("Cp").Bold();
                            header.Cell().Background("#E9ECEF").Padding(4).Text("Cpk").Bold();
                            header.Cell().Background("#E9ECEF").Padding(4).Text("Result").Bold();
                        });

                        foreach (var ch in summary.Characteristics)
                        {
                            string resultText = ch.RejectCount > 0 ? "REJECT" : (ch.WarningCount > 0 ? "WARNING" : "PASS");
                            string color = ch.RejectCount > 0 ? "#DC3545" : (ch.WarningCount > 0 ? "#FFC107" : "#28A745");

                            table.Cell().BorderBottom(1).BorderColor("#E9ECEF").Padding(4).Text(ch.Name);
                            table.Cell().BorderBottom(1).BorderColor("#E9ECEF").Padding(4).Text(ch.Nominal.ToString("F4", CultureInfo.InvariantCulture));
                            table.Cell().BorderBottom(1).BorderColor("#E9ECEF").Padding(4).Text($"{ch.Lsl:F4} - {ch.Usl:F4}");
                            table.Cell().BorderBottom(1).BorderColor("#E9ECEF").Padding(4).Text(ch.Mean.ToString("F4", CultureInfo.InvariantCulture));
                            table.Cell().BorderBottom(1).BorderColor("#E9ECEF").Padding(4).Text(ch.StdDev.ToString("F5", CultureInfo.InvariantCulture));
                            table.Cell().BorderBottom(1).BorderColor("#E9ECEF").Padding(4).Text(ch.Cp.HasValue ? ch.Cp.Value.ToString("F2", CultureInfo.InvariantCulture) : "-");
                            table.Cell().BorderBottom(1).BorderColor("#E9ECEF").Padding(4).Text(ch.Cpk.HasValue ? ch.Cpk.Value.ToString("F2", CultureInfo.InvariantCulture) : "-");
                            table.Cell().BorderBottom(1).BorderColor("#E9ECEF").Padding(4).Text(resultText).Bold().FontColor(color);
                        }
                    });

                    // Verification notes
                    col.Item().PaddingTop(16).Border(1).BorderColor("#CED4DA").Padding(8).Column(c =>
                    {
                        c.Item().Text("Conformity Statement & Verification:").Bold();
                        c.Item().Text("All measurements captured using calibrated LVDT/half-bridge dimensional probes under certified calibration schedules. Results stored in compliant immutable audit-controlled storage.")
                            .FontSize(8).FontColor("#6C757D");
                    });
                });

                // Footer
                page.Footer().BorderTop(1).BorderColor("#CED4DA").PaddingTop(4).Row(r =>
                {
                    r.RelativeItem().Text("Spin GCS - Statistical Process Control System").FontSize(8).FontColor("#6C757D");
                    r.RelativeItem().AlignRight().Text(x =>
                    {
                        x.Span("Page ");
                        x.CurrentPageNumber();
                        x.Span(" of ");
                        x.TotalPages();
                    });
                });
            });
        });

        return document.GeneratePdf();
    }

    public async Task<string> ExportBatchCsvAsync(int batchId, CancellationToken ct = default)
    {
        var batch = await _uow.Batches.GetByIdAsync(batchId, ct)
            ?? throw new InvalidOperationException($"Batch ID {batchId} not found.");

        var part = await _uow.Parts.GetByIdAsync(batch.PartId, ct);
        var characteristics = (await _uow.Characteristics.FindAsync(c => c.PartId == batch.PartId, ct))
            .ToDictionary(c => c.Id, c => c.Name);

        var measurements = await _uow.Measurements.FindAsync(m => m.BatchId == batchId, ct);

        // Pre-allocate buffer based on measurement count (~140 chars per CSV row)
        var sb = new StringBuilder(Math.Max(512, (measurements.Count + 1) * 140));
        sb.AppendLine("MeasurementId,BatchId,Lot,Shift,PartName,CharacteristicId,CharacteristicName,Value,Status,SubgroupNo,CalibrationId,TimestampUtc,ScannerId");

        foreach (var m in measurements.OrderBy(x => x.SubgroupNo).ThenBy(x => x.TimestampUtc))
        {
            string charName = characteristics.TryGetValue(m.CharacteristicId, out var name) ? name : "Unknown";
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4},{5},{6},{7:F5},{8},{9},{10},{11:O},{12}\n",
                m.Id,
                m.BatchId,
                EscapeCsvField(batch.Lot),
                EscapeCsvField(batch.Shift),
                EscapeCsvField(part?.Name),
                m.CharacteristicId,
                EscapeCsvField(charName),
                m.Value,
                m.Status,
                m.SubgroupNo,
                m.CalibrationId,
                m.TimestampUtc,
                EscapeCsvField(batch.ScannerId));
        }

        return sb.ToString();
    }

    public async Task<string> ExportMeasurementsCsvAsync(int characteristicId, int? batchId = null, CancellationToken ct = default)
    {
        var ch = await _uow.Characteristics.GetByIdAsync(characteristicId, ct)
            ?? throw new InvalidOperationException($"Characteristic ID {characteristicId} not found.");

        var measurements = batchId.HasValue
            ? await _uow.Measurements.FindAsync(m => m.CharacteristicId == characteristicId && m.BatchId == batchId.Value, ct)
            : await _uow.Measurements.FindAsync(m => m.CharacteristicId == characteristicId, ct);

        // Pre-allocate buffer based on measurement count (~130 chars per CSV row)
        var sb = new StringBuilder(Math.Max(512, (measurements.Count + 1) * 130));
        sb.AppendLine("MeasurementId,CharacteristicId,CharacteristicName,Nominal,USL,LSL,Value,Status,SubgroupNo,CalibrationId,TimestampUtc");

        foreach (var m in measurements.OrderBy(x => x.TimestampUtc))
        {
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "{0},{1},{2},{3:F4},{4:F4},{5:F4},{6:F5},{7},{8},{9},{10:O}\n",
                m.Id,
                m.CharacteristicId,
                EscapeCsvField(ch.Name),
                ch.Nominal,
                ch.Usl,
                ch.Lsl,
                m.Value,
                m.Status,
                m.SubgroupNo,
                m.CalibrationId,
                m.TimestampUtc);
        }

        return sb.ToString();
    }

    /// <summary>
    /// Quotes a CSV cell, escapes embedded double quotes, and neutralizes spreadsheet formula prefixes.
    /// </summary>
    private static string EscapeCsvField(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";

        string safe = value[0] is '=' or '+' or '-' or '@' or '\t' or '\r'
            ? "'" + value
            : value;

        return "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
