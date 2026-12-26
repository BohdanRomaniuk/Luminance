using System.Globalization;
using Luminance.Core.Effects;
using Luminance.Core.Preview;
using Luminance.ViewModels;
using Luminance.ViewModels.Scans;

namespace Luminance.App.Controls;

/// <summary>0xRRGGBB of an LED as the screen shows it.</summary>
public sealed class LedColorConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Of(LightColor.FromHex(value is int rgb ? rgb : 0));

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();

    internal static Color Of(LightColor led)
    {
        LightColor c = ScreenColor.Of(led);
        return Color.FromRgb((byte)c.R, (byte)c.G, (byte)c.B);
    }
}

public sealed class NotConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>Strength of a Wi-Fi in words, from its decibels.</summary>
public sealed class SignalConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        >= -60 => Text.Of("strong signal"),
        >= -75 => Text.Of("good signal"),
        _ => Text.Of("weak signal"),
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>The colour in which the map shows LEDs of a kind.</summary>
public sealed class LedKindConverter : IValueConverter
{
    internal static LightColor ColorOf(LedKind kind) => kind switch
    {
        LedKind.Measured => new LightColor(91, 209, 139),
        LedKind.OneSide => new LightColor(255, 180, 60),
        LedKind.Between => new LightColor(255, 122, 107),
        LedKind.ByHand => new LightColor(105, 165, 255),
        _ => new LightColor(90, 102, 112),
    };

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        LightColor c = ColorOf(value is LedKind kind ? kind : LedKind.Off);
        return new SolidColorBrush(Color.FromRgb((byte)c.R, (byte)c.G, (byte)c.B));
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
