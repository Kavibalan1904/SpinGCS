using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SpinGCS.Application.Acquisition;
using SpinGCS.Application.Calibrations;
using SpinGCS.Application.Measurements;
using SpinGCS.Application.Parts;
using SpinGCS.Application.Spc;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Infrastructure.Drivers;
using SpinGCS.Infrastructure.Persistence;
using SpinGCS.Infrastructure.Repositories;
using SpinGCS.Spc;
using Xunit;

namespace SpinGCS.Integration.Tests;

public class SpcAcquisitionIntegrationTests : IDisposable
{
    private readonly SpinGcsDbContext _db;
    private readonly SqliteConnection _connection;
    private readonly UnitOfWork _uow;
    private readonly PartService _partService;
    private readonly CalibrationService _calService;
    private readonly AcquisitionEngine _engine;
    private readonly MeasurementService _measurementService;
    private readonly SpcAnalysisService _spcService;

    public SpcAcquisitionIntegrationTests()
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
        _spcService = new SpcAnalysisService(_uow, NullLogger<SpcAnalysisService>.Instance);
    }

    [Fact]
    public async Task LiveSubgroupAcquisition_FeedsSpcEngine_DetectsLimitsAndRunRuleViolations()
    {
        // 1. Setup User, Device, Channel, Calibration
        var user = new User { Id = 1, Name = "Quality Inspector", Role = UserRole.Operator };
        await _uow.Users.AddAsync(user);

        // Simulator at 10.000 mm nominal with deterministic seed
        var dev = new Device
        {
            Id = 1,
            Name = "SPC Test Bench",
            DriverId = "Simulator",
            ConnectionJson = "{\"SampleRateHz\":100,\"ChannelCount\":1,\"Channels\":{\"0\":{\"Waveform\":\"Constant\",\"Offset\":10.0000,\"NoiseAmplitude\":0.0100}},\"Seed\":101}",
            Enabled = true
        };
        await _uow.Devices.AddAsync(dev);
        await _uow.SaveChangesAsync();

        var ch = new Channel
        {
            Id = 1,
            DeviceId = dev.Id,
            Name = "Critical OD",
            InputIndex = 0,
            DecimalPlaces = 4,
            ReadingMode = ReadingMode.Instant
        };
        await _uow.Channels.AddAsync(ch);
        await _uow.SaveChangesAsync();

        var cal = await _calService.SaveCalibrationAsync(ch.Id, user.Id, [], 1.0, 0.0, null, DateTime.UtcNow.AddDays(90));

        // Start Acquisition Engine
        await _engine.StartAsync([dev], [ch], [cal]);
        await Task.Delay(150); // allow channel buffer warm-up

        // 2. Setup Part Program (USL = 10.100, LSL = 9.900, Subgroup size = 3)
        var part = await _partService.SavePartAsync(new Part
        {
            Name = "Precision Shaft",
            Revision = "C",
            DrawingRef = "DWG-SPC-01",
            Active = true
        }, user.Id);

        var characteristic = await _partService.SaveCharacteristicAsync(new Characteristic
        {
            PartId = part.Id,
            Name = "Outer Diameter",
            ChannelId = ch.Id,
            Nominal = 10.0000m,
            Usl = 10.1000m,
            Lsl = 9.9000m,
            WarningPercent = 80.0,
            SubgroupSize = 3
        }, user.Id);

        // 3. Start Batch
        var batch = await _measurementService.StartBatchAsync(part.Id, "LOT-SPC-2026", "Shift A", user.Id);

        // 4. Capture 5 normal subgroups (15 measurements)
        for (int sg = 1; sg <= 5; sg++)
        {
            for (int sample = 0; sample < 3; sample++)
            {
                var snapshot = await _measurementService.CaptureSubgroupAsync(batch.Id, sg);
                snapshot.Readings.Should().Contain(r => r.CharacteristicId == characteristic.Id);
                snapshot.Readings.First(r => r.CharacteristicId == characteristic.Id).Status.Should().Be(MeasurementStatus.Ok);
            }
        }

        // 5. Run initial SPC analysis
        var initialAnalysis = await _spcService.AnalyzeCharacteristicAsync(characteristic.Id, batch.Id);
        initialAnalysis.Should().NotBeNull();
        initialAnalysis.TotalMeasurements.Should().Be(15);
        initialAnalysis.XBarRChart.Should().NotBeNull();
        initialAnalysis.XBarRChart!.XDoubleBar.Should().BeApproximately(10.0, 0.05);
        initialAnalysis.Capability.Should().NotBeNull();
        initialAnalysis.Capability.Cp.Should().BeGreaterThan(1.0); // tightly controlled around 10.0 ± 0.01

        // 6. Inject intentional step-change measurements to simulate machine tool wear / drift:
        // Add 9 consecutive points shifted upward to +10.080 mm
        for (int i = 0; i < 9; i++)
        {
            var driftMeasurement = new Measurement
            {
                BatchId = batch.Id,
                CharacteristicId = characteristic.Id,
                Value = 10.0850m,
                Status = MeasurementStatus.Warning,
                TimestampUtc = DateTime.UtcNow.AddSeconds(i + 1),
                SubgroupNo = 6 + (i / 3),
                CalibrationId = cal.Id
            };
            await _uow.Measurements.AddAsync(driftMeasurement);
        }
        await _uow.SaveChangesAsync();

        // 7. Re-run SPC analysis with drifted data
        var driftAnalysis = await _spcService.AnalyzeCharacteristicAsync(characteristic.Id, batch.Id);
        driftAnalysis.Should().NotBeNull();
        driftAnalysis.TotalMeasurements.Should().Be(24);
        driftAnalysis.AllViolations.Should().NotBeEmpty();

        // Verify out-of-control run rule was detected
        driftAnalysis.AllViolations.Should().Contain(v =>
            v.Rule == RunRuleType.Rule2_NinePointsOnOneSideOfCenter ||
            v.Rule == RunRuleType.Rule1_PointBeyond3Sigma);

        // Cleanup
        await _engine.StopAsync();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }
}
