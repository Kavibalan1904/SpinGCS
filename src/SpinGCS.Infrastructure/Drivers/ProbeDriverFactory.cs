using SpinGCS.Application.Acquisition;
using SpinGCS.Drivers.Abstractions;
using SpinGCS.Drivers.InterfaceBox;
using SpinGCS.Drivers.Modbus;
using SpinGCS.Drivers.SerialAscii;
using SpinGCS.Drivers.Simulator;

namespace SpinGCS.Infrastructure.Drivers;

public class ProbeDriverFactory : IProbeDriverFactory
{
    private static readonly string[] SupportedDrivers =
    [
        SimulatorDriver.DriverIdentifier,
        InterfaceBoxDriver.DriverIdentifier,
        ModbusDriver.DriverIdentifier,
        SerialAsciiDriver.DriverIdentifier
    ];

    public IReadOnlyList<string> AvailableDriverIds => SupportedDrivers;

    public IProbeDriver CreateDriver(string driverId)
    {
        return driverId switch
        {
            SimulatorDriver.DriverIdentifier => new SimulatorDriver(),
            InterfaceBoxDriver.DriverIdentifier => new InterfaceBoxDriver(),
            ModbusDriver.DriverIdentifier => new ModbusDriver(),
            SerialAsciiDriver.DriverIdentifier => new SerialAsciiDriver(),
            _ => throw excitingException(driverId)
        };

        static NotSupportedException excitingException(string id) =>
            new($"Driver ID '{id}' is not registered. Registered drivers: {string.Join(", ", SupportedDrivers)}");
    }
}
