using System.Globalization;
using System.Windows.Data;

namespace CrypTrap.Controls;

public class FillConverter : IMultiValueConverter
{
    public static readonly FillConverter Instance = new();

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var fill = values.Length > 0 && values[0] is double f ? f : 0;
        var width = values.Length > 1 && values[1] is double w ? w : 0;
        return Math.Max(fill > 0 ? 6 : 0, fill * width);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
