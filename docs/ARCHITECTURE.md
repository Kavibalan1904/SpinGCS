# Spin GCS Architecture Documentation

## 1. System Overview
Spin GCS is a high-reliability Windows desktop dimensional gauge-control and Statistical Process Control (SPC) application built on .NET 8 LTS and WPF. It interfaces with dimensional displacement probes (such as Marposs H10 LVDT probes connected through an external interface box), converts raw physical signals into calibrated engineering dimensions, judges them against engineering tolerances in real-time, stores measurement history with full traceability, and performs statistical process capability evaluations.

## 2. Solution Structure & Clean Architecture Boundaries

```
SpinGCS.sln
  src/
    SpinGCS.Domain/                 Entities, Value Objects, Enums (Strictly 0 external dependencies)
    SpinGCS.Spc/                    Pure math functions: X-bar R, I-MR, Capability, Run Rules (0 external dependencies)
    SpinGCS.Drivers.Abstractions/   IProbeDriver, RawSample, DeviceConfig, DeviceStatus, SampleQuality
    SpinGCS.Drivers.Simulator/      Deterministic test & demo driver with noise, drift, and fault injection
    SpinGCS.Drivers.Modbus/         Modbus RTU and TCP drivers with auto-reconnect
    SpinGCS.Drivers.SerialAscii/    Configurable Serial ASCII stream/poll driver
    SpinGCS.Application/            Acquisition engine, calibration logic, measurement sessions, security
    SpinGCS.Infrastructure/         EF Core SQLite, Repository implementations, Serilog, File export
    SpinGCS.App/                    WPF Shell, MVVM ViewModels, Navigation Rail, Industrial Themes
  tests/
    SpinGCS.Spc.Tests/              Unit tests for all statistical and capability math
    SpinGCS.Application.Tests/      Unit tests for acquisition, calibration math, and tolerance logic
    SpinGCS.Drivers.Tests/          Unit tests for Modbus decoding, serial framing, and simulator
    SpinGCS.Integration.Tests/      Multi-channel soak tests (8 channels @ 50 Hz) and fault recovery
  docs/
    ARCHITECTURE.md                 System architecture and design decisions
    HARDWARE.md                     Signal chain specification and hardware unknowns
    USER_MANUAL.md                  User documentation and operating procedures
    DEFERRED.md                     Deferred features and Stage 2 backlog
```

## 3. Data Representation and Rounding Strategy

### Representation Choices
* **Raw Probe Signals & Filters (`double`)**: The raw analog-to-digital signal chain, calibration conversions, and digital filters (Moving Average, Median) operate on 64-bit IEEE 754 floating-point (`double`) values. This ensures high throughput for high-frequency signal streaming (50 Hz across 16+ channels) without boxing or decimal overhead.
* **Dimensional Measurements & Limits (`decimal`)**: Final stored measurements, Nominal values, USL, LSL, and tolerance boundaries are stored and represented as `decimal`.
* **Explicit Rounding Rules**:
  * Final engineering values are rounded to the channel's configured `DecimalPlaces` (typically 3 or 4 places for mm, 0 for µm, 4 or 5 for inches).
  * Rounding mode: **`MidpointRounding.AwayFromZero`** (Commercial/Engineering half-up rounding).
  * Statistical metrics (Mean, Sigma, Range, UCL, LCL, Cp, Cpk, Pp, Ppk) are calculated at double precision and rounded explicitly to 4 decimal places at presentation boundary unless configured otherwise.

### Culture and Timestamps
* **Culture**: All numerical string parsing, serialization, and file I/O strictly enforce `CultureInfo.InvariantCulture`.
* **Timestamps**: All timestamps throughout domain entities, drivers, measurements, and audit events use UTC (`DateTime.UtcNow`). Timestamps are serialized using ISO 8601 (`yyyy-MM-ddTHH:mm:ss.ffffffZ`). Display conversion to local operator time occurs solely in UI view binding.

## 4. Multi-Probe Driver & Concurrency Architecture

