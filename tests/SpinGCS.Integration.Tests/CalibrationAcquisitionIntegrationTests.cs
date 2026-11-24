using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SpinGCS.Application.Acquisition;
using SpinGCS.Application.Calibrations;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Drivers.Abstractions;
using SpinGCS.Drivers.Simulator;
using SpinGCS.Infrastructure.Drivers;
using SpinGCS.Infrastructure.Persistence;
using SpinGCS.Infrastructure.Repositories;
using Xunit;

namespace SpinGCS.Integration.Tests;

public class CalibrationAcquisitionIntegrationTests
{
    [Fact]
    public async Task CalibrationAgainstSimulatedMasters_YieldsExpectedGainOffsetAndAccurateConvertedReadings()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();

        var options = new DbContextOptionsBuilder<SpinGcsDbContext>()
            .UseSqlite(connection)
            .Options;

        using var db = new SpinGcsDbContext(options);
        db.Database.EnsureCreated();
        var uow = new UnitOfWork(db);
        var calService = new CalibrationService(uow, NullLogger<CalibrationService>.Instance);
        var driverFactory = new ProbeDriverFactory();
        var engine = new AcquisitionEngine(driverFactory, NullLogger<AcquisitionEngine>.Instance);

        // Ensure default user exists for foreign key constraints
        var user = new User { Id = 1, Name = "Admin", Role = UserRole.Admin };
        await uow.Users.AddAsync(user);

        // 1. Create simulated device producing steady calibrated voltages
        // Using Constant waveform simulator for precise master setting tests
        var dev = new Device
        {
            Name = "Sim Station",
            DriverId = "Simulator",
            ConnectionJson = "{\"SampleRateHz\":100,\"ChannelCount\":2,\"Channels\":{\"0\":{\"Waveform\":\"Constant\",\"Offset\":1.5,\"NoiseAmplitude\":0.0}},\"Seed\":10}",
            Enabled = true
        };
        await uow.Devices.AddAsync(dev);
        await uow.SaveChangesAsync();

        var channel = new Channel
        {
            DeviceId = dev.Id,
            Name = "Diameter Probe",
            InputIndex = 0,
            Units = ChannelUnit.Mm,
            DecimalPlaces = 4,
            FilterType = FilterType.None,
            SampleRateHz = 100.0,
            ReadingMode = ReadingMode.Instant
        };
        await uow.Channels.AddAsync(channel);
        await uow.SaveChangesAsync();

        // 2. Perform two-point calibration
        // Suppose master 1: 0.0000 mm at 0.500 V raw
        // Master 2: 2.0000 mm at 2.500 V raw
        // Expected Gain = (2.0 - 0.0) / (2.5 - 0.5) = 2.0 / 2.0 = 1.000000 mm/V
        // Expected Offset = 0.500 - (0.0 / 1.0) = 0.500000 V
        var calResult = calService.ComputeTwoPoint(0.500, 0.0000, 2.500, 2.0000, nominalSensitivity: 1.0, maxDeviationPercent: 5.0);
        calResult.Success.Should().BeTrue();
        calResult.Gain.Should().BeApproximately(1.0, 1e-6);
        calResult.Offset.Should().BeApproximately(0.5, 1e-6);

        var cal = await calService.SaveCalibrationAsync(
            channel.Id,
            userId: 1,
            points: [new CalibrationPoint { RawValue = 0.5, TrueValue = 0.0 }, new CalibrationPoint { RawValue = 2.5, TrueValue = 2.0 }],
            gain: calResult.Gain,
            offset: calResult.Offset,
            linearityTableJson: null,
            expiresUtc: DateTime.UtcNow.AddDays(90));

        // 3. Start acquisition engine with device, channel and active calibration
        await engine.StartAsync([dev], [channel], [cal]);

        // 4. Verify live readings:
        // Raw constant value is 1.5 V.
        // Converted value = Gain * (raw - Offset) = 1.0 * (1.5 - 0.5) = 1.0000 mm!
        await Task.Delay(150); // allow samples to stream

        var reading = engine.GetLatestReading(channel.Id);
        reading.IsFaulted.Should().BeFalse();
        reading.RawValue.Should().BeApproximately(1.5, 1e-4);
        reading.ConvertedValue.Should().BeApproximately(1.0000, 1e-3);
        reading.DisplayValue.Should().Be(1.0000m);

        // 5. Test Quick Zero / Preset to master nominal of 0.0000 mm while probe sits at 1.5 V
        // newOffset = currentRaw - (targetTrue / Gain) = 1.5 - (0.0 / 1.0) = 1.5
        var updatedCal = await calService.QuickZeroAsync(channel.Id, userId: 1, currentRaw: reading.RawValue, targetTrue: 0.0);
        updatedCal.Offset.Should().BeApproximately(1.5, 1e-4);

        // Restart engine with refreshed calibration
        await engine.StopAsync();
        await engine.StartAsync([dev], [channel], [updatedCal]);

        await Task.Delay(150);
        var zeroedReading = engine.GetLatestReading(channel.Id);
        // Converted: 1.0 * (1.5 - 1.5) = 0.0000 mm!
        zeroedReading.ConvertedValue.Should().BeApproximately(0.0000, 1e-3);
        zeroedReading.DisplayValue.Should().Be(0.0000m);

        await engine.StopAsync();
    }

    [Fact]
    public void ExpirationRules_EvaluateCorrectlyAgainstDueDateThresholds()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();

        var options = new DbContextOptionsBuilder<SpinGcsDbContext>()
            .UseSqlite(connection)
            .Options;

        using var db = new SpinGcsDbContext(options);
        db.Database.EnsureCreated();
        var uow = new UnitOfWork(db);
        var calService = new CalibrationService(uow, NullLogger<CalibrationService>.Instance);

        // 1. Expired calibration (expired 1 hour ago)
        var expiredStatus = calService.CheckDueDate(DateTime.UtcNow.AddHours(-1), TimeSpan.FromDays(7));
        expiredStatus.IsExpired.Should().BeTrue();
        expiredStatus.IsExpiringSoon.Should().BeFalse();

        // 2. Expiring soon (expires in 48 hours, inside 7-day warning window)
        var expiringSoonStatus = calService.CheckDueDate(DateTime.UtcNow.AddDays(2), TimeSpan.FromDays(7));
        expiringSoonStatus.IsExpired.Should().BeFalse();
        expiringSoonStatus.IsExpiringSoon.Should().BeTrue();

        // 3. Fully valid (expires in 60 days)
        var validStatus = calService.CheckDueDate(DateTime.UtcNow.AddDays(60), TimeSpan.FromDays(7));
        validStatus.IsExpired.Should().BeFalse();
        validStatus.IsExpiringSoon.Should().BeFalse();
    }
}
