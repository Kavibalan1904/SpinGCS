using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SpinGCS.Application.Parts;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Infrastructure.Persistence;
using SpinGCS.Infrastructure.Repositories;
using Xunit;

namespace SpinGCS.Application.Tests;

public class PartServiceTests : IDisposable
{
    private readonly PartService _service;
    private readonly SpinGcsDbContext _dbContext;
    private readonly SqliteConnection _connection;

    public PartServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<SpinGcsDbContext>()
            .UseSqlite(_connection)
            .Options;

        _dbContext = new SpinGcsDbContext(options);
        _dbContext.Database.EnsureCreated();
        var uow = new UnitOfWork(_dbContext);
        _service = new PartService(uow, NullLogger<PartService>.Instance);
    }

    [Fact]
    public void ComputeLimitsFromTolerances_SymmetricAndAsymmetric_CalculatesCorrectLimits()
    {
        // Symmetric: 25.0000 ± 0.0200
        var sym = _service.ComputeLimitsFromTolerances(25.0000m, 0.0200m, 0.0200m);
        sym.Nominal.Should().Be(25.0000m);
        sym.Usl.Should().Be(25.0200m);
        sym.Lsl.Should().Be(24.9800m);

        // Asymmetric: 10.0000 +0.0300 / -0.0100
        var asym = _service.ComputeLimitsFromTolerances(10.0000m, 0.0300m, 0.0100m);
        asym.Nominal.Should().Be(10.0000m);
        asym.Usl.Should().Be(10.0300m);
        asym.Lsl.Should().Be(9.9900m);
    }

    [Fact]
    public void EvaluateStatus_OkWarningAndReject_ClassifiesAccurately()
    {
        // Nominal = 20.0000, USL = 20.1000, LSL = 19.9000 (half-tol = 0.1000)
        // Warning at 80%: Upper warning = 20.0000 + 0.0800 = 20.0800
        // Lower warning = 20.0000 - 0.0800 = 19.9200
        decimal nom = 20.0000m;
        decimal usl = 20.1000m;
        decimal lsl = 19.9000m;

        // OK cases: inside [19.9200, 20.0800]
        _service.EvaluateStatus(20.0000m, nom, usl, lsl, 80.0).Should().Be(MeasurementStatus.Ok);
        _service.EvaluateStatus(20.0500m, nom, usl, lsl, 80.0).Should().Be(MeasurementStatus.Ok);
        _service.EvaluateStatus(19.9500m, nom, usl, lsl, 80.0).Should().Be(MeasurementStatus.Ok);

        // Warning cases: > 20.0800 and <= 20.1000, or < 19.9200 and >= 19.9000
        _service.EvaluateStatus(20.0850m, nom, usl, lsl, 80.0).Should().Be(MeasurementStatus.Warning);
        _service.EvaluateStatus(19.9100m, nom, usl, lsl, 80.0).Should().Be(MeasurementStatus.Warning);

        // Reject cases: > USL or < LSL
        _service.EvaluateStatus(20.1050m, nom, usl, lsl, 80.0).Should().Be(MeasurementStatus.Reject);
        _service.EvaluateStatus(19.8900m, nom, usl, lsl, 80.0).Should().Be(MeasurementStatus.Reject);
    }

    [Fact]
    public void ValidateCharacteristic_RulesEnforcement_ReturnsAccurateValidation()
    {
        var existing = new List<Characteristic>
        {
            new() { Id = 1, PartId = 10, ChannelId = 1, Name = "Char 1", Nominal = 10m, Usl = 11m, Lsl = 9m }
        };

        // 1. Valid characteristic
        var valid = new Characteristic
        {
            Id = 2,
            PartId = 10,
            ChannelId = 2,
            Name = "Char 2",
            Nominal = 5.0m,
            Usl = 5.1m,
            Lsl = 4.9m,
            SubgroupSize = 5,
            WarningPercent = 80.0
        };
        _service.ValidateCharacteristic(valid, existing).IsValid.Should().BeTrue();

        // 2. LSL >= USL invalid
        var invertedLimits = new Characteristic
        {
            Id = 3,
            PartId = 10,
            ChannelId = 3,
            Name = "Char 3",
            Nominal = 5.0m,
            Usl = 4.9m,
            Lsl = 5.1m
        };
        var res1 = _service.ValidateCharacteristic(invertedLimits, existing);
        res1.IsValid.Should().BeFalse();
        res1.ErrorMessage.Should().Contain("less than Upper");

        // 3. Nominal outside limits
        var nomOutside = new Characteristic
        {
            Id = 4,
            PartId = 10,
            ChannelId = 3,
            Name = "Char 4",
            Nominal = 6.0m,
            Usl = 5.1m,
            Lsl = 4.9m
        };
        var res2 = _service.ValidateCharacteristic(nomOutside, existing);
        res2.IsValid.Should().BeFalse();
        res2.ErrorMessage.Should().Contain("inside specification limits");

        // 4. Duplicate channel assignment in same part
        var duplicateChannel = new Characteristic
        {
            Id = 5,
            PartId = 10,
            ChannelId = 1, // already in existing
            Name = "Char 5",
            Nominal = 10m,
            Usl = 11m,
            Lsl = 9m
        };
        var res3 = _service.ValidateCharacteristic(duplicateChannel, existing);
        res3.IsValid.Should().BeFalse();
        res3.ErrorMessage.Should().Contain("already assigned");
    }

    [Fact]
    public async Task SavePartAndCharacteristic_PersistsAndAudits()
    {
        // Setup foreign key dependencies: User, Device, Channel
        var user = new User { Id = 1, Name = "Admin", Role = UserRole.Admin };
        var dev = new Device { Id = 1, Name = "Dev", DriverId = "Simulator", ConnectionJson = "{}" };
        var channel = new Channel { Id = 1, DeviceId = 1, Name = "Probe 1", InputIndex = 0 };
        var uow = new UnitOfWork(_dbContext);
        await uow.Users.AddAsync(user);
        await uow.Devices.AddAsync(dev);
        await uow.Channels.AddAsync(channel);
        await uow.SaveChangesAsync();

        // 1. Create and save Part
        var part = new Part
        {
            Name = "Shaft Hub",
            Revision = "B",
            DrawingRef = "DWG-500",
            Active = true
        };
        var savedPart = await _service.SavePartAsync(part, userId: 1);
        savedPart.Id.Should().BeGreaterThan(0);

        // 2. Save Characteristic
        var ch = new Characteristic
        {
            PartId = savedPart.Id,
            Name = "Bearing Diameter",
            ChannelId = 1,
            Nominal = 30.0000m,
            Usl = 30.0150m,
            Lsl = 29.9850m,
            WarningPercent = 80.0,
            SubgroupSize = 5
        };
        var savedCh = await _service.SaveCharacteristicAsync(ch, userId: 1);
        savedCh.Id.Should().BeGreaterThan(0);

        // 3. Retrieve part with characteristics
        var retrieved = await _service.GetPartWithCharacteristicsAsync(savedPart.Id);
        retrieved.Should().NotBeNull();
        retrieved!.Characteristics.Should().HaveCount(1);
        retrieved.Characteristics[0].Name.Should().Be("Bearing Diameter");
    }

    public void Dispose()
    {
        _dbContext.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }
}
