using System;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Lumenscope.Engine;

namespace Lumenscope.Models;

public enum JournalKind { Region, Capture, Observation, Bookmark }

/// <summary>A journal page: a remembered camera position with a thumbnail and the reader's notes.</summary>
public sealed partial class JournalEntry : ObservableObject
{
    public JournalEntry(JournalKind kind, Specimen specimen, double x, double y, double umPerPx, double rotation, double focus, StainKind stain)
    {
        Kind = kind; Specimen = specimen; X = x; Y = y; UmPerPx = umPerPx; Rotation = rotation; Focus = focus; Stain = stain;
        Created = DateTime.Now;
        Title = $"{KindName(kind)} · {specimen.Name}";
    }

    public JournalKind Kind { get; }
    public Specimen Specimen { get; }
    public double X { get; }
    public double Y { get; }
    public double UmPerPx { get; }
    public double Rotation { get; }
    public double Focus { get; }
    public StainKind Stain { get; }
    public DateTime Created { get; }

    [ObservableProperty] public partial string Title { get; set; }
    [ObservableProperty] public partial string Notes { get; set; } = "";
    [ObservableProperty] public partial Bitmap? Thumbnail { get; set; }
    [ObservableProperty] public partial bool InReport { get; set; } = true;
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial int FigureNumber { get; set; }

    public string KindLabel => KindName(Kind);
    public string Magnification => $"{10.0 / UmPerPx:0.#}×";
    public string Coordinates => $"{X / 1000:0.000}, {Y / 1000:0.000} mm";
    public string StainLabel => StainProfile.Label(Stain);
    public string Stamp => Created.ToString("d MMM · HH:mm");
    public Avalonia.Media.Geometry Icon => Lumenscope.Controls.Icons.Journal(Kind);

    public static string KindName(JournalKind k) => k switch
    {
        JournalKind.Region => "Region",
        JournalKind.Capture => "Capture",
        JournalKind.Observation => "Observation",
        _ => "Bookmark"
    };
}
