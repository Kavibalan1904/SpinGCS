using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SpinGCS.Application.Acquisition;
using SpinGCS.Application.Devices;
using SpinGCS.Domain.Entities;
using SpinGCS.Domain.Enums;
using SpinGCS.Drivers.Abstractions;
using SpinGCS.Infrastructure.Drivers;
using SpinGCS.Infrastructure.Persistence;
using SpinGCS.Infrastructure.Repositories;
using Xunit;

namespace SpinGCS.Application.Tests;

public class DeviceManagementServiceTests : IDisposable
{
    private readonly DeviceManagementService _service;
    private readonly SpinGcsDbContext _dbContext;
    private readonly IProbeDriverFactory _driverFactory;
    private readonly SqliteConnection _connection;

    public DeviceManagementServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<SpinGcsDbContext>()
            .UseSqlite(_connection)
            .Options;

        _dbContext = new SpinGcsDbContext(options);
        _dbContext.Database.EnsureCreated();
        var unitOfWork = new UnitOfWork(_dbContext);
        _driverFactory = new ProbeDriverFactory();
        _service = new DeviceManagementService(unitOfWork, _driverFactory, NullLogger<DeviceManagementService>.Instance);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task SaveDeviceAsync_CreatesAndUpdatesWithAudit()
    {
        var dev = new Device
        {
            Name = "Modbus Box 1",
            DriverId = "Modbus",
            ConnectionJson = "{\"PortName\":\"COM3\"}",
            Enabled = true
        };

        var saved = await _service.SaveDeviceAsync(dev, userId: 1);
        saved.Id.Should().BeGreaterThan(0);

        var retrieved = await _service.GetDeviceByIdAsync(saved.Id);
        retrieved.Should().NotBeNull();
        retrieved!.Name.Should().Be("Modbus Box 1");

        // Update
        retrieved.Name = "Modbus Box 1 Updated";
        await _service.SaveDeviceAsync(retrieved, userId: 1);

        var updated = await _service.GetDeviceByIdAsync(saved.Id);
        updated!.Name.Should().Be("Modbus Box 1 Updated");
    }

    [Fact]
    public async Task DeleteDeviceAsync_PerformsSoftDelete()
    {
        var dev = new Device
        {
            Name = "Temp Box",
            DriverId = "Simulator",
            ConnectionJson = "{}",
            Enabled = true
        };

        var saved = await _service.SaveDeviceAsync(dev, userId: 1);
        await _service.DeleteDeviceAsync(saved.Id, userId: 1);

        var deleted = await _service.GetDeviceByIdAsync(saved.Id);
        deleted.Should().BeNull(); // QueryFilter !IsDeleted hides it

        var raw = await _dbContext.Devices.IgnoreQueryFilters().FirstOrDefaultAsync(d => d.Id == saved.Id);
        raw.Should().NotBeNull();
        raw!.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task TestLiveSignalAsync_SimulatorDriver_ReturnsValidSample()
    {
        string driverId = "Simulator";
        string connectionJson = "{\"SampleRateHz\":50,\"ChannelCount\":4,\"Seed\":42}";
        int inputIndex = 0;

        var result = await _service.TestLiveSignalAsync(driverId, connectionJson, inputIndex);

        result.Success.Should().BeTrue();
        result.Quality.Should().Be(SampleQuality.Good);
        result.RawUnit.Should().Be("mm");
    }
}
