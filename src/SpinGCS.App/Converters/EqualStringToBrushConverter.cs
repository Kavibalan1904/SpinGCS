using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace SpinGCS.App.Converters;

public class EqualStringToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush ActiveBrush = new(Color.FromRgb(187, 222, 251)); // Soft Blue #BBDEFB
    private static readonly SolidColorBrush InactiveBrush = new(Color.FromRgb(250, 250, 250)); // #FAFAFA

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        string? valStr = value?.ToString();
        string? paramStr = parameter?.ToString();
        return string.Equals(valStr, paramStr, StringComparison.OrdinalIgnoreCase) ? ActiveBrush : InactiveBrush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
