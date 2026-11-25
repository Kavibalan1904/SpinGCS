using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace SpinGCS.App.Converters;

public class BooleanToBrushConverter : IValueConverter
{
    private static readonly Brush DefaultTrueBrush = new SolidColorBrush(Color.FromRgb(46, 125, 50)); // #2E7D32 Green
    private static readonly Brush DefaultFalseBrush = new SolidColorBrush(Color.FromRgb(198, 40, 40)); // #C62828 Red

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool b = value is bool flag && flag;

        if (parameter is string paramStr && paramStr.Contains('|'))
        {
            var parts = paramStr.Split('|');
            if (parts.Length >= 2)
            {
                try
                {
                    var converter = new BrushConverter();
                    var trueBrush = (Brush?)converter.ConvertFromString(parts[0].Trim());
                    var falseBrush = (Brush?)converter.ConvertFromString(parts[1].Trim());
                    return b ? (trueBrush ?? DefaultTrueBrush) : (falseBrush ?? DefaultFalseBrush);
                }
                catch
                {
                    // Fall through to defaults
                }
            }
        }

        return b ? DefaultTrueBrush : DefaultFalseBrush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
