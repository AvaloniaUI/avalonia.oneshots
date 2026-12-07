using System;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Taktwerk.Controls;
using Taktwerk.Sim;

namespace Taktwerk.ViewModels;

/// <summary>One sample for a chart. The charts read T and Value by name, so both must survive trimming.</summary>
public sealed class ChartPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(ChartPoint))]
    public ChartPoint(double t, double value)
    {
        T = t;
        Value = value;
    }

    public double T { get; }
    public double Value { get; }
}

/// <summary>One option in a segmented selector.</summary>
public sealed partial class Choice : ObservableObject
{
    public Choice(string key, string label, Action<Choice> pick)
    {
        Key = key;
        Label = label;
        PickCommand = new RelayCommand(() => pick(this));
    }

    public string Key { get; }
    public string Label { get; }
    public IRelayCommand PickCommand { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

public sealed partial class OpItem : ObservableObject
{
    public OpItem(Operation op, Action<OpItem> pick)
    {
        Op = op;
        Number = $"N{op.Number}";
        Title = op.Title;
        ToolText = $"{op.Tool.Label} {op.Tool.Short}";
        Stage = op.Stage;
        StageBrush = Ui.Brush(TimelineView.StageColour(op.Stage));
        DurationText = Geo.Clock(op.Duration)[3..];
        CutText = op.Rpm > 0 ? string.Create(Geo.Inv, $"S{op.Rpm} F{op.Feed:0}") : "PROBE CYCLE";
        PickCommand = new RelayCommand(() => pick(this));
    }

    public Operation Op { get; }
    public string Number { get; }
    public string Title { get; }
    public string ToolText { get; }
    public string Stage { get; }
    public IBrush StageBrush { get; }
    public string DurationText { get; }
    public string CutText { get; }
    public IRelayCommand PickCommand { get; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    [ObservableProperty]
    public partial bool IsDone { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }
}

public sealed partial class ToolItem : ObservableObject
{
    public ToolItem(ToolDef def, Action<ToolItem> pick)
    {
        Def = def;
        PickCommand = new RelayCommand(() => pick(this));
        LifeText = "";
        WearBrush = Ui.Brush(Ui.Green);
    }

    public ToolDef Def { get; }
    public string Label => Def.Label;
    public string Short => Def.Short;
    public IRelayCommand PickCommand { get; }

    [ObservableProperty]
    public partial double Wear { get; set; }

    [ObservableProperty]
    public partial string LifeText { get; set; }

    [ObservableProperty]
    public partial IBrush WearBrush { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial bool InSpindle { get; set; }

    [ObservableProperty]
    public partial bool InProgramme { get; set; }
}

public sealed partial class FeatureItem : ObservableObject
{
    public FeatureItem(int index, FeatureDef def, Action<FeatureItem> pick)
    {
        Index = index;
        Def = def;
        string dia = def.Kind == FeatureKind.Diameter ? "Ø" : "";
        Name = def.Name;
        KindText = def.Kind switch
        {
            FeatureKind.Diameter => "DIAMETER",
            FeatureKind.Depth => "DEPTH",
            _ => "LENGTH"
        };
        NominalText = dia + def.Nominal.ToString("0.000", Geo.Inv);
        MeasuredText = dia + def.Measured.ToString("0.000", Geo.Inv);
        DeviationText = def.Deviation.ToString("+0.000;-0.000;0.000", Geo.Inv);
        ToleranceText = string.Create(Geo.Inv, $"{def.TolPlus:+0.000;-0.000;0.000} / {def.TolMinus:+0.000;-0.000;0.000}");
        InTolerance = def.InTolerance;
        StatusText = def.InTolerance ? "PASS" : "FAIL";
        StatusBrush = Ui.Brush(def.InTolerance ? Ui.Green : Ui.Red);
        Note = def.Note;
        PickCommand = new RelayCommand(() => pick(this));
    }

    public int Index { get; }
    public FeatureDef Def { get; }
    public string Name { get; }
    public string KindText { get; }
    public string NominalText { get; }
    public string MeasuredText { get; }
    public string DeviationText { get; }
    public string ToleranceText { get; }
    public bool InTolerance { get; }
    public string StatusText { get; }
    public IBrush StatusBrush { get; }
    public string Note { get; }
    public IRelayCommand PickCommand { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

public sealed partial class AnomalyItem : ObservableObject
{
    public AnomalyItem(int index, AnomalySpan span, Operation op, Action<AnomalyItem> pick)
    {
        Index = index;
        Span = span;
        Title = span.Def.Title;
        Detail = span.Def.Detail;
        KindText = span.Def.Kind switch
        {
            AnomalyKind.LoadSpike => "LOAD",
            AnomalyKind.Chatter => "VIBRATION",
            AnomalyKind.ThermalDrift => "THERMAL",
            _ => "FEED"
        };
        TimeText = Geo.Clock(span.T0);
        StageText = $"N{op.Number} {op.Stage} · {op.Tool.Label} {op.Tool.Short}";
        PosText = string.Create(Geo.Inv, $"X{span.Pos.X:0.0} Y{span.Pos.Y:0.0} Z{span.Pos.Z:0.0}");
        PickCommand = new RelayCommand(() => pick(this));
    }

    public int Index { get; }
    public AnomalySpan Span { get; }
    public string Title { get; }
    public string Detail { get; }
    public string KindText { get; }
    public string TimeText { get; }
    public string StageText { get; }
    public string PosText { get; }
    public IRelayCommand PickCommand { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

public sealed partial class ProjectItem : ObservableObject
{
    public ProjectItem(ProjectDef def, Action<ProjectItem> pick)
    {
        Def = def;
        Name = def.Name;
        Subtitle = def.Subtitle;
        ProgrammeNo = "O" + def.ProgrammeNo;
        Material = def.MaterialName;
        StockText = string.Create(Geo.Inv, $"{def.SizeX:0} × {def.SizeY:0} × {def.SizeZ:0} mm");
        Thumb = TimelineView.ToBitmap(Preview.RenderTarget(def, 216, 144), 216, 144);
        PickCommand = new RelayCommand(() => pick(this));
    }

    public ProjectDef Def { get; }
    public string Name { get; }
    public string Subtitle { get; }
    public string ProgrammeNo { get; }
    public string Material { get; }
    public string StockText { get; }
    public Bitmap Thumb { get; }
    public IRelayCommand PickCommand { get; }

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }
}

public sealed class EventItem
{
    public EventItem(MachineEvent e, double born)
    {
        Severity = e.Severity;
        Title = e.Title;
        Detail = e.Detail;
        TimeText = Geo.Clock(e.Time);
        Born = born;
        Brush = Ui.Brush(e.Severity switch
        {
            1 => Ui.Amber,
            2 => Ui.Red,
            3 => Ui.Green,
            _ => Ui.Ice
        });
        Tag = e.Severity switch
        {
            1 => "WARN",
            2 => "ALARM",
            3 => "OK",
            _ => "INFO"
        };
    }

    public int Severity { get; }
    public string Title { get; }
    public string Detail { get; }
    public string TimeText { get; }
    public string Tag { get; }
    public IBrush Brush { get; }
    public double Born { get; }
}

public sealed class SpecRow
{
    public SpecRow(string key, string value)
    {
        Key = key;
        Value = value;
    }

    public string Key { get; }
    public string Value { get; }
}
