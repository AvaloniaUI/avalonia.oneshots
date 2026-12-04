using Avalonia.Data.Converters;
using Avalonia.Media;
using ColdStorageMonitor.Models;

namespace ColdStorageMonitor.Presentation;

/// <summary>Maps a <see cref="Priority"/> to the colours used to draw it.</summary>
public static class PriorityConverters
{
    private static readonly IBrush Neutral = new SolidColorBrush(Color.Parse("#263241")).ToImmutable();

    public static readonly IValueConverter Solid =
        new FuncValueConverter<Priority, IBrush>(Palette.Solid);

    public static readonly IValueConverter Soft =
        new FuncValueConverter<Priority, IBrush>(Palette.Soft);

    /// <summary>Border for a card: coloured when something is wrong, neutral otherwise.</summary>
    public static readonly IValueConverter CardBorder =
        new FuncValueConverter<Priority, IBrush>(p => p == Priority.None ? Neutral : Palette.Solid(p));

    /// <summary>Fill for a level meter: the cold accent when normal, the status colour otherwise.</summary>
    public static readonly IValueConverter Meter =
        new FuncValueConverter<Priority, IBrush>(p => p == Priority.None ? Palette.Cold : Palette.Solid(p));

    public static readonly IValueConverter IsRaised =
        new FuncValueConverter<Priority, bool>(p => p != Priority.None);
}

/// <summary>Badge colours for equipment, where "normal" has more than one look (running, idle, open, closed).</summary>
public static class EquipmentConverters
{
    private static readonly IBrush MutedSoft = new SolidColorBrush(Color.Parse("#335D6B7C")).ToImmutable();
    private static readonly IBrush MutedText = new SolidColorBrush(Color.Parse("#9FB0C3")).ToImmutable();
    private static readonly IBrush ColdSoft = new SolidColorBrush(Color.Parse("#2638BDF8")).ToImmutable();

    public static readonly IMultiValueConverter CompressorFill =
        new FuncMultiValueConverter<object?, IBrush>(values => Compressor(values, soft: true));

    public static readonly IMultiValueConverter CompressorText =
        new FuncMultiValueConverter<object?, IBrush>(values => Compressor(values, soft: false));

    public static readonly IMultiValueConverter DoorFill =
        new FuncMultiValueConverter<object?, IBrush>(values => Door(values, soft: true));

    public static readonly IMultiValueConverter DoorText =
        new FuncMultiValueConverter<object?, IBrush>(values => Door(values, soft: false));

    private static IBrush Compressor(System.Collections.Generic.IEnumerable<object?> values, bool soft)
    {
        var status = CompressorStatus.Idle;
        var priority = Priority.None;
        foreach (var value in values)
        {
            if (value is CompressorStatus s) status = s;
            if (value is Priority p) priority = p;
        }

        if (priority == Priority.None && status == CompressorStatus.Idle)
        {
            return soft ? MutedSoft : MutedText;
        }

        return soft ? Palette.Soft(priority) : Palette.Solid(priority);
    }

    private static IBrush Door(System.Collections.Generic.IEnumerable<object?> values, bool soft)
    {
        var open = false;
        var priority = Priority.None;
        foreach (var value in values)
        {
            if (value is bool b) open = b;
            if (value is Priority p) priority = p;
        }

        if (priority != Priority.None)
        {
            return soft ? Palette.Soft(priority) : Palette.Solid(priority);
        }

        return open ? (soft ? ColdSoft : Palette.Cold) : (soft ? MutedSoft : MutedText);
    }
}
