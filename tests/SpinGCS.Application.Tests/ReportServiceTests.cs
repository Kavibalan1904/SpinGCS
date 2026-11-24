using System.Text;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Infrastructure.Export;
using SpinGCS.Infrastructure.Persistence;
using SpinGCS.Infrastructure.Repositories;
using Xunit;

namespace SpinGCS.Application.Tests;

public class ReportServiceTests : IDisposable
{
    private readonly SpinGcsDbContext _db;
    private readonly SqliteConnection _connection;
    private readonly UnitOfWork _uow;
    private readonly ReportService _service;

    public ReportServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<SpinGcsDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new SpinGcsDbContext(options);
        _db.Database.EnsureCreated();
        _uow = new UnitOfWork(_db);
        _service = new ReportService(_uow, NullLogger<ReportService>.Instance);
    }

    private async Task<(Batch batch, Characteristic characteristic)> SeedSampleBatchDataAsync()
    {
        var user = new User { Id = 1, Name = "Lead Inspector", Role = UserRole.Operator };
        await _uow.Users.AddAsync(user);

        var dev = new Device { Id = 1, Name = "Rig 1", DriverId = "Simulator", ConnectionJson = "{}" };
        await _uow.Devices.AddAsync(dev);

        var ch = new Channel { Id = 1, DeviceId = 1, Name = "Diameter Probe", InputIndex = 0 };
        await _uow.Channels.AddAsync(ch);

        var cal = new Calibration { Id = 1, ChannelId = 1, UserId = 1, Gain = 1.0, Offset = 0.0, ExpiresUtc = DateTime.UtcNow.AddDays(30), IsActive = true };
        await _uow.Calibrations.AddAsync(cal);

        var part = new Part { Id = 1, Name = "Turbine Flange", Revision = "D", DrawingRef = "DWG-TURB-01", Active = true };
        await _uow.Parts.AddAsync(part);

        var characteristic = new Characteristic
        {
            Id = 1,
            PartId = 1,
            Name = "Flange Thickness",
            ChannelId = 1,
            Nominal = 15.0000m,
            Usl = 15.0500m,
            Lsl = 14.9500m,
            WarningPercent = 80.0,
            SubgroupSize = 3
        };
        await _uow.Characteristics.AddAsync(characteristic);

        var batch = new Batch
        {
            Id = 1,
            PartId = 1,
            Lot = "LOT-2026-A1",
            Shift = "Shift 1",
            UserId = 1,
            StartUtc = DateTime.UtcNow.AddHours(-2),
            EndUtc = DateTime.UtcNow
        };
        await _uow.Batches.AddAsync(batch);

        // Add 6 measurements across 2 subgroups
        for (int i = 0; i < 6; i++)
        {
            decimal val = 15.0000m + (i * 0.0050m);
            await _uow.Measurements.AddAsync(new Measurement
            {
                BatchId = batch.Id,
                CharacteristicId = characteristic.Id,
                Value = val,
                Status = MeasurementStatus.Ok,
                TimestampUtc = DateTime.UtcNow.AddMinutes(i),
                SubgroupNo = (i / 3) + 1,
                CalibrationId = cal.Id
            });
        }
        await _uow.SaveChangesAsync();

        return (batch, characteristic);
    }

    [Fact]
    public async Task GetBatchSummaryAsync_CalculatesCountsMeansAndTolerances()
    {
        var (batch, characteristic) = await SeedSampleBatchDataAsync();

        var summary = await _service.GetBatchSummaryAsync(batch.Id);

        summary.Should().NotBeNull();
        summary.PartName.Should().Be("Turbine Flange");
        summary.Lot.Should().Be("LOT-2026-A1");
        summary.TotalMeasurements.Should().Be(6);
        summary.OkCount.Should().Be(6);
        summary.RejectCount.Should().Be(0);
        summary.Characteristics.Should().HaveCount(1);

        var chReport = summary.Characteristics[0];
        chReport.Name.Should().Be("Flange Thickness");
        chReport.ReadingCount.Should().Be(6);
        chReport.Mean.Should().BeApproximately(15.0125, 1e-4);
        chReport.Cp.Should().NotBeNull();
        chReport.Cpk.Should().NotBeNull();
    }

    [Fact]
    public async Task GenerateBatchPdfReportAsync_ProducesValidPdfBinaryStream()
    {
        var (batch, _) = await SeedSampleBatchDataAsync();

        byte[] pdfBytes = await _service.GenerateBatchPdfReportAsync(batch.Id);

        pdfBytes.Should().NotBeNull();
        pdfBytes.Length.Should().BeGreaterThan(1000);

        // Verify PDF Header Magic Bytes "%PDF-"
        string header = Encoding.ASCII.GetString(pdfBytes, 0, 5);
        header.Should().Be("%PDF-");
    }

    [Fact]
    public async Task ExportBatchCsvAsync_ProducesValidHeaderAndDataLines()
    {
        var (batch, _) = await SeedSampleBatchDataAsync();

        string csv = await _service.ExportBatchCsvAsync(batch.Id);

        csv.Should().NotBeNullOrWhiteSpace();
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines.Length.Should().Be(7); // 1 header + 6 measurement rows
        lines[0].Should().Contain("MeasurementId,BatchId,Lot,Shift,PartName,CharacteristicId,CharacteristicName,Value,Status,SubgroupNo,CalibrationId,TimestampUtc");
        lines[1].Should().Contain("LOT-2026-A1");
        lines[1].Should().Contain("Turbine Flange");
        lines[1].Should().Contain("Flange Thickness");
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }
}
