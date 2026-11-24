using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SpinGCS.Application.Calibrations;
using SpinGCS.Application.Common.Interfaces;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Infrastructure.Persistence;
using SpinGCS.Infrastructure.Repositories;
using Xunit;

namespace SpinGCS.Application.Tests;

public class CalibrationServiceTests : IDisposable
{
    private readonly CalibrationService _service;
    private readonly SpinGcsDbContext _dbContext;
    private readonly UnitOfWork _unitOfWork;
    private readonly SqliteConnection _connection;

    public CalibrationServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<SpinGcsDbContext>()
            .UseSqlite(_connection)
            .Options;

        _dbContext = new SpinGcsDbContext(options);
        _dbContext.Database.EnsureCreated();
        _unitOfWork = new UnitOfWork(_dbContext);
        _service = new CalibrationService(_unitOfWork, NullLogger<CalibrationService>.Instance);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void ComputeTwoPoint_ValidMasters_ComputesAccurateGainAndOffset()
    {
        // Hand-worked expected values:
        // Probe raw readings: lowRaw = 0.500 V, highRaw = 4.500 V
        // True master standards: lowTrue = 0.0000 mm, highTrue = 2.0000 mm
        // deltaRaw = 4.500 - 0.500 = 4.000 V
        // deltaTrue = 2.0000 - 0.0000 = 2.0000 mm
        // Gain = deltaTrue / deltaRaw = 2.0000 / 4.000 = 0.500000 mm/V
        // Offset = lowRaw - (lowTrue / Gain) = 0.500 - (0.0 / 0.5) = 0.500000 V
        // Verification:
        // At low: 0.5 * (0.5 - 0.5) = 0.0000 mm
        // At high: 0.5 * (4.5 - 0.5) = 0.5 * 4.0 = 2.0000 mm

        double lowRaw = 0.500;
        double lowTrue = 0.0000;
        double highRaw = 4.500;
        double highTrue = 2.0000;

        var result = _service.ComputeTwoPoint(lowRaw, lowTrue, highRaw, highTrue, nominalSensitivity: 0.5, maxDeviationPercent: 5.0);

        result.Success.Should().BeTrue();
        result.Gain.Should().BeApproximately(0.500000, 1e-6);
        result.Offset.Should().BeApproximately(0.500000, 1e-6);
        result.SensitivityDeviationPercent.Should().BeApproximately(0.0, 1e-4);
    }

    [Fact]
    public void ComputeTwoPoint_IdenticalRawReadings_FailsGracefully()
    {
        var result = _service.ComputeTwoPoint(2.5, 0.0, 2.5, 2.0);

        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("identical");
    }

    [Fact]
    public void ComputeTwoPoint_SensitivityDeviationExceedsLimit_RejectsCalibration()
    {
        // Nominal sensitivity = 1.0 mm/V, max deviation = 10% (allowed range: [0.90, 1.10])
        // If raw readings produce Gain = 1.25 (+25% deviation):
        // lowRaw = 0.0, lowTrue = 0.0, highRaw = 2.0, highTrue = 2.5 => Gain = 1.25
        double lowRaw = 0.0;
        double lowTrue = 0.0;
        double highRaw = 2.0;
        double highTrue = 2.5;

        var result = _service.ComputeTwoPoint(lowRaw, lowTrue, highRaw, highTrue, nominalSensitivity: 1.0, maxDeviationPercent: 10.0);

        result.Success.Should().BeFalse();
        result.SensitivityDeviationPercent.Should().BeApproximately(25.0, 1e-4);
        result.ErrorMessage.Should().Contain("deviates by 25.00%");
    }

    [Fact]
    public void ComputeMultiPoint_ValidPoints_GeneratesLinearityCorrectionTable()
    {
        // 5 calibration master points across 2 mm range
        var points = new List<CalibrationPoint>
        {
            new() { RawValue = 0.0, TrueValue = 0.0 },
            new() { RawValue = 0.5, TrueValue = 0.502 }, // small non-linearity
            new() { RawValue = 1.0, TrueValue = 1.004 },
            new() { RawValue = 1.5, TrueValue = 1.501 },
            new() { RawValue = 2.0, TrueValue = 2.000 }
        };

        var result = _service.ComputeMultiPoint(points, nominalSensitivity: 1.0, maxDeviationPercent: 10.0);

        result.Success.Should().BeTrue();
        result.LinearityTableJson.Should().NotBeNullOrWhiteSpace();
        result.LinearityTableJson.Should().Contain("ErrorCorrection");
    }

