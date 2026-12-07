using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Lumenscope.Engine;
using Lumenscope.Models;

namespace Lumenscope.Controls;

/// <summary>Something drawn over the tissue in world coordinates, such as the analysis layers.</summary>
public interface ICanvasOverlay
{
    event Action? Invalidated;
    void Draw(DrawingContext ctx, Viewport vp, Size size);
}

/// <summary>
/// The microscope canvas. Draws cached tissue tiles for its <see cref="Viewport"/> (coarse levels first, so something is always
/// on screen), handles zoom, pan, pinch, rotation and keyboard navigation, and draws and edits annotations.
/// An optional second stain profile splits the field with a draggable divider.
/// </summary>
public sealed class MicroscopeView : Control
{
    public static readonly StyledProperty<Viewport?> ViewportProperty =
        AvaloniaProperty.Register<MicroscopeView, Viewport?>(nameof(Viewport));
    public static readonly StyledProperty<IList<Annotation>?> AnnotationsProperty =
        AvaloniaProperty.Register<MicroscopeView, IList<Annotation>?>(nameof(Annotations));
    public static readonly StyledProperty<CanvasTool> ToolProperty =
        AvaloniaProperty.Register<MicroscopeView, CanvasTool>(nameof(Tool));
    public static readonly StyledProperty<Annotation?> SelectedAnnotationProperty =
        AvaloniaProperty.Register<MicroscopeView, Annotation?>(nameof(SelectedAnnotation), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);
    public static readonly StyledProperty<string> InkColourProperty =
        AvaloniaProperty.Register<MicroscopeView, string>(nameof(InkColour), Annotation.Palette[0]);
    public static readonly StyledProperty<bool> ShowAnnotationsProperty =
        AvaloniaProperty.Register<MicroscopeView, bool>(nameof(ShowAnnotations), true);
    public static readonly StyledProperty<bool> ShowHudProperty =
        AvaloniaProperty.Register<MicroscopeView, bool>(nameof(ShowHud), true);
    public static readonly StyledProperty<ICanvasOverlay?> OverlayProperty =
        AvaloniaProperty.Register<MicroscopeView, ICanvasOverlay?>(nameof(Overlay));
    public static readonly StyledProperty<StainProfile?> SplitProfileProperty =
        AvaloniaProperty.Register<MicroscopeView, StainProfile?>(nameof(SplitProfile));
    public static readonly StyledProperty<double> SplitFractionProperty =
        AvaloniaProperty.Register<MicroscopeView, double>(nameof(SplitFraction), 0.5);
    public static readonly StyledProperty<string?> CaptionProperty =
        AvaloniaProperty.Register<MicroscopeView, string?>(nameof(Caption));

    public Viewport? Viewport { get => GetValue(ViewportProperty); set => SetValue(ViewportProperty, value); }
    public IList<Annotation>? Annotations { get => GetValue(AnnotationsProperty); set => SetValue(AnnotationsProperty, value); }
    public CanvasTool Tool { get => GetValue(ToolProperty); set => SetValue(ToolProperty, value); }
    public Annotation? SelectedAnnotation { get => GetValue(SelectedAnnotationProperty); set => SetValue(SelectedAnnotationProperty, value); }
    public string InkColour { get => GetValue(InkColourProperty); set => SetValue(InkColourProperty, value); }
    public bool ShowAnnotations { get => GetValue(ShowAnnotationsProperty); set => SetValue(ShowAnnotationsProperty, value); }
    public bool ShowHud { get => GetValue(ShowHudProperty); set => SetValue(ShowHudProperty, value); }
    public ICanvasOverlay? Overlay { get => GetValue(OverlayProperty); set => SetValue(OverlayProperty, value); }
    public StainProfile? SplitProfile { get => GetValue(SplitProfileProperty); set => SetValue(SplitProfileProperty, value); }
    public double SplitFraction { get => GetValue(SplitFractionProperty); set => SetValue(SplitFractionProperty, value); }
    /// <summary>Small label drawn in the top-left corner (used by the compare panes).</summary>
    public string? Caption { get => GetValue(CaptionProperty); set => SetValue(CaptionProperty, value); }

    /// <summary>Raised when a drawing tool finishes a new annotation (already added to <see cref="Annotations"/>).</summary>
    public event Action<Annotation>? AnnotationCreated;
    /// <summary>Raised on a click with the Inspect tool, in world micrometres.</summary>
    public event Action<Point>? Inspected;
    /// <summary>The world position under the pointer, or null when it leaves.</summary>
    public event Action<Point?>? PointerWorldMoved;

    int _lastFocusQ = int.MinValue, _shownFocusQ;
    Point? _cursor;

