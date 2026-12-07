using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Lumenscope.Models;

public enum AnnotationKind { Freehand, Polygon, Ellipse, Distance, Area, Point, Text }

/// <summary>The active pointer tool on the microscope canvas.</summary>
public enum CanvasTool { Pan, Select, Freehand, Polygon, Ellipse, Distance, Area, Point, Text, Inspect }

/// <summary>
/// A mark on the slide. Its points are stored in world micrometres, so lengths and areas do not depend on magnification.
/// Ellipse and Area keep two opposite corners; Distance keeps its two ends; Point and Text keep one point.
/// </summary>
public sealed partial class Annotation : ObservableObject
{
    static int s_next;
    public static readonly string[] Palette = { "#B76E5D", "#7A4E8C", "#2F7C78", "#C29A3A", "#3E5C9A", "#A23B5B", "#4F6B3A" };

    public Annotation(AnnotationKind kind, IEnumerable<Point> points, string colour)
    {
        Kind = kind; Points = new List<Point>(points); Colour = colour;
        Number = ++s_next;
        Label = $"{KindName(kind)} {Number}";
    }

    public int Number { get; }
    public AnnotationKind Kind { get; }
    public List<Point> Points { get; }
    public string SpecimenId { get; init; } = "";

    [ObservableProperty] public partial string Label { get; set; }
    [ObservableProperty] public partial string Notes { get; set; } = "";
    [ObservableProperty] public partial string Colour { get; set; }
    [ObservableProperty] public partial bool IsVisible { get; set; } = true;
    [ObservableProperty] public partial double Opacity { get; set; } = 0.28;
    [ObservableProperty] public partial bool IsSelected { get; set; }

    /// <summary>Bumped when geometry changes so lists showing the measurement refresh.</summary>
    [ObservableProperty] public partial int Revision { get; set; }

    partial void OnRevisionChanged(int value) => OnPropertyChanged(nameof(Measurement));
    partial void OnColourChanged(string value) => OnPropertyChanged(nameof(Brush));

    public IBrush Brush => new SolidColorBrush(Color.Parse(Colour));
    public string KindLabel => KindName(Kind);

    public static string KindName(AnnotationKind k) => k switch
    {
        AnnotationKind.Freehand => "Freehand",
        AnnotationKind.Polygon => "Polygon",
        AnnotationKind.Ellipse => "Ellipse",
        AnnotationKind.Distance => "Distance",
        AnnotationKind.Area => "Area",
        AnnotationKind.Point => "Point",
        _ => "Text"
    };

    public bool IsClosed => Kind is AnnotationKind.Freehand or AnnotationKind.Polygon or AnnotationKind.Ellipse or AnnotationKind.Area;

    public void Touch() => Revision++;

    /// <summary>Outline in world coordinates, used to draw and hit-test closed shapes.</summary>
    public IReadOnlyList<Point> Outline()
    {
        if (Kind == AnnotationKind.Ellipse && Points.Count >= 2)
        {
            var (c, rx, ry) = EllipseOf();
            var list = new List<Point>(72);
            for (int i = 0; i < 72; i++)
            {
                double a = i * Math.PI * 2 / 72;
                list.Add(new Point(c.X + Math.Cos(a) * rx, c.Y + Math.Sin(a) * ry));
            }
            return list;
        }
        if (Kind == AnnotationKind.Area && Points.Count >= 2)
        {
            var a = Points[0]; var b = Points[1];
            return new[] { a, new Point(b.X, a.Y), b, new Point(a.X, b.Y) };
        }
        return Points;
    }

    public (Point Centre, double Rx, double Ry) EllipseOf()
    {
        var a = Points[0]; var b = Points[1];
        return (new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2), Math.Abs(b.X - a.X) / 2, Math.Abs(b.Y - a.Y) / 2);
    }

    public double Length()
    {
        if (Kind == AnnotationKind.Distance && Points.Count >= 2) return Dist(Points[0], Points[1]);
        if (Kind == AnnotationKind.Ellipse && Points.Count >= 2)
        {
            var (_, a, b) = EllipseOf(); // Ramanujan's perimeter approximation
            return Math.PI * (3 * (a + b) - Math.Sqrt((3 * a + b) * (a + 3 * b)));
        }
        var o = Outline();
        double len = 0;
        for (int i = 1; i < o.Count; i++) len += Dist(o[i - 1], o[i]);
        if (IsClosed && o.Count > 2) len += Dist(o[^1], o[0]);
        return len;
    }

    public double Area()
    {
        if (!IsClosed) return 0;
        if (Kind == AnnotationKind.Ellipse && Points.Count >= 2) { var (_, a, b) = EllipseOf(); return Math.PI * a * b; }
        var o = Outline();
        double s = 0;
        for (int i = 0; i < o.Count; i++)
        {
            var p = o[i]; var q = o[(i + 1) % o.Count];
            s += p.X * q.Y - q.X * p.Y;
        }
        return Math.Abs(s) / 2;
    }

    public string Measurement => Kind switch
    {
        AnnotationKind.Distance => FormatLength(Length()),
        AnnotationKind.Point => Points.Count > 0 ? $"x {Points[0].X:0} · y {Points[0].Y:0} µm" : "",
        AnnotationKind.Text => "note",
        _ => $"{FormatArea(Area())} · perimeter {FormatLength(Length())}"
    };

    public static string FormatLength(double um) => um >= 1000 ? $"{um / 1000:0.00} mm" : um >= 100 ? $"{um:0} µm" : $"{um:0.0} µm";

    public static string FormatArea(double um2) => um2 >= 1e6 ? $"{um2 / 1e6:0.000} mm²" : um2 >= 1000 ? $"{um2:#,0} µm²" : $"{um2:0.0} µm²";

    public Rect Bounds()
    {
        var o = Outline();
        if (o.Count == 0) return default;
        double x0 = o[0].X, y0 = o[0].Y, x1 = x0, y1 = y0;
        foreach (var p in o) { x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); }
        return new Rect(x0, y0, x1 - x0, y1 - y0);
    }

    public bool Contains(Point w)
    {
        if (!IsClosed) return false;
        var o = Outline();
        bool inside = false;
        for (int i = 0, j = o.Count - 1; i < o.Count; j = i++)
            if ((o[i].Y > w.Y) != (o[j].Y > w.Y) && w.X < (o[j].X - o[i].X) * (w.Y - o[i].Y) / (o[j].Y - o[i].Y) + o[i].X)
                inside = !inside;
        return inside;
    }

    public void Translate(Vector d)
    {
        for (int i = 0; i < Points.Count; i++) Points[i] += d;
        Touch();
    }

    public static double Dist(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
