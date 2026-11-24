using System.Globalization;
using System.Windows.Data;
using SpinGCS.Domain.Common;

namespace SpinGCS.App.Converters;

public class UtcToIstConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null)
        {
            return string.Empty;
        }

        DateTime dt;
        if (value is DateTime d)
        {
            dt = d;
        }
        else if (value is string s && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var parsed))
        {
            dt = parsed;
        }
        else
        {
            return value.ToString();
        }

        string format = parameter as string ?? "yyyy-MM-dd HH:mm:ss";
        return TimeZoneHelper.FormatIst(dt, format);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
