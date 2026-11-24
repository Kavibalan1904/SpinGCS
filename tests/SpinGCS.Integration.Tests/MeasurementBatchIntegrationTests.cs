using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SpinGCS.Application.Acquisition;
using SpinGCS.Application.Calibrations;
using SpinGCS.Application.Measurements;
using SpinGCS.Application.Parts;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Infrastructure.Drivers;
using SpinGCS.Infrastructure.Persistence;
using SpinGCS.Infrastructure.Repositories;
using Xunit;

namespace SpinGCS.Integration.Tests;

public class MeasurementBatchIntegrationTests : IDisposable
{
    private readonly SpinGcsDbContext _db;
    private readonly SqliteConnection _connection;
    private readonly UnitOfWork _uow;
    private readonly PartService _partService;
    private readonly CalibrationService _calService;
    private readonly AcquisitionEngine _engine;
    private readonly MeasurementService _measurementService;

    public MeasurementBatchIntegrationTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<SpinGcsDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new SpinGcsDbContext(options);
        _db.Database.EnsureCreated();
        _uow = new UnitOfWork(_db);

        _partService = new PartService(_uow, NullLogger<PartService>.Instance);
        _calService = new CalibrationService(_uow, NullLogger<CalibrationService>.Instance);
        var driverFactory = new ProbeDriverFactory();
        _engine = new AcquisitionEngine(driverFactory, NullLogger<AcquisitionEngine>.Instance);
        _measurementService = new MeasurementService(_uow, _engine, _partService, _calService, NullLogger<MeasurementService>.Instance);
    }

    [Fact]
    public async Task FullOperatorMeasurementWorkflow_BatchCreationCaptureAndStatusEvaluation()
    {
        // 1. Setup User, Device, Channels & Calibrations
        var user = new User { Id = 1, Name = "Inspector 1", Role = UserRole.Operator };
        await _uow.Users.AddAsync(user);

        // Simulator producing 12.500 mm nominal
        var dev = new Device
        {
            Id = 1,
            Name = "Multi-Gauge Station",
            DriverId = "Simulator",
            ConnectionJson = "{\"SampleRateHz\":100,\"ChannelCount\":4,\"Channels\":{\"0\":{\"Waveform\":\"Constant\",\"Offset\":12.5000,\"NoiseAmplitude\":0.0},\"1\":{\"Waveform\":\"Constant\",\"Offset\":25.0300,\"NoiseAmplitude\":0.0}},\"Seed\":42}",
            Enabled = true
        };
        await _uow.Devices.AddAsync(dev);
        await _uow.SaveChangesAsync();

        var ch1 = new Channel { Id = 1, DeviceId = dev.Id, Name = "OD Pin", InputIndex = 0, DecimalPlaces = 4, ReadingMode = ReadingMode.Instant };
        var ch2 = new Channel { Id = 2, DeviceId = dev.Id, Name = "ID Bore", InputIndex = 1, DecimalPlaces = 4, ReadingMode = ReadingMode.Instant };
        await _uow.Channels.AddAsync(ch1);
        await _uow.Channels.AddAsync(ch2);
        await _uow.SaveChangesAsync();

        // Calibrate channels
        var cal1 = await _calService.SaveCalibrationAsync(ch1.Id, user.Id, [], 1.0, 0.0, null, DateTime.UtcNow.AddDays(90));
        var cal2 = await _calService.SaveCalibrationAsync(ch2.Id, user.Id, [], 1.0, 0.0, null, DateTime.UtcNow.AddDays(90));

        // Start Acquisition Engine
        await _engine.StartAsync([dev], [ch1, ch2], [cal1, cal2]);

        // 2. Setup Part Program with 2 Characteristics:
        // Char 1 on CH1: Nominal 12.5000, USL 12.5200, LSL 12.4800 (Live value 12.5000 => OK)
        // Char 2 on CH2: Nominal 25.0000, USL 25.0200, LSL 24.9800 (Live value 25.0300 => REJECT > USL)
        var part = new Part { Name = "Spindle Bushing", Revision = "A", Active = true };
        var savedPart = await _partService.SavePartAsync(part, user.Id);

        var char1 = new Characteristic
        {
            PartId = savedPart.Id,
            Name = "OD Pin Dimension",
            ChannelId = ch1.Id,
            Nominal = 12.5000m,
            Usl = 12.5200m,
            Lsl = 12.4800m,
            WarningPercent = 80.0,
            SubgroupSize = 5
        };
        var char2 = new Characteristic
        {
            PartId = savedPart.Id,
            Name = "ID Bore Dimension",
            ChannelId = ch2.Id,
            Nominal = 25.0000m,
            Usl = 25.0200m,
            Lsl = 24.9800m,
            WarningPercent = 80.0,
            SubgroupSize = 5
        };
        await _partService.SaveCharacteristicAsync(char1, user.Id);
        await _partService.SaveCharacteristicAsync(char2, user.Id);

        // 3. Start Batch
        var batch = await _measurementService.StartBatchAsync(savedPart.Id, "LOT-9988", "Shift 1", user.Id);
        batch.Id.Should().BeGreaterThan(0);
        batch.EndUtc.Should().BeNull();

        // Allow live samples to stream into acquisition queues
        await Task.Delay(150);

        // 4. Capture Subgroup #1
        var captureResult = await _measurementService.CaptureSubgroupAsync(batch.Id, subgroupNo: 1);
        captureResult.Should().NotBeNull();
        captureResult.SubgroupNo.Should().Be(1);
        captureResult.Readings.Should().HaveCount(2);

        // Verify Char 1 Reading status: 12.5000 is Nominal => OK
        var r1 = captureResult.Readings.First(r => r.CharacteristicId == char1.Id);
        r1.Value.Should().Be(12.5000m);
        r1.Status.Should().Be(MeasurementStatus.Ok);
        r1.CalibrationId.Should().Be(cal1.Id);

        // Verify Char 2 Reading status: 25.0300 > USL (25.0200) => REJECT
        var r2 = captureResult.Readings.First(r => r.CharacteristicId == char2.Id);
        r2.Value.Should().Be(25.0300m);
        r2.Status.Should().Be(MeasurementStatus.Reject);
        r2.CalibrationId.Should().Be(cal2.Id);

        // Verify subgroup math: X-bar = (12.5000 + 25.0300)/2 = 18.7650
        captureResult.XBar.Should().BeApproximately(18.7650, 1e-4);
        captureResult.Range.Should().BeApproximately(12.5300, 1e-4);

        // 5. Verify persisted measurements in database
        var storedMeasurements = await _measurementService.GetBatchMeasurementsAsync(batch.Id);
        storedMeasurements.Should().HaveCount(2);
        storedMeasurements.Should().OnlyContain(m => m.CalibrationId > 0);

        // 6. End Batch
        var endedBatch = await _measurementService.EndBatchAsync(batch.Id, user.Id);
        endedBatch.EndUtc.Should().NotBeNull();

        await _engine.StopAsync();
    }

    [Fact]
    public async Task ExpiredCalibration_BlocksMeasurementUnlessOverridden()
    {
        var user = new User { Id = 1, Name = "Inspector 1", Role = UserRole.Operator };
        var supervisor = new User { Id = 2, Name = "Supervisor 1", Role = UserRole.Supervisor };
        await _uow.Users.AddAsync(user);
        await _uow.Users.AddAsync(supervisor);

        var dev = new Device { Id = 1, Name = "Station", DriverId = "Simulator", ConnectionJson = "{\"SampleRateHz\":50,\"ChannelCount\":1}", Enabled = true };
        await _uow.Devices.AddAsync(dev);
        await _uow.SaveChangesAsync();

        var ch = new Channel { Id = 1, DeviceId = dev.Id, Name = "Critical Probe", InputIndex = 0 };
        await _uow.Channels.AddAsync(ch);
        await _uow.SaveChangesAsync();

        // Expired calibration (expired 2 days ago)
        var expiredCal = await _calService.SaveCalibrationAsync(ch.Id, user.Id, [], 1.0, 0.0, null, DateTime.UtcNow.AddDays(-2));

        var part = new Part { Name = "Valve Body", Active = true };
        await _partService.SavePartAsync(part, user.Id);

        var characteristic = new Characteristic
        {
            PartId = part.Id,
            Name = "Depth",
            ChannelId = ch.Id,
            Nominal = 5.0m,
            Usl = 5.1m,
            Lsl = 4.9m
        };
        await _partService.SaveCharacteristicAsync(characteristic, user.Id);

        var batch = await _measurementService.StartBatchAsync(part.Id, "LOT-EXPIRED", "Shift 1", user.Id);

        // Measurement capture attempt MUST throw due to expired calibration
        var act = async () => await _measurementService.CaptureSubgroupAsync(batch.Id, 1);
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Measurement blocked: Calibration for Channel 1 expired*");

        // Authorize supervisor override
        bool overrideSuccess = await _calService.AuthorizeSupervisorOverrideAsync(ch.Id, supervisor.Id, "Special engineering sign-off");
        overrideSuccess.Should().BeTrue();

        // Now measurement should succeed with supervisor audit override in place
        await _engine.StartAsync([dev], [ch], [expiredCal]);
        var overrideCapture = await _measurementService.CaptureSubgroupAsync(batch.Id, 1);
        overrideCapture.Readings.Should().HaveCount(1);
        await _engine.StopAsync();
    }

    public void Dispose()
    {
        _engine.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _db.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }
}
