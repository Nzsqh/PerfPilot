using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using PerfPilot.Core.Common;
using PerfPilot.Core.Localization;

namespace PerfPilot.App.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var flag = value is bool b && b;
        if (Invert)
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Visibility v && (v == Visibility.Visible) != Invert;
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture)
    {
        var visible = value is not null && (value is not string s || s.Length > 0);
        if (Invert)
        {
            visible = !visible;
        }

        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class BytesConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        long l => ByteSize.Format(l, Localizer.Instance.Language),
        int i => ByteSize.Format(i, Localizer.Instance.Language),
        double d => ByteSize.Format((long)d, Localizer.Instance.Language),
        _ => string.Empty,
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Couleur selon un pourcentage d'utilisation (vert → orange → rouge).</summary>
public sealed class PercentToBrushConverter : IValueConverter
{
    private static readonly Brush Low = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
    private static readonly Brush Medium = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
    private static readonly Brush High = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));

    static PercentToBrushConverter()
    {
        Low.Freeze();
        Medium.Freeze();
        High.Freeze();
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var v = value is double d ? d : 0;
        return v >= 85 ? High : v >= 60 ? Medium : Low;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
