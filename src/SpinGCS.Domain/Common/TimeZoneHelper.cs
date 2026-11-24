using System.Globalization;

namespace SpinGCS.Domain.Common;

public static class TimeZoneHelper
{
    public const string TimeZoneCode = "IST";
    public const string TimeZoneDisplayName = "India Standard Time (UTC+05:30)";
    public static readonly TimeSpan IstOffset = TimeSpan.FromHours(5.5);

    private static readonly Lazy<TimeZoneInfo> _istZone = new(ResolveIstTimeZone);

    public static TimeZoneInfo IstZone => _istZone.Value;

    private static TimeZoneInfo ResolveIstTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
        }
        catch
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
            }
            catch
            {
                return TimeZoneInfo.CreateCustomTimeZone(
                    TimeZoneCode,
                    IstOffset,
                    TimeZoneDisplayName,
                    TimeZoneDisplayName);
            }
        }
    }

    public static DateTime ToIst(DateTime utc)
    {
        var utcKind = utc.Kind == DateTimeKind.Utc ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(utcKind, IstZone);
    }

    public static DateTime? ToIst(DateTime? utc)
    {
        return utc.HasValue ? ToIst(utc.Value) : null;
    }

    public static DateTime NowIst => ToIst(DateTime.UtcNow);

    public static string FormatIst(DateTime utc, string format = "yyyy-MM-dd HH:mm:ss")
    {
        return ToIst(utc).ToString(format, CultureInfo.InvariantCulture);
    }

    public static string FormatIstWithZone(DateTime utc, string format = "yyyy-MM-dd HH:mm:ss 'IST'")
    {
        return ToIst(utc).ToString(format, CultureInfo.InvariantCulture);
    }
}
