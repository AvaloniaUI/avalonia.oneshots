using System;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using RadiologyWorkstation.Imaging;

namespace RadiologyWorkstation.ViewModels;

public enum ToolKind { Select, Pan, Zoom, WindowLevel, Distance, Angle, Ellipse, Text }

public enum LayoutKind { Single, Dual, Quad }

public enum AnnotationKind { Distance, Angle, Ellipse, Text }

public sealed record WindowPreset(string Key, string Name, double Width, double Center)
{
    public static readonly WindowPreset Soft = new("Soft", "SOFT TISSUE", 400, 40);
    public static readonly WindowPreset Lung = new("Lung", "LUNG", 1500, -600);
    public static readonly WindowPreset Bone = new("Bone", "BONE", 2000, 400);
    public static readonly WindowPreset Brain = new("Brain", "BRAIN", 80, 40);
    public static readonly WindowPreset Scout = new("Scout", "TOPOGRAM", 2000, 0);

    public static WindowPreset? Find(string key) => key switch
    {
        "Soft" => Soft, "Lung" => Lung, "Bone" => Bone, "Brain" => Brain, "Scout" => Scout, _ => null,
    };
}

/// <summary>One bar of the intensity histogram. The chart reads Label and Value by name.</summary>
public sealed class HistogramBin
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(HistogramBin))]
    public HistogramBin(string label, double value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }
    public double Value { get; }
}

public partial class PropertyRow : ObservableObject
{
    public PropertyRow(string label) => Label = label;

    public string Label { get; }

    [ObservableProperty]
    public partial string Value { get; set; } = "";
}

public sealed record ShortcutRow(string Keys, string Action);

public partial class SeriesNode : ObservableObject
{
    public SeriesNode(StudyNode study, int number, string description, Orientation orientation, WindowPreset preset, int imageCount)
    {
        Study = study;
        Number = number;
        Description = description;
        Orientation = orientation;
        Preset = preset;
        ImageCount = imageCount;
    }

    public StudyNode Study { get; }
    public int Number { get; }
    public string Description { get; }
    public Orientation Orientation { get; }
    public WindowPreset Preset { get; }
    public int ImageCount { get; }
    public string Modality => "CT";
    public string NumberText => $"S{Number:00}";
    public string CountText => ImageCount == 1 ? "1 IMG" : $"{ImageCount} IMG";
    public string PlaneText => Orientation switch
    {
        Orientation.Axial => "AX",
        Orientation.Coronal => "COR",
        Orientation.Sagittal => "SAG",
        _ => "TOPO",
    };

    [ObservableProperty]
    public partial Bitmap? Thumbnail { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

public partial class StudyNode : ObservableObject
{
    public StudyNode(string key, string description, string date, string time, string accession, PhantomSpec spec)
    {
        Key = key;
        Description = description;
        Date = date;
        Time = time;
        Accession = accession;
        Spec = spec;
    }

    public string Key { get; }
    public string Description { get; }
    public string Date { get; }
    public string Time { get; }
    public string Accession { get; }
    public PhantomSpec Spec { get; }
    public Volume? Volume { get; set; }
    public ObservableCollection<SeriesNode> Series { get; } = new();

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "NEARLINE";

    [ObservableProperty]
    public partial bool IsRetrieving { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }
}

public partial class ViewportState : ObservableObject
{
    public ViewportState(int index) => Index = index;

    public int Index { get; }
    public int SeriesNumber { get; set; }

    [ObservableProperty]
    public partial Orientation Orientation { get; set; }

    [ObservableProperty]
    public partial double WindowWidth { get; set; } = 400;

    [ObservableProperty]
    public partial double WindowCenter { get; set; } = 40;

    [ObservableProperty]
    public partial bool Invert { get; set; }

    [ObservableProperty]
    public partial double Zoom { get; set; } = 1;

    [ObservableProperty]
    public partial double PanX { get; set; }

    [ObservableProperty]
    public partial double PanY { get; set; }

    [ObservableProperty]
    public partial string SeriesLabel { get; set; } = "";

    [ObservableProperty]
    public partial string PresetName { get; set; } = "SOFT TISSUE";

    [ObservableProperty]
    public partial string PresetKey { get; set; } = "Soft";

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    [ObservableProperty]
    public partial bool IsVisible { get; set; } = true;

    [ObservableProperty]
    public partial int Row { get; set; }

    [ObservableProperty]
    public partial int Column { get; set; }

    [ObservableProperty]
    public partial int RowSpan { get; set; } = 1;

    [ObservableProperty]
    public partial int ColumnSpan { get; set; } = 1;

    public void ApplyPreset(WindowPreset p)
    {
        WindowWidth = p.Width;
        WindowCenter = p.Center;
        PresetName = p.Name;
        PresetKey = p.Key;
    }
}

public partial class AnnotationModel : ObservableObject
{
    public AnnotationModel(int id, AnnotationKind kind, string studyKey, Orientation orientation, int slice, Point[] points)
    {
        Id = id;
        Kind = kind;
        StudyKey = studyKey;
        Orientation = orientation;
        Slice = slice;
        Points = points;
    }

    public int Id { get; }
    public AnnotationKind Kind { get; }
    public string StudyKey { get; }
    public Orientation Orientation { get; }
    public int Slice { get; }
    public Point[] Points { get; }
    public string[] OverlayLines { get; set; } = Array.Empty<string>();

    public string KindName => Kind switch
    {
        AnnotationKind.Distance => "DISTANCE",
        AnnotationKind.Angle => "ANGLE",
        AnnotationKind.Ellipse => "ELLIPSE ROI",
        _ => "TEXT",
    };

    public string Location => (Orientation switch
    {
        Orientation.Axial => "AX",
        Orientation.Coronal => "COR",
        Orientation.Sagittal => "SAG",
        _ => "TOPO",
    }) + " " + (Slice + 1);

    [ObservableProperty]
    public partial string Label { get; set; } = "";

    [ObservableProperty]
    public partial string Summary { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetail))]
    public partial string Note { get; set; } = "";

    /// <summary>True when the note adds something the summary line does not already show.</summary>
    public bool HasDetail => Kind != AnnotationKind.Text && Note.Length > 0;

    [ObservableProperty]
    public partial bool IsCompleted { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}