    [Fact]
    public void ComputeQuickZeroOffset_CalculatesCorrectAdjustedOffset()
    {
        // For targetTrue = 0.0, currentRaw = 1.2345, currentGain = 1.0
        // newOffset = currentRaw - (targetTrue / Gain) = 1.2345 - 0 = 1.2345
        double offset1 = _service.ComputeQuickZeroOffset(1.2345, 0.0, 1.0);
        offset1.Should().BeApproximately(1.2345, 1e-6);

        // For targetTrue = 10.0000 mm, currentRaw = 12.0000, currentGain = 2.0
        // newOffset = 12.0000 - (10.0000 / 2.0) = 12.0000 - 5.0000 = 7.0000
        double offset2 = _service.ComputeQuickZeroOffset(12.0000, 10.0000, 2.0);
        offset2.Should().BeApproximately(7.0000, 1e-6);

        // Verification: Gain * (raw - offset) = 2.0 * (12.0 - 7.0) = 2.0 * 5.0 = 10.0000 mm
        (2.0 * (12.0000 - offset2)).Should().BeApproximately(10.0000, 1e-6);
    }

    [Fact]
    public void CheckDueDate_EvaluatesActiveExpiringSoonAndExpiredCorrectly()
    {
        // 1. Expired (in the past)
        var past = DateTime.UtcNow.AddHours(-2);
        var statusExpired = _service.CheckDueDate(past, TimeSpan.FromDays(7));
        statusExpired.IsExpired.Should().BeTrue();
        statusExpired.IsExpiringSoon.Should().BeFalse();

        // 2. Expiring soon (within 7 days)
        var soon = DateTime.UtcNow.AddDays(3);
        var statusSoon = _service.CheckDueDate(soon, TimeSpan.FromDays(7));
        statusSoon.IsExpired.Should().BeFalse();
        statusSoon.IsExpiringSoon.Should().BeTrue();

        // 3. Fully Active (30 days remaining)
        var active = DateTime.UtcNow.AddDays(30);
        var statusActive = _service.CheckDueDate(active, TimeSpan.FromDays(7));
        statusActive.IsExpired.Should().BeFalse();
        statusActive.IsExpiringSoon.Should().BeFalse();
    }

    [Fact]
    public async Task SaveCalibrationAsync_DeactivatesPreviousAndLogsAudit()
    {
        // Setup channel & user
        var user = new User { Name = "Tech1", Role = UserRole.Operator };
        await _unitOfWork.Users.AddAsync(user);

        var dev = new Device { Name = "Dev1", DriverId = "Simulator", ConnectionJson = "{}" };
        await _unitOfWork.Devices.AddAsync(dev);
        await _unitOfWork.SaveChangesAsync();

        var channel = new Channel { DeviceId = dev.Id, Name = "Probe01", InputIndex = 0 };
        await _unitOfWork.Channels.AddAsync(channel);
        await _unitOfWork.SaveChangesAsync();

        // Save first calibration
        var cal1 = await _service.SaveCalibrationAsync(
            channel.Id, user.Id, [], 1.0, 0.0, null, DateTime.UtcNow.AddDays(30));

        cal1.IsActive.Should().BeTrue();

        // Save second calibration for same channel
        var cal2 = await _service.SaveCalibrationAsync(
            channel.Id, user.Id, [], 1.05, 0.01, null, DateTime.UtcNow.AddDays(60));

        cal2.IsActive.Should().BeTrue();

        // Verify cal1 is deactivated
        var refreshedCal1 = await _unitOfWork.Calibrations.GetByIdAsync(cal1.Id);
        refreshedCal1!.IsActive.Should().BeFalse();

        // Verify audit log has records
        var audits = await _unitOfWork.Audit.GetRecentAsync(10);
        audits.Should().Contain(a => a.Action == "CALIBRATION_COMPLETED" && a.EntityId == cal2.Id);
    }

    [Fact]
    public async Task AuthorizeSupervisorOverrideAsync_LogsSupervisorAuditWhenValid()
    {
        var supervisor = new User { Name = "Super1", Role = UserRole.Supervisor };
        var operatorUser = new User { Name = "Oper1", Role = UserRole.Operator };
        await _unitOfWork.Users.AddAsync(supervisor);
        await _unitOfWork.Users.AddAsync(operatorUser);

        var dev = new Device { Name = "Dev1", DriverId = "Simulator", ConnectionJson = "{}" };
        await _unitOfWork.Devices.AddAsync(dev);
        await _unitOfWork.SaveChangesAsync();

        var channel = new Channel { DeviceId = dev.Id, Name = "Probe01", InputIndex = 0 };
        await _unitOfWork.Channels.AddAsync(channel);
        await _unitOfWork.SaveChangesAsync();

        // Non-supervisor should be rejected
        bool operOverride = await _service.AuthorizeSupervisorOverrideAsync(
            channel.Id, operatorUser.Id, "Production deadline");
        operOverride.Should().BeFalse();

        // Supervisor should be approved
        bool superOverride = await _service.AuthorizeSupervisorOverrideAsync(
            channel.Id, supervisor.Id, "Authorized for shift 2 until recalibration on shift 3");
        superOverride.Should().BeTrue();

        var audits = await _unitOfWork.Audit.GetRecentAsync(10);
        audits.Should().Contain(a => a.Action == "CALIBRATION_EXPIRY_OVERRIDE" && a.UserId == supervisor.Id);
    }
}
