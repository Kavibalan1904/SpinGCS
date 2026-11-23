namespace SpinGCS.Domain.Enums;

public enum UserRole
{
    Operator,
    Supervisor,
    Admin
}

public enum ChannelUnit
{
    Mm,
    Um,
    Inch
}

public enum FilterType
{
    None,
    MovingAverage,
    Median
}

public enum ReadingMode
{
    Instant,
    Hold,
    Min,
    Max,
    Tir
}

public enum MeasurementStatus
{
    Ok,
    Warning,
    Reject
}
