using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SpinGCS.Application.Parts;
using SpinGCS.Application.Spc;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Infrastructure.Persistence;
using SpinGCS.Infrastructure.Repositories;
using Xunit;

namespace SpinGCS.Application.Tests;

public class SpcAnalysisServiceTests : IDisposable
{
    private readonly SpcAnalysisService _service;
    private readonly SpinGcsDbContext _db;
    private readonly SqliteConnection _connection;
    private readonly UnitOfWork _uow;

    public SpcAnalysisServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<SpinGcsDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new SpinGcsDbContext(options);
        _db.Database.EnsureCreated();
        _uow = new UnitOfWork(_db);
        _service = new SpcAnalysisService(_uow, NullLogger<SpcAnalysisService>.Instance);
    }

    [Fact]
    public async Task AnalyzeCharacteristicAsync_WithSubgroupedMeasurements_CalculatesXBarRAndCapability()
    {
        // 1. Setup Part & Characteristic (Subgroup size n = 3)
        var user = new User { Id = 1, Name = "Inspector", Role = UserRole.Operator };
        await _uow.Users.AddAsync(user);

        var dev = new Device { Id = 1, Name = "Rig", DriverId = "Simulator", ConnectionJson = "{}" };
        await _uow.Devices.AddAsync(dev);

        var ch = new Channel { Id = 1, DeviceId = 1, Name = "Probe 1", InputIndex = 0 };
        await _uow.Channels.AddAsync(ch);

        var cal = new Calibration { Id = 1, ChannelId = 1, UserId = 1, Gain = 1.0, Offset = 0.0, ExpiresUtc = DateTime.UtcNow.AddDays(30), IsActive = true };
        await _uow.Calibrations.AddAsync(cal);

        var part = new Part { Id = 1, Name = "Piston", Active = true };
        await _uow.Parts.AddAsync(part);

        var characteristic = new Characteristic
        {
            Id = 1,
            PartId = 1,
            Name = "Piston Skirt OD",
            ChannelId = 1,
            Nominal = 50.0000m,
            Usl = 50.0500m,
            Lsl = 49.9500m,
            SubgroupSize = 3
        };
        await _uow.Characteristics.AddAsync(characteristic);

        var batch = new Batch { Id = 1, PartId = 1, Lot = "LOT-1", Shift = "Shift 1", UserId = 1 };
        await _uow.Batches.AddAsync(batch);

        // 2. Add 3 subgroups of size 3 (9 measurements total)
        // Subgroup 1: [50.00, 50.01, 50.02]
        // Subgroup 2: [50.02, 50.03, 50.04]
        // Subgroup 3: [49.98, 50.00, 50.02]
        var measurements = new List<Measurement>
        {
            new() { BatchId = 1, CharacteristicId = 1, Value = 50.0000m, SubgroupNo = 1, CalibrationId = 1 },
            new() { BatchId = 1, CharacteristicId = 1, Value = 50.0100m, SubgroupNo = 1, CalibrationId = 1 },
            new() { BatchId = 1, CharacteristicId = 1, Value = 50.0200m, SubgroupNo = 1, CalibrationId = 1 },

            new() { BatchId = 1, CharacteristicId = 1, Value = 50.0200m, SubgroupNo = 2, CalibrationId = 1 },
            new() { BatchId = 1, CharacteristicId = 1, Value = 50.0300m, SubgroupNo = 2, CalibrationId = 1 },
            new() { BatchId = 1, CharacteristicId = 1, Value = 50.0400m, SubgroupNo = 2, CalibrationId = 1 },

            new() { BatchId = 1, CharacteristicId = 1, Value = 49.9800m, SubgroupNo = 3, CalibrationId = 1 },
            new() { BatchId = 1, CharacteristicId = 1, Value = 50.0000m, SubgroupNo = 3, CalibrationId = 1 },
            new() { BatchId = 1, CharacteristicId = 1, Value = 50.0200m, SubgroupNo = 3, CalibrationId = 1 }
        };
        await _uow.Measurements.AddRangeAsync(measurements);
        await _uow.SaveChangesAsync();

        // 3. Act: Run SPC analysis
        var result = await _service.AnalyzeCharacteristicAsync(characteristic.Id, batchId: 1);

        // 4. Assert
        result.Should().NotBeNull();
        result.IsSubgrouped.Should().BeTrue();
        result.TotalMeasurements.Should().Be(9);
        result.XBarRChart.Should().NotBeNull();
        result.XBarRChart!.SubgroupMeans.Should().HaveCount(3);
        result.XBarRChart.SubgroupRanges.Should().HaveCount(3);
        result.XBarRChart.RBar.Should().BeGreaterThan(0.0);
        result.XBarRChart.RUcl.Should().BeGreaterThan(result.XBarRChart.RBar);
        result.Capability.Should().NotBeNull();
        result.Capability.Cp.Should().BeGreaterThan(0.0);
        result.Capability.Cpk.Should().BeGreaterThan(0.0);
        result.Capability.Bins.Should().NotBeEmpty();
        result.Capability.FittedNormalX.Should().HaveCount(100);
        result.Capability.FittedNormalY.Should().HaveCount(100);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }
}