    public MicroscopeView()
    {
        Focusable = true;
        ClipToBounds = true;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.MediumQuality);
    }

    static MicroscopeView()
    {
        AffectsRender<MicroscopeView>(ToolProperty, SelectedAnnotationProperty, ShowAnnotationsProperty, ShowHudProperty,
            SplitProfileProperty, SplitFractionProperty, CaptionProperty);
    }

    // ─────────────────────────────── lifecycle ───────────────────────────────

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FrameLoop.Tick += OnTick;
        TileEngine.Shared.TilesCompleted += InvalidateVisual;
        Hook(Viewport, true); HookAnnotations(Annotations, true); HookOverlay(Overlay, true); HookSplit(SplitProfile, true);
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        FrameLoop.Tick -= OnTick;
        TileEngine.Shared.TilesCompleted -= InvalidateVisual;
        Hook(Viewport, false); HookAnnotations(Annotations, false); HookOverlay(Overlay, false); HookSplit(SplitProfile, false);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (VisualRoot == null) return;
        if (change.Property == ViewportProperty) { Hook(change.GetOldValue<Viewport?>(), false); Hook(change.GetNewValue<Viewport?>(), true); InvalidateVisual(); }
        else if (change.Property == AnnotationsProperty) { HookAnnotations(change.GetOldValue<IList<Annotation>?>(), false); HookAnnotations(change.GetNewValue<IList<Annotation>?>(), true); InvalidateVisual(); }
        else if (change.Property == OverlayProperty) { HookOverlay(change.GetOldValue<ICanvasOverlay?>(), false); HookOverlay(change.GetNewValue<ICanvasOverlay?>(), true); InvalidateVisual(); }
        else if (change.Property == SplitProfileProperty) { HookSplit(change.GetOldValue<StainProfile?>(), false); HookSplit(change.GetNewValue<StainProfile?>(), true); }
        else if (change.Property == ToolProperty) { CancelDraft(); Cursor = CursorFor(Tool); }
    }

    void Hook(Viewport? vp, bool on)
    {
        if (vp == null) return;
        if (on) vp.Changed += OnViewportChanged; else vp.Changed -= OnViewportChanged;
    }

    void HookSplit(StainProfile? p, bool on)
    {
        if (p == null) return;
        if (on) p.Changed += InvalidateVisual; else p.Changed -= InvalidateVisual;
        InvalidateVisual();
    }

    void HookOverlay(ICanvasOverlay? o, bool on)
    {
        if (o == null) return;
        if (on) o.Invalidated += InvalidateVisual; else o.Invalidated -= InvalidateVisual;
    }

    void HookAnnotations(IList<Annotation>? list, bool on)
    {
        if (list is INotifyCollectionChanged ncc)
        {
            if (on) ncc.CollectionChanged += OnAnnotationsChanged; else ncc.CollectionChanged -= OnAnnotationsChanged;
        }
        if (list != null) foreach (var a in list) HookAnnotation(a, on);
    }

    void HookAnnotation(Annotation a, bool on)
    {
        if (on) a.PropertyChanged += OnAnnotationPropertyChanged; else a.PropertyChanged -= OnAnnotationPropertyChanged;
    }

    void OnAnnotationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems != null) foreach (Annotation a in e.OldItems) HookAnnotation(a, false);
        if (e.NewItems != null) foreach (Annotation a in e.NewItems) HookAnnotation(a, true);
        InvalidateVisual();
    }

    void OnAnnotationPropertyChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    void OnViewportChanged(ViewportChange c) => InvalidateVisual();

    void OnTick(double dt)
    {
        var vp = Viewport;
        if (vp != null && vp.IsMoving && vp.Step(dt)) FrameLoop.Wake();
    }

    // ─────────────────────────────── drawing ───────────────────────────────

    public override void Render(DrawingContext ctx)
    {
        var vp = Viewport;
        var size = Bounds.Size;
        var rect = new Rect(size);
        if (vp == null || size.Width < 2 || size.Height < 2) return;
        vp.ScreenSize = size;

        int fq = TileEngine.QuantiseFocus(vp.Focus);
        if (fq != _shownFocusQ) { _lastFocusQ = _shownFocusQ; _shownFocusQ = fq; }

        bool split = SplitProfile != null;
        double sx = Math.Round(size.Width * Math.Clamp(SplitFraction, 0.02, 0.98));
        using (ctx.PushClip(split ? new Rect(0, 0, sx, size.Height) : rect))
            DrawField(ctx, vp, vp.Profile, size, true);
        if (split)
            using (ctx.PushClip(new Rect(sx, 0, size.Width - sx, size.Height)))
                DrawField(ctx, vp, SplitProfile!, size, false);

        Overlay?.Draw(ctx, vp, size);
        if (ShowAnnotations && Annotations != null) DrawAnnotations(ctx, vp);
        DrawDraft(ctx, vp);
        if (split) DrawDivider(ctx, vp, size, sx);
        if (ShowHud) DrawHud(ctx, vp, size);
        if (!string.IsNullOrEmpty(Caption)) DrawCaption(ctx, Caption!, new Point(12, 12));
    }

    void DrawField(DrawingContext ctx, Viewport vp, StainProfile profile, Size size, bool request)
    {
        var glass = profile.Lut.Colour(default, false);
        ctx.FillRectangle(new SolidColorBrush(Color.FromUInt32(glass)), new Rect(size));

        var engine = TileEngine.Shared;
        var spec = vp.Specimen;
        double um = vp.UmPerPx;
        int target = TileEngine.LevelFor(um);
        // World-space bounds of the (possibly rotated) screen.
        var c0 = vp.ScreenToWorld(new Point(0, 0)); var c1 = vp.ScreenToWorld(new Point(size.Width, 0));
        var c2 = vp.ScreenToWorld(new Point(0, size.Height)); var c3 = vp.ScreenToWorld(new Point(size.Width, size.Height));
        double minX = Math.Min(Math.Min(c0.X, c1.X), Math.Min(c2.X, c3.X)), maxX = Math.Max(Math.Max(c0.X, c1.X), Math.Max(c2.X, c3.X));
        double minY = Math.Min(Math.Min(c0.Y, c1.Y), Math.Min(c2.Y, c3.Y)), maxY = Math.Max(Math.Max(c0.Y, c1.Y), Math.Max(c2.Y, c3.Y));
        double pad = um * 0.6;
        var src = new Rect(0, 0, TileEngine.Size, TileEngine.Size);
        int fq = _shownFocusQ;
        int coarse = Math.Min(TileEngine.MaxLevel, target + 2);

        using (ctx.PushTransform(vp.WorldMatrix))
        {
            for (int lv = Math.Min(TileEngine.MaxLevel, target + 4); lv >= target; lv--)
            {
                double tileUm = TileEngine.LevelUm(lv) * TileEngine.Size;
                int tx0 = Math.Max(0, (int)Math.Floor(minX / tileUm)), ty0 = Math.Max(0, (int)Math.Floor(minY / tileUm));
                int tx1 = Math.Min((int)Math.Ceiling(spec.Width / tileUm) - 1, (int)Math.Floor(maxX / tileUm));
                int ty1 = Math.Min((int)Math.Ceiling(spec.Height / tileUm) - 1, (int)Math.Floor(maxY / tileUm));
                double ccx = vp.CenterX / tileUm - 0.5, ccy = vp.CenterY / tileUm - 0.5;
                for (int ty = ty0; ty <= ty1; ty++)
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    var key = new TileKey(spec, lv, tx, ty, fq);
                    var tile = engine.Get(key);
                    if (tile == null && _lastFocusQ != int.MinValue) tile = engine.Get(key with { FocusQ = _lastFocusQ });
                    if (tile != null)
                    {
                        var bmp = engine.ColourFor(tile, profile);
                        ctx.DrawImage(bmp, src, new Rect(tx * tileUm - pad, ty * tileUm - pad, tileUm + pad * 2, tileUm + pad * 2));
                    }
                    if (request && (lv == target || lv == coarse) && (tile == null || tile.Key.FocusQ != fq))
                    {
                        double d = Math.Sqrt((tx - ccx) * (tx - ccx) + (ty - ccy) * (ty - ccy));
                        engine.Request(key, lv == coarse && coarse != target ? d - 1000 : d);
                    }
                }
            }
        }
        if (request && engine.HasWork) FrameLoop.Wake();
    }

    void DrawDivider(DrawingContext ctx, Viewport vp, Size size, double x)
    {
        ctx.DrawLine(new Pen(Ink.PaperBrush, 3), new Point(x, 0), new Point(x, size.Height));
        ctx.DrawLine(new Pen(Ink.RoseBrush, 1), new Point(x, 0), new Point(x, size.Height));
        var c = new Point(x, size.Height / 2);
        ctx.DrawEllipse(Ink.PaperBrush, new Pen(Ink.RoseBrush, 1.5), c, 14, 14);
        var g = new StreamGeometry();
        using (var gc = g.Open())
        {
            gc.BeginFigure(new Point(x - 4, c.Y - 5), true); gc.LineTo(new Point(x - 9, c.Y)); gc.LineTo(new Point(x - 4, c.Y + 5)); gc.EndFigure(true);
            gc.BeginFigure(new Point(x + 4, c.Y - 5), true); gc.LineTo(new Point(x + 9, c.Y)); gc.LineTo(new Point(x + 4, c.Y + 5)); gc.EndFigure(true);
        }
        ctx.DrawGeometry(Ink.RoseBrush, null, g);
        // Stain names ride with the handle, one either side of the divider, clear of the HUD and pickers.
        string ln = StainProfile.Label(vp.Profile.Kind), rn = StainProfile.Label(SplitProfile!.Kind);
        double lw = Ink.Text(ln, Ink.Serif, 13, Ink.PlumBrush, FontWeight.Medium).Width + 20;
        double rw = Ink.Text(rn, Ink.Serif, 13, Ink.PlumBrush, FontWeight.Medium).Width + 20;
        double ly = c.Y + 24;
        DrawCaption(ctx, ln, new Point(Math.Max(4, x - 10 - lw), ly));
        DrawCaption(ctx, rn, new Point(Math.Min(size.Width - rw - 4, x + 10), ly));
    }

    static void DrawCaption(DrawingContext ctx, string text, Point at)
    {
        var ft = Ink.Text(text, Ink.Serif, 13, Ink.PlumBrush, FontWeight.Medium);
        var r = new Rect(at.X, at.Y, ft.Width + 20, ft.Height + 8);
        ctx.DrawRectangle(Ink.PaperGlass, new Pen(new SolidColorBrush(Ink.WithAlpha(Ink.RoseGold, 0.5)), 1), r, 4, 4);
        ctx.DrawText(ft, new Point(at.X + 10, at.Y + 4));
    }

    static readonly double[] s_bars = { 1, 2, 5, 10, 20, 25, 50, 100, 200, 250, 500, 1000, 2000, 5000 };

    void DrawHud(DrawingContext ctx, Viewport vp, Size size)
    {
        double um = vp.UmPerPx;
        double bar = s_bars[^1];
        foreach (var b in s_bars) if (b / um >= 70) { bar = b; break; }
        double px = bar / um;
        string label = bar >= 1000 ? $"{bar / 1000:0.#} mm" : $"{bar:0} µm";
        var lt = Ink.Text(label, Ink.Mono, 11.5, Ink.PlumBrush, FontWeight.Medium);
        var mt = Ink.Text($"{vp.Magnification:0.0}×", Ink.Mono, 11.5, Ink.PlumBrush, FontWeight.Medium);
        string cur = _cursor is { } w ? $"{w.X / 1000:0.000}, {w.Y / 1000:0.000} mm" : $"{vp.CenterX / 1000:0.000}, {vp.CenterY / 1000:0.000} mm";
        var ct = Ink.Text(cur, Ink.Mono, 10.5, Ink.PlumSoftBrush);
        double w0 = Math.Max(px, lt.Width) + 22 + mt.Width + 18;
        double width = Math.Max(w0, ct.Width + lt.Width + 34);
        var box = new Rect(12, size.Height - 58, width, 46);
        ctx.DrawRectangle(Ink.PaperGlass, new Pen(new SolidColorBrush(Ink.WithAlpha(Ink.RoseGold, 0.45)), 1), box, 5, 5);
        double y = box.Y + 12;
        var pen = new Pen(Ink.PlumBrush, 1.6);
        double x0 = box.X + 10;
        ctx.DrawLine(pen, new Point(x0, y), new Point(x0 + px, y));
        ctx.DrawLine(pen, new Point(x0, y - 4), new Point(x0, y + 4));
        ctx.DrawLine(pen, new Point(x0 + px, y - 4), new Point(x0 + px, y + 4));
        ctx.DrawText(lt, new Point(x0, y + 4));
        ctx.DrawText(mt, new Point(box.Right - mt.Width - 10, box.Y + 6));
        ctx.DrawText(ct, new Point(box.Right - ct.Width - 10, box.Y + 26));

        // Standing reminder that the tissue is generated.
        var note = Ink.Text("Simulated tissue · not for clinical use", Ink.Sans, 10, Ink.PlumSoftBrush);
        // Sits on top of the scale-bar box, clear of the floating controls on the right.
        var nr = new Rect(box.X, box.Y - 24, note.Width + 12, 18);
        if (nr.Right < size.Width - 8)
        {
            ctx.DrawRectangle(Ink.PaperGlass, null, nr, 9, 9);
            ctx.DrawText(note, new Point(nr.X + 6, nr.Y + 2));
        }
    }

    // ─────────────────────────────── annotations ───────────────────────────────

    void DrawAnnotations(DrawingContext ctx, Viewport vp)
    {
        foreach (var a in Annotations!)
        {
            if (!a.IsVisible || a.SpecimenId != vp.Specimen.Id) continue;
            DrawAnnotation(ctx, vp, a, a == SelectedAnnotation);
        }
    }

    static void DrawAnnotation(DrawingContext ctx, Viewport vp, Annotation a, bool selected)
    {
        var col = Color.Parse(a.Colour);
        var stroke = new Pen(new SolidColorBrush(col), selected ? 2.2 : 1.6);
        var halo = new Pen(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), selected ? 5 : 3.6);
        var fill = new SolidColorBrush(Ink.WithAlpha(col, a.Opacity));
        switch (a.Kind)
        {
            case AnnotationKind.Distance when a.Points.Count >= 2:
            {
                var p = vp.WorldToScreen(a.Points[0]); var q = vp.WorldToScreen(a.Points[1]);
                ctx.DrawLine(halo, p, q); ctx.DrawLine(stroke, p, q);
                var d = q - p; double len = Math.Max(1, Math.Sqrt(d.X * d.X + d.Y * d.Y));
                var n = new Vector(-d.Y / len * 6, d.X / len * 6);
                ctx.DrawLine(stroke, p - n, p + n); ctx.DrawLine(stroke, q - n, q + n);
                Pill(ctx, Annotation.FormatLength(a.Length()), new Point((p.X + q.X) / 2, (p.Y + q.Y) / 2 - 16), col);
                break;
            }
            case AnnotationKind.Point when a.Points.Count >= 1:
            {
                var p = vp.WorldToScreen(a.Points[0]);
                ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)), null, p, 9, 9);
                ctx.DrawEllipse(new SolidColorBrush(col), null, p, 5.5, 5.5);
                ctx.DrawEllipse(null, new Pen(new SolidColorBrush(col), 1.2), p, 11, 11);
                Pill(ctx, a.Label, new Point(p.X, p.Y - 24), col);
                break;
            }
            case AnnotationKind.Text when a.Points.Count >= 1:
            {
                var p = vp.WorldToScreen(a.Points[0]);
                var ft = Ink.Text(a.Label, Ink.Hand, 18, new SolidColorBrush(Ink.Plum));
                var r = new Rect(p.X - 6, p.Y - 4, ft.Width + 12, ft.Height + 8);
                ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(225, 251, 247, 240)), new Pen(new SolidColorBrush(col), selected ? 2 : 1.2), r, 3, 3);
                ctx.DrawText(ft, new Point(p.X, p.Y));
                break;
            }
            default:
            {
                var outline = a.Outline();
                if (outline.Count < 2) break;
                var g = new StreamGeometry();
                using (var gc = g.Open())
                {
                    gc.BeginFigure(vp.WorldToScreen(outline[0]), true);
                    for (int i = 1; i < outline.Count; i++) gc.LineTo(vp.WorldToScreen(outline[i]));
                    gc.EndFigure(a.IsClosed);
                }
                ctx.DrawGeometry(a.IsClosed ? fill : null, halo, g);
                ctx.DrawGeometry(null, stroke, g);
                var b = a.Bounds();
                var top = vp.WorldToScreen(new Point(b.Center.X, b.Y));
                // Keep the label above the shape whatever the rotation: use the highest outline point on screen.
                double minY = double.MaxValue; Point best = top;
                foreach (var o in outline) { var s = vp.WorldToScreen(o); if (s.Y < minY) { minY = s.Y; best = s; } }
                Pill(ctx, $"{a.Label} · {Annotation.FormatArea(a.Area())}", new Point(best.X, best.Y - 16), col);
                break;
            }
        }
        if (selected) foreach (var h in Handles(a)) DrawHandle(ctx, vp.WorldToScreen(h.World), col);
    }

    static void Pill(DrawingContext ctx, string text, Point centre, Color col)
    {
        var ft = Ink.Text(text, Ink.Mono, 10.5, Ink.PlumBrush, FontWeight.Medium);
        var r = new Rect(centre.X - ft.Width / 2 - 7, centre.Y - ft.Height / 2 - 3, ft.Width + 14, ft.Height + 6);
        ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(232, 251, 247, 240)), new Pen(new SolidColorBrush(Ink.WithAlpha(col, 0.8)), 1), r, r.Height / 2, r.Height / 2);
        ctx.DrawText(ft, new Point(r.X + 7, r.Y + 3));
    }

    static void DrawHandle(DrawingContext ctx, Point p, Color col)
    {
        ctx.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(col), 2), p, 5.5, 5.5);
    }

    readonly record struct Handle(Point World, int Index);

    /// <summary>Control points of an annotation. Ellipse and Area expose their four corners (index 0..3).</summary>
    static IEnumerable<Handle> Handles(Annotation a)
    {
        if (a.Kind is AnnotationKind.Ellipse or AnnotationKind.Area && a.Points.Count >= 2)
        {
            var p = a.Points[0]; var q = a.Points[1];
            yield return new Handle(p, 0); yield return new Handle(new Point(q.X, p.Y), 1);
            yield return new Handle(q, 2); yield return new Handle(new Point(p.X, q.Y), 3);
            yield break;
        }
        int step = a.Kind == AnnotationKind.Freehand ? Math.Max(1, a.Points.Count / 20) : 1;
        for (int i = 0; i < a.Points.Count; i += step) yield return new Handle(a.Points[i], i);
    }

    static void MoveHandle(Annotation a, int index, Point w, int step)
    {
        if (a.Kind is AnnotationKind.Ellipse or AnnotationKind.Area)
        {
            var p = a.Points[0]; var q = a.Points[1];
            switch (index)
            {
                case 0: p = w; break;
                case 1: q = new Point(w.X, q.Y); p = new Point(p.X, w.Y); break;
                case 2: q = w; break;
                default: p = new Point(w.X, p.Y); q = new Point(q.X, w.Y); break;
            }
            a.Points[0] = p; a.Points[1] = q;
        }
        else if (a.Kind == AnnotationKind.Freehand && step > 1)
        {
            // Pull neighbouring points with a smooth falloff so the curve bends instead of spiking.
            var d = w - a.Points[index];
            int n = a.Points.Count;
            for (int k = -step; k <= step; k++)
            {
                int i = (index + k + n) % n;
                double wgt = 0.5 + 0.5 * Math.Cos(Math.PI * k / (step + 1));
                a.Points[i] += d * wgt;
            }
        }
        else a.Points[index] = w;
        a.Touch();
    }

    // ─────────────────────────────── drafting ───────────────────────────────

    readonly List<Point> _draft = new();
    AnnotationKind? _draftKind;
    Point _draftHover;

    void CancelDraft() { _draft.Clear(); _draftKind = null; InvalidateVisual(); }

    void DrawDraft(DrawingContext ctx, Viewport vp)
    {
        if (_draftKind == null || _draft.Count == 0) return;
        var col = Color.Parse(InkColour);
        var temp = new Annotation(_draftKind.Value, _draft, InkColour) { SpecimenId = vp.Specimen.Id };
        if (_draftKind == AnnotationKind.Polygon) temp.Points.Add(_draftHover);
        var pen = new Pen(new SolidColorBrush(col), 1.6, new DashStyle(new double[] { 4, 3 }, 0));
        var outline = temp.Outline();
        if (outline.Count >= 2)
        {
            var g = new StreamGeometry();
            using (var gc = g.Open())
            {
                gc.BeginFigure(vp.WorldToScreen(outline[0]), true);
                for (int i = 1; i < outline.Count; i++) gc.LineTo(vp.WorldToScreen(outline[i]));
                gc.EndFigure(temp.IsClosed && _draftKind != AnnotationKind.Polygon);
            }
            ctx.DrawGeometry(new SolidColorBrush(Ink.WithAlpha(col, 0.15)), pen, g);
        }
        foreach (var p in _draft) if (_draftKind == AnnotationKind.Polygon) DrawHandle(ctx, vp.WorldToScreen(p), col);
        string m = _draftKind switch
        {
            AnnotationKind.Distance => Annotation.FormatLength(temp.Length()),
            AnnotationKind.Polygon => $"{_draft.Count} vertices · double-click or Enter to close",
            _ => Annotation.FormatArea(temp.Area())
        };
        var last = vp.WorldToScreen(_draftKind == AnnotationKind.Polygon ? _draftHover : _draft[^1]);
        Pill(ctx, m, new Point(last.X, last.Y - 22), col);
    }

    void Commit()
    {
        var vp = Viewport;
        if (vp == null || _draftKind == null) { CancelDraft(); return; }
        var kind = _draftKind.Value;
        bool ok = kind switch
        {
            AnnotationKind.Polygon => _draft.Count >= 3,
            AnnotationKind.Freehand => _draft.Count >= 4,
            AnnotationKind.Point or AnnotationKind.Text => _draft.Count >= 1,
            _ => _draft.Count >= 2 && Annotation.Dist(_draft[0], _draft[1]) > vp.UmPerPx * 3
        };
        if (ok && Annotations != null)
        {
            var a = new Annotation(kind, _draft, InkColour) { SpecimenId = vp.Specimen.Id };
            if (kind == AnnotationKind.Text) a.Label = "Note";
            Annotations.Add(a);
            SelectedAnnotation = a;
            AnnotationCreated?.Invoke(a);
        }
        CancelDraft();
    }

    // ─────────────────────────────── input ───────────────────────────────

    enum Drag { None, Pan, Draw, Handle, Move, Divider, Pinch }

    Drag _drag;
    Point _last, _pressScreen;
    Annotation? _dragAnnotation;
    int _dragHandle, _dragStep;
    readonly Dictionary<long, Point> _touches = new();
    double _pinchDist, _pinchAngle;
    readonly Queue<(double T, Point P)> _trail = new();
    readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    bool _spaceHeld;

    static Cursor CursorFor(CanvasTool t) => t switch
    {
        CanvasTool.Pan => new Cursor(StandardCursorType.SizeAll),
        CanvasTool.Select => Cursor.Default,
        CanvasTool.Inspect => new Cursor(StandardCursorType.Hand),
        _ => new Cursor(StandardCursorType.Cross)
    };

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var vp = Viewport;
        if (vp == null) return;
        Focus();
        var pt = e.GetCurrentPoint(this);
        var p = pt.Position;
        vp.StopMotion();

        if (e.Pointer.Type == PointerType.Touch)
        {
            _touches[e.Pointer.Id] = p;
            if (_touches.Count == 2)
            {
                if (_drag == Drag.Draw) CancelDraft();
                StartPinch();
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }
        }

        e.Pointer.Capture(this);
        _last = _pressScreen = p;
        _trail.Clear();
        _trail.Enqueue((_clock.Elapsed.TotalSeconds, p));
        var w = vp.ScreenToWorld(p);

        if (SplitProfile != null && Math.Abs(p.X - Bounds.Width * SplitFraction) < 16) { _drag = Drag.Divider; e.Handled = true; return; }

        bool panButton = pt.Properties.IsMiddleButtonPressed || pt.Properties.IsRightButtonPressed || _spaceHeld;
        if (panButton || Tool == CanvasTool.Pan) { BeginPan(e); return; }

        if (Tool == CanvasTool.Select)
        {
            // Handles of the selected annotation first, then any annotation under the pointer.
            if (SelectedAnnotation is { } sel && sel.IsVisible)
                foreach (var h in Handles(sel))
                    if (Dist(vp.WorldToScreen(h.World), p) < 9)
                    {
                        _drag = Drag.Handle; _dragAnnotation = sel; _dragHandle = h.Index;
                        _dragStep = sel.Kind == AnnotationKind.Freehand ? Math.Max(1, sel.Points.Count / 20) : 1;
                        e.Handled = true; return;
                    }
            var hit = HitTest(vp, p);
            SelectedAnnotation = hit;
            if (hit != null) { _drag = Drag.Move; _dragAnnotation = hit; e.Handled = true; return; }
            BeginPan(e);
            return;
        }

        if (Tool == CanvasTool.Inspect)
        {
            _drag = Drag.Pan; // a drag still pans; a click inspects (see release)
            e.Handled = true;
            return;
        }

        var kind = KindFor(Tool);
        if (kind == null) return;
        if (kind == AnnotationKind.Polygon)
        {
            if (_draftKind != AnnotationKind.Polygon) { _draft.Clear(); _draftKind = AnnotationKind.Polygon; }
            if (e.ClickCount >= 2 || (_draft.Count >= 3 && Dist(vp.WorldToScreen(_draft[0]), p) < 10)) { Commit(); e.Handled = true; return; }
            _draft.Add(w); _draftHover = w;
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        _draft.Clear();
        _draftKind = kind;
        _draft.Add(w);
        if (kind is AnnotationKind.Point or AnnotationKind.Text) { Commit(); e.Handled = true; return; }
        if (kind != AnnotationKind.Freehand) _draft.Add(w);
        _drag = Drag.Draw;
        e.Handled = true;
    }

    void BeginPan(PointerPressedEventArgs e) { _drag = Drag.Pan; Cursor = new Cursor(StandardCursorType.SizeAll); e.Handled = true; }

    static AnnotationKind? KindFor(CanvasTool t) => t switch
    {
        CanvasTool.Freehand => AnnotationKind.Freehand,
        CanvasTool.Polygon => AnnotationKind.Polygon,
        CanvasTool.Ellipse => AnnotationKind.Ellipse,
        CanvasTool.Distance => AnnotationKind.Distance,
        CanvasTool.Area => AnnotationKind.Area,
        CanvasTool.Point => AnnotationKind.Point,
        CanvasTool.Text => AnnotationKind.Text,
        _ => null
    };

    Annotation? HitTest(Viewport vp, Point screen)
    {
        if (Annotations == null || !ShowAnnotations) return null;
        var w = vp.ScreenToWorld(screen);
        for (int i = Annotations.Count - 1; i >= 0; i--)
        {
            var a = Annotations[i];
            if (!a.IsVisible || a.SpecimenId != vp.Specimen.Id) continue;
            if (a.IsClosed && a.Contains(w)) return a;
            if (a.Kind is AnnotationKind.Point or AnnotationKind.Text && a.Points.Count > 0)
            {
                var s = vp.WorldToScreen(a.Points[0]);
                if (a.Kind == AnnotationKind.Text)
                {
                    var ft = Ink.Text(a.Label, Ink.Hand, 18, Ink.PlumBrush);
                    if (new Rect(s.X - 6, s.Y - 4, ft.Width + 12, ft.Height + 8).Contains(screen)) return a;
                }
                else if (Dist(s, screen) < 12) return a;
            }
            if (a.Kind == AnnotationKind.Distance && a.Points.Count >= 2 &&
                SegDist(screen, vp.WorldToScreen(a.Points[0]), vp.WorldToScreen(a.Points[1])) < 7) return a;
            if (a.Kind == AnnotationKind.Freehand || a.Kind == AnnotationKind.Polygon)
            {
                var o = a.Outline();
                for (int k = 0; k < o.Count; k++)
                    if (SegDist(screen, vp.WorldToScreen(o[k]), vp.WorldToScreen(o[(k + 1) % o.Count])) < 6) return a;
            }
        }
        return null;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var vp = Viewport;
        if (vp == null) return;
        var p = e.GetPosition(this);
        _cursor = vp.ScreenToWorld(p);
        PointerWorldMoved?.Invoke(_cursor);

        if (e.Pointer.Type == PointerType.Touch && _touches.ContainsKey(e.Pointer.Id))
        {
            _touches[e.Pointer.Id] = p;
            if (_drag == Drag.Pinch) { UpdatePinch(vp); return; }
        }

        var delta = p - _last;
        _last = p;
        switch (_drag)
        {
            case Drag.Pan:
                vp.PanBy(delta);
                _trail.Enqueue((_clock.Elapsed.TotalSeconds, p));
                while (_trail.Count > 6) _trail.Dequeue();
                break;
            case Drag.Draw:
            {
                var w = vp.ScreenToWorld(p);
                if (_draftKind == AnnotationKind.Freehand)
                {
                    if (Dist(vp.WorldToScreen(_draft[^1]), p) > 3) _draft.Add(w);
                }
                else _draft[1] = w;
                InvalidateVisual();
                break;
            }
            case Drag.Handle when _dragAnnotation != null:
                MoveHandle(_dragAnnotation, _dragHandle, vp.ScreenToWorld(p), _dragStep);
                break;
            case Drag.Move when _dragAnnotation != null:
            {
                var w0 = vp.ScreenToWorld(p - delta); var w1 = vp.ScreenToWorld(p);
                _dragAnnotation.Translate(w1 - w0);
                break;
            }
            case Drag.Divider:
                SplitFraction = Math.Clamp(p.X / Math.Max(1, Bounds.Width), 0.04, 0.96);
                break;
            default:
                if (_draftKind == AnnotationKind.Polygon) { _draftHover = vp.ScreenToWorld(p); InvalidateVisual(); }
                else if (ShowHud) InvalidateVisual();
                break;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var vp = Viewport;
        if (vp == null) return;
        var p = e.GetPosition(this);
        if (e.Pointer.Type == PointerType.Touch)
        {
            _touches.Remove(e.Pointer.Id);
            if (_drag == Drag.Pinch)
            {
                if (_touches.Count == 0) _drag = Drag.None;
                else { foreach (var t in _touches.Values) _last = t; _drag = Drag.Pan; }
                return;
            }
        }
        switch (_drag)
        {
            case Drag.Pan:
                if (Tool == CanvasTool.Inspect && Dist(p, _pressScreen) < 4) Inspected?.Invoke(vp.ScreenToWorld(p));
                else if (_trail.Count >= 2)
                {
                    var (t0, p0) = _trail.Peek();
                    double dt = _clock.Elapsed.TotalSeconds - t0;
                    if (dt > 0 && dt < 0.25) vp.Fling((p - p0) / dt);
                }
                Cursor = CursorFor(Tool);
                break;
            case Drag.Draw:
                Commit();
                break;
        }
        _drag = Drag.None;
        _dragAnnotation = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_drag == Drag.Draw) Commit();
        _drag = Drag.None;
        _touches.Clear();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _cursor = null;
        PointerWorldMoved?.Invoke(null);
        InvalidateVisual();
    }

    void StartPinch()
    {
        var pts = new List<Point>(_touches.Values);
        var d = pts[1] - pts[0];
        _pinchDist = Math.Max(1, Math.Sqrt(d.X * d.X + d.Y * d.Y));
        _pinchAngle = Math.Atan2(d.Y, d.X);
        _last = new Point((pts[0].X + pts[1].X) / 2, (pts[0].Y + pts[1].Y) / 2);
        _drag = Drag.Pinch;
    }

    void UpdatePinch(Viewport vp)
    {
        if (_touches.Count < 2) return;
        var pts = new List<Point>(_touches.Values);
        var d = pts[1] - pts[0];
        double dist = Math.Max(1, Math.Sqrt(d.X * d.X + d.Y * d.Y)), ang = Math.Atan2(d.Y, d.X);
        var mid = new Point((pts[0].X + pts[1].X) / 2, (pts[0].Y + pts[1].Y) / 2);
        vp.PanBy(mid - _last);
        vp.ZoomAt(mid, dist / _pinchDist, animate: false);
        double da = Viewport.NormaliseAngle(ang - _pinchAngle);
        if (Math.Abs(da) > 0.002) vp.RotateBy(da);
        _pinchDist = dist; _pinchAngle = ang; _last = mid;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var vp = Viewport;
        if (vp == null) return;
        var p = e.GetPosition(this);
        double dy = e.Delta.Y, dx = e.Delta.X;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt) || e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            double r = (Math.Abs(dy) > Math.Abs(dx) ? dy : dx) * 4 * Math.PI / 180;
            vp.RotateBy(r);
        }
        else vp.ZoomAt(p, Math.Pow(1.22, Math.Clamp(dy, -4, 4)));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var vp = Viewport;
        if (vp == null) return;
        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        switch (e.Key)
        {
            case Key.Left: vp.PanBy(new Vector(80, 0)); break;
            case Key.Right: vp.PanBy(new Vector(-80, 0)); break;
            case Key.Up: vp.PanBy(new Vector(0, 80)); break;
            case Key.Down: vp.PanBy(new Vector(0, -80)); break;
            case Key.OemPlus or Key.Add: vp.ZoomAt(centre, 1.5); break;
            case Key.OemMinus or Key.Subtract: vp.ZoomAt(centre, 1 / 1.5); break;
            case Key.R: vp.RotateBy((e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -15 : 15) * Math.PI / 180); break;
            case Key.Space: _spaceHeld = true; break;
            case Key.Escape:
                // Only consume Escape when there is something to cancel, so it can still leave full screen or end a tour.
                if (_draftKind == null && SelectedAnnotation == null) return;
                CancelDraft(); SelectedAnnotation = null; break;
            case Key.Enter: if (_draftKind == AnnotationKind.Polygon) Commit(); break;
            case Key.Delete or Key.Back:
                if (SelectedAnnotation is { } sel && Annotations != null) { Annotations.Remove(sel); SelectedAnnotation = null; }
                break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space) _spaceHeld = false;
    }

    static double Dist(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    static double SegDist(Point p, Point a, Point b)
    {
        var ab = b - a; var ap = p - a;
        double l2 = ab.X * ab.X + ab.Y * ab.Y;
        double t = l2 < 1e-9 ? 0 : Math.Clamp((ap.X * ab.X + ap.Y * ab.Y) / l2, 0, 1);
        return Dist(p, a + ab * t);
    }
}
