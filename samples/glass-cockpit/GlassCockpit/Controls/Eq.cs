using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace GlassCockpit.Controls;

/// <summary>True when the bound value, as text, equals the converter parameter. Lights selector keys.</summary>
public sealed class Eq : IValueConverter
{
    public static readonly Eq Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => string.Equals(System.Convert.ToString(value, CultureInfo.InvariantCulture), parameter as string, StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Avalonia.Data.BindingOperations.DoNothing;
}
