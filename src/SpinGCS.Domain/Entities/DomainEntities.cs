using SpinGCS.Domain.Enums;

namespace SpinGCS.Domain.Entities;

public abstract class EntityBase
{
    public int Id { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; set; }
    public bool IsDeleted { get; set; }
}

public class User : EntityBase
{
    public string Name { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Operator;
    public string PasswordHash { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public bool CanCalibrate { get; set; }
    public bool CanManageParts { get; set; }
    public bool CanManageDevices { get; set; }
    public bool CanExportReports { get; set; }
    public bool CanViewAudit { get; set; }
    public bool CanManageSettings { get; set; }
}

public class Device : EntityBase
{
    public string Name { get; set; } = string.Empty;
    public string DriverId { get; set; } = string.Empty;
    public string ConnectionJson { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public List<Channel> Channels { get; set; } = [];
}

public class Channel : EntityBase
{
    public int DeviceId { get; set; }
    public Device? Device { get; set; }
    public string Name { get; set; } = string.Empty;
    public int InputIndex { get; set; }
    public ChannelUnit Units { get; set; } = ChannelUnit.Mm;
    public int DecimalPlaces { get; set; } = 4;
    public FilterType FilterType { get; set; } = FilterType.None;
    public int FilterWindow { get; set; } = 5;
    public double SampleRateHz { get; set; } = 50.0;
    public ReadingMode ReadingMode { get; set; } = ReadingMode.Instant;
}

public class CalibrationPoint
{
    public double RawValue { get; set; }
    public double TrueValue { get; set; }
}

public class Calibration : EntityBase
{
    public int ChannelId { get; set; }
    public Channel? Channel { get; set; }
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public int UserId { get; set; }
    public User? User { get; set; }
    public string PointsJson { get; set; } = "[]";
    public double Gain { get; set; } = 1.0;
    public double Offset { get; set; }
    public string? LinearityTableJson { get; set; }
    public DateTime ExpiresUtc { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Part : EntityBase
{
    public string Name { get; set; } = string.Empty;
    public string Revision { get; set; } = "1.0";
    public string DrawingRef { get; set; } = string.Empty;
    public bool Active { get; set; } = true;
    public List<Characteristic> Characteristics { get; set; } = [];
}

public class Characteristic : EntityBase
{
    public int PartId { get; set; }
    public Part? Part { get; set; }
    public string Name { get; set; } = string.Empty;
    public int ChannelId { get; set; }
    public Channel? Channel { get; set; }
    public decimal Nominal { get; set; }
    public decimal Usl { get; set; }
    public decimal Lsl { get; set; }
    public double WarningPercent { get; set; } = 80.0;
    public int SubgroupSize { get; set; } = 5;
    public string? FormulaJson { get; set; }
}

public class Batch : EntityBase
{
    public int PartId { get; set; }
    public Part? Part { get; set; }
    public string Lot { get; set; } = string.Empty;
    public string Shift { get; set; } = string.Empty;
    public string ScannerId { get; set; } = string.Empty;
    public int UserId { get; set; }
    public User? User { get; set; }
    public DateTime StartUtc { get; set; } = DateTime.UtcNow;
    public DateTime? EndUtc { get; set; }
}

public class Measurement : EntityBase
{
    public int BatchId { get; set; }
    public Batch? Batch { get; set; }
    public int CharacteristicId { get; set; }
    public Characteristic? Characteristic { get; set; }
    public decimal Value { get; set; }
    public MeasurementStatus Status { get; set; } = MeasurementStatus.Ok;
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public int SubgroupNo { get; set; } = 1;
    public int CalibrationId { get; set; }
    public Calibration? Calibration { get; set; }
}

public class AuditEvent
{
    public int Id { get; set; }
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public int UserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public int EntityId { get; set; }
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
}
