using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Lumenscope.Controls;
using Lumenscope.Engine;
using Lumenscope.Models;

namespace Lumenscope.ViewModels;

/// <summary>A category and value for the charts. The charts read Label and Value by name.</summary>
public sealed class ChartPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(ChartPoint))]
    public ChartPoint(string label, double value) { Label = label; Value = value; }
    public string Label { get; }
    public double Value { get; }
}

public sealed partial class SpecimenItem : ObservableObject
{
    public SpecimenItem(Specimen specimen) => Specimen = specimen;
    public Specimen Specimen { get; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    public string Name => Specimen.Name;
    public string Latin => Specimen.Latin;
    public string Accession => Specimen.Accession;
    public string Note => Specimen.Note;
    public string Description => Specimen.Description;
}

public sealed class StainOption
{
    public StainOption(StainKind kind, string description, string swatchA, string swatchB)
    {
        Kind = kind; Description = description;
        SwatchA = new SolidColorBrush(Color.Parse(swatchA)); SwatchB = new SolidColorBrush(Color.Parse(swatchB));
    }
    public StainKind Kind { get; }
    public string Label => StainProfile.Label(Kind);
    public string Description { get; }
    public IBrush SwatchA { get; }
    public IBrush SwatchB { get; }

    public static StainOption[] All { get; } =
    {
        new(StainKind.HE, "Haematoxylin stains nuclei blue-purple; eosin stains cytoplasm, collagen and muscle pink.", "#5B3F8C", "#E58FB4"),
        new(StainKind.Trichrome, "Collagen turns blue, muscle and cytoplasm red, nuclei dark.", "#2F5FA8", "#C8323C"),
        new(StainKind.Pas, "Carbohydrate-rich basement membranes, brush borders, mucin and glycogen turn magenta.", "#B0308A", "#7486B8"),
        new(StainKind.Ihc, "A brown chromogen marks an invented target over a pale blue counterstain. Illustrative only.", "#7A4A23", "#9FB0D0"),
    };
}

public sealed class ToolItem
{
    public ToolItem(CanvasTool tool, string name, string hint) { Tool = tool; Name = name; Hint = hint; }
    public CanvasTool Tool { get; }
    public string Name { get; }
    public string Hint { get; }
    public Geometry Icon => Icons.Tool(Tool);

    public static ToolItem[] All { get; } =
    {
        new(CanvasTool.Pan, "Pan", "Drag to move, wheel to zoom, Alt+wheel to rotate"),
        new(CanvasTool.Select, "Select", "Select an annotation, drag its handles or move it"),
        new(CanvasTool.Freehand, "Freehand", "Draw a closed outline"),
        new(CanvasTool.Polygon, "Polygon", "Click vertices; double-click or Enter to close"),
        new(CanvasTool.Ellipse, "Ellipse", "Drag a bounding box"),
        new(CanvasTool.Distance, "Distance", "Drag to measure a length"),
        new(CanvasTool.Area, "Area", "Drag a rectangle to measure an area"),
        new(CanvasTool.Point, "Point", "Click to place a marker"),
        new(CanvasTool.Text, "Text", "Click to place a note"),
        new(CanvasTool.Inspect, "Inspect", "Click a cell after running analysis"),
    };
}

public sealed class ColourSwatch
{
    public ColourSwatch(string hex) { Hex = hex; Brush = new SolidColorBrush(Color.Parse(hex)); }
    public string Hex { get; }
    public IBrush Brush { get; }
}

/// <summary>One objective on the turret; IsActive lights it when the view is within ~8% of its magnification.</summary>
public sealed partial class ObjectiveItem : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    public ObjectiveItem(double magnification) => Magnification = magnification;
    public double Magnification { get; }
    public string Label => $"{Magnification:0}×";
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] public partial bool IsActive { get; set; }
}