### Driver Abstraction (`IProbeDriver`)
```csharp
public interface IProbeDriver : IAsyncDisposable
{
    string DriverId { get; }
    DeviceStatus Status { get; }
    event EventHandler<DeviceStatus> StatusChanged;
    Task ConnectAsync(DeviceConfig config, CancellationToken ct);
    Task DisconnectAsync(CancellationToken ct);
    IAsyncEnumerable<RawSample> StreamAsync(int inputIndex, CancellationToken ct);
    Task<RawSample> ReadOnceAsync(int inputIndex, CancellationToken ct);
}
```

### Implemented Drivers (Phase 1)
1. **SimulatorDriver (`Simulator`)**:
   - Supports configurable waveforms: Sine, Ramp, Constant, Random Walk, Gaussian noise, and linear thermal drift.
   - Built-in fault injection: `Timeout`, `Saturation` (> 3.0 mm travel limit), `CableBreak`, and `Stale`.
   - Deterministic test reproducibility via pseudo-random seed parameter.
2. **InterfaceBoxDriver (`InterfaceBox`)**:
   - Configurable, profile-driven driver for external digitizer interface boxes.
   - Profile-driven parsing in JSON (`*.boxprofile.json`) supporting Regex and ByteOffset parsing, endianness, framing, and checksum verification (XOR, LRC, CRC-16).
   - Bundles `MockInterfaceBox`, an in-process TCP loopback server emulating hardware digitizers for complete hardware-free automated testing.
   - Emits raw `RawTrafficLogEntry` events (TX/RX, ASCII, Hex, Timestamp) consumed by the Protocol Analyser screen.
3. **ModbusDriver (`Modbus`)**:
   - Modbus TCP and RTU support.
   - Configurable Unit ID, register addresses, register counts, and poll intervals.
   - Full decoding for `Int16`, `UInt16`, `Int32`, `UInt32`, `Float32` across `BigEndian` (ABCD), `LittleEndian` (DCBA), `WordSwap` (CDAB), and `ByteSwap` (BADC).
   - Auto-reconnect with exponential back-off (100 ms to 5000 ms).
4. **SerialAsciiDriver (`SerialAscii`)**:
   - Supports Free-Running stream mode and Polled Request-Response mode.
   - Configurable COM port, baud rate, data bits, parity, stop bits, and terminator.
   - Dual parsing engine: Regex with named capture group `(?<val>...)` and fixed substring columns.

### High-Throughput Acquisition Pipeline
* **Isolation**: Each device represents a physical connection (COM, TCP, Simulator). Each channel represents an input on that device.
* **Bounded Queues**: Each channel maintains a dedicated `System.Threading.Channels.Channel<ChannelReading>` bounded queue (capacity 1024, `BoundedChannelFullMode.DropOldest`). A slow consumer or UI redraw lag can never backpressure hardware acquisition.
* **Fault Isolation**: A timeout or communication failure on one channel/device sets `SampleQuality.Fault` or `SampleQuality.Timeout` on that channel only. Other channels continue uninterrupted.
* **Last Known Value**: On fault, the acquisition service retains the last good reading greyed-out and logs the fault condition.

## 5. Security & Audit Logging
* **Append-Only Audit Trail**: Every user login, logout, calibration accept/reject, tolerance modification, and device configuration change creates an immutable `AuditEvent` with `BeforeJson` and `AfterJson`.
* **Soft Delete Only**: Measurements, calibrations, parts, and channels are flagged `IsDeleted = true`. No hard deletion SQL commands exist.
* **Authentication**: Password hashes use PBKDF2 with SHA-512 or Argon2id with unique cryptographic salt per user.

## 6. Stage 2 Hook Points (Architectural Provisions)
* **Plug-in Driver Loader**: Standardized driver discovery via interface reflection or DI container factory.
* **Derived Characteristics (`FormulaJson`)**: Characteristic entity includes reserved `FormulaJson` property for multi-channel algebraic combinations (e.g. `(Ch1 + Ch2) / 2` or `Ch1 - Ch2`).
* **External Integration Providers**: Repository abstraction decouples SQLite from future SQL Server, QDAS, or MES integrations.
