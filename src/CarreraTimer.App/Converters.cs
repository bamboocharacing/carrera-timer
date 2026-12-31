using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using CarreraTimer.App.Localization;
using CarreraTimer.Storage;

namespace CarreraTimer.App;

/// <summary>Converts an enum value to the text "{parameter}_{value}".</summary>
public sealed class EnumTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null ? "" : Localizer.Instance[$"{parameter}_{value}"];

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class ControllerBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        ControllerColor.Red => Create(0xE5, 0x39, 0x35),
        ControllerColor.Blue => Create(0x2F, 0x7D, 0xF6),
        ControllerColor.Yellow => Create(0xFD, 0xD8, 0x35),
        ControllerColor.Green => Create(0x43, 0xA0, 0x47),
        ControllerColor.Orange => Create(0xFB, 0x8C, 0x00),
        ControllerColor.White => Create(0xF5, 0xF5, 0xF5),
        ControllerColor.Black => Create(0x00, 0x00, 0x00),
        ControllerColor.Purple => Create(0x8E, 0x44, 0xCC),
        ControllerColor.Pink => Create(0xEC, 0x5F, 0xA5),
        ControllerColor.Gray => Create(0x8A, 0x93, 0x9E),
        _ => Brushes.Transparent,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush Create(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
