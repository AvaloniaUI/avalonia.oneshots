using System.Collections.Generic;
using ProcessStudio.Model;

namespace ProcessStudio.ViewModels;

public enum LibraryKind { Equipment, Pipe, Instrument }

/// <summary>One entry in the equipment library drawer.</summary>
public sealed class LibraryItem
{
    public required string Title { get; init; }
    public required string Caption { get; init; }
    public required string Code { get; init; }
    public LibraryKind Kind { get; init; }
    public EqType Equipment { get; init; }
    public InstKind Instrument { get; init; }

    private static LibraryItem Eq(EqType t, string caption) => new()
    {
        Title = EqCatalog.Get(t).Title, Caption = caption, Code = EqCatalog.Get(t).Prefix, Kind = LibraryKind.Equipment, Equipment = t,
    };

    private static LibraryItem Inst(InstKind k, string caption) => new()
    {
        Title = $"{Model.Instrument.Quantity(k)} transmitter", Caption = caption, Code = k.ToString(), Kind = LibraryKind.Instrument, Instrument = k,
    };

    public static IReadOnlyList<LibraryItem> Vessels { get; } = new[]
    {
        Eq(EqType.Feed, "Off-sheet supply · 7 m³"),
        Eq(EqType.Mixer, "Baffled, agitated · 6 m³"),
        Eq(EqType.Reactor, "Jacketed, twin impeller · 7 m³"),
        Eq(EqType.Column, "Trays or packing · 5 m³"),
        Eq(EqType.Filter, "Media bed, backwash · 3 m³"),
        Eq(EqType.Storage, "Heated, batch dispatch · 14 m³"),
    };

    public static IReadOnlyList<LibraryItem> Inline { get; } = new[]
    {
        Eq(EqType.Pump, "Centrifugal · variable speed"),
        Eq(EqType.Exchanger, "Shell and tube · set-point"),
        Eq(EqType.Valve, "Globe control valve"),
    };

    public static IReadOnlyList<LibraryItem> Lines { get; } = new[]
    {
        new LibraryItem { Title = "Process line", Caption = "Drop on equipment, tap an inlet", Code = "2\"", Kind = LibraryKind.Pipe },
        Inst(InstKind.TT, "Drop onto equipment"),
        Inst(InstKind.PT, "Drop onto equipment"),
        Inst(InstKind.LT, "Drop onto equipment"),
        Inst(InstKind.FT, "Drop onto equipment"),
    };
}
