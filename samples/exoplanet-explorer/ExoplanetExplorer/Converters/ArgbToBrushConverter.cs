using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace ExoplanetExplorer.Converters;

/// <summary>Turns a packed ARGB value from the model into a brush, so view models stay free of UI types.</summary>
public sealed class ArgbToBrushConverter : IValueConverter
{
    public static readonly ArgbToBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is uint argb ? new ImmutableSolidColorBrush(Color.FromUInt32(argb)) : Brushes.Transparent;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
