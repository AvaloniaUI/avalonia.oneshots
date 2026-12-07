using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using LinneaDental.Drawing;
using LinneaDental.Models;
using LinneaDental.Services;

namespace LinneaDental.Controls;

/// <summary>
/// The enlarged illustration of one tooth: a side view with its roots in the gum, and a view from above
/// whose mesial, distal, occlusal, buccal and lingual surfaces can be selected individually.
/// </summary>
public sealed class ToothDetailControl : Control
{
    public static readonly StyledProperty<AppState?> StateProperty =
        AvaloniaProperty.Register<ToothDetailControl, AppState?>(nameof(State));

    public static readonly StyledProperty<int?> ToothProperty =
        AvaloniaProperty.Register<ToothDetailControl, int?>(nameof(Tooth));

    public static readonly StyledProperty<DateTime?> AsOfProperty =
        AvaloniaProperty.Register<ToothDetailControl, DateTime?>(nameof(AsOf));

    public static readonly StyledProperty<bool> IsInteractiveProperty =
        AvaloniaProperty.Register<ToothDetailControl, bool>(nameof(IsInteractive), true);

    public static readonly StyledProperty<bool> ShowPlannedProperty =
        AvaloniaProperty.Register<ToothDetailControl, bool>(nameof(ShowPlanned), true);

    public static readonly StyledProperty<bool> ShowRecordedProperty =
        AvaloniaProperty.Register<ToothDetailControl, bool>(nameof(ShowRecorded), true);

    public static readonly StyledProperty<bool> ShowCaptionsProperty =
        AvaloniaProperty.Register<ToothDetailControl, bool>(nameof(ShowCaptions), true);

    private readonly FrameAnimator _animator;
    private readonly double[] _surfaceT = new double[5];
    private AppState? _subscribed;
    private int? _shown;
    private double _appear = 1;
    private Surfaces _hover;

    static ToothDetailControl()
    {
        AffectsRender<ToothDetailControl>(AsOfProperty, IsInteractiveProperty, ShowPlannedProperty, ShowRecordedProperty, ShowCaptionsProperty);
        FocusableProperty.OverrideDefaultValue<ToothDetailControl>(true);
    }

    public ToothDetailControl()
    {
        _animator = new FrameAnimator(this, Tick);
        ClipToBounds = true;
    }

    public AppState? State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>The tooth to show. When null the control follows the session's primary selected tooth.</summary>
    public int? Tooth
    {
        get => GetValue(ToothProperty);
        set => SetValue(ToothProperty, value);
    }

    /// <summary>Show the tooth as it stood on this date. Surface selection is disabled while a past date is shown.</summary>
    public DateTime? AsOf
    {
        get => GetValue(AsOfProperty);
        set => SetValue(AsOfProperty, value);
    }

    public bool IsInteractive
    {
        get => GetValue(IsInteractiveProperty);
        set => SetValue(IsInteractiveProperty, value);
    }

    public bool ShowPlanned
    {
        get => GetValue(ShowPlannedProperty);
        set => SetValue(ShowPlannedProperty, value);
    }

    public bool ShowRecorded
    {
        get => GetValue(ShowRecordedProperty);
        set => SetValue(ShowRecordedProperty, value);
    }

    /// <summary>Captions under each view and letters beside the surfaces.</summary>
    public bool ShowCaptions
    {
        get => GetValue(ShowCaptionsProperty);
        set => SetValue(ShowCaptionsProperty, value);
    }

    private int? Current => Tooth ?? State?.PrimaryTooth;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty) Subscribe();
        else if (change.Property == ToothProperty) Refresh();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Subscribe();
        _shown = Current;
        // A tooth bound before the control joined the tree could not start its entrance; let it play now.
        if (_appear < 1) _animator.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_subscribed is not null) _subscribed.Changed -= OnStateChanged;
        _subscribed = null;
        _animator.Stop();
    }

    private void Subscribe()
    {
        if (ReferenceEquals(_subscribed, State)) return;
        if (_subscribed is not null) _subscribed.Changed -= OnStateChanged;
        _subscribed = State;
        if (_subscribed is not null) _subscribed.Changed += OnStateChanged;
        Refresh();
    }

    private void OnStateChanged(Change what) => Refresh();

    private void Refresh()
    {
        if (Current != _shown)
        {
            _shown = Current;
            _appear = 0;
            Array.Clear(_surfaceT);
        }
        _animator.Start();
        InvalidateVisual();
    }

    private bool Tick(double dt)
    {
        var more = false;
        if (_appear < 1) { _appear = Math.Min(1, _appear + dt / 0.38); more = true; }
        var selected = State?.SelectedSurfaces ?? Surfaces.None;
        var canSelect = CanSelectSurfaces;
        for (var k = 0; k < 5; k++)
        {
            var target = canSelect && (selected & Teeth.SurfaceOrder[k]) != 0 ? 1.0 : 0.0;
            if (Math.Abs(_surfaceT[k] - target) < 0.001) continue;
            _surfaceT[k] = Ease.Approach(_surfaceT[k], target, dt, 0.22);
            more = true;
        }
        InvalidateVisual();
        return more;
    }

    private bool CanSelectSurfaces => IsInteractive && AsOf is null && State is not null && Current is { } t && State.PrimaryTooth == t;

    // ───────────────────────────── Layout ─────────────────────────────

    private readonly record struct Frame(Rect Side, Rect Top, Matrix Occlusal, double OcclusalScale, Point Cervical, double SideScale, bool RootsUp);

    private Frame ComputeFrame(int fdi)
    {
        var b = new Rect(Bounds.Size);
        var caption = ShowCaptions ? 22.0 : 0.0;
        Rect side, top;
        if (b.Width / Math.Max(1, b.Height) > 1.05)
        {
            side = new Rect(0, 0, b.Width * 0.46, b.Height);
            top = new Rect(b.Width * 0.46, 0, b.Width * 0.54, b.Height);
        }
        else
        {
            side = new Rect(0, 0, b.Width, b.Height * 0.56);
            top = new Rect(0, b.Height * 0.56, b.Width, b.Height * 0.44);
        }

        var d = ToothArt.Dimensions(fdi);
        var total = d.CrownHeight + d.RootLength;
        var sideScale = Math.Min((side.Height - caption - 18) / (total + 1.5), (side.Width - 24) / (d.Width + 5));
        sideScale = Math.Max(1, sideScale);
        var rootsUp = Teeth.IsUpper(fdi);
        var drawn = total * sideScale;
        var y0 = side.Y + (side.Height - caption - drawn) / 2;
        var cervical = new Point(side.Center.X, rootsUp ? y0 + d.RootLength * sideScale : y0 + d.CrownHeight * sideScale);

        var margin = ShowCaptions ? 30.0 : 12.0;
        var occScale = Math.Min((top.Width - 2 * margin) / d.Width, (top.Height - caption - 2 * margin) / d.Depth);
        occScale = Math.Max(1, Math.Min(occScale, sideScale * 1.5));
        var centre = new Point(top.Center.X, top.Y + (top.Height - caption) / 2);
        var distal = new Vector(Teeth.IsPatientRight(fdi) ? -1 : 1, 0);
        var buccal = new Vector(0, Teeth.IsUpper(fdi) ? -1 : 1);
        return new Frame(side, top, ToothArt.OcclusalMatrix(centre, distal, buccal, occScale), occScale, cervical, sideScale, rootsUp);
    }

    // ───────────────────────────── Rendering ─────────────────────────────

    public override void Render(DrawingContext dc)
    {
        base.Render(dc);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        var state = State;
        if (state is null || Bounds.Width < 40 || Bounds.Height < 40) return;
        if (Current is not { } fdi)
        {
            Palette.DrawCentred(dc, "Select a tooth", Palette.SerifItalic, 15, Palette.FaintBrush, new Rect(Bounds.Size).Center);
            return;
        }

        var f = ComputeFrame(fdi);
        var pid = state.CurrentPatient.Id;
        var st = state.StateOf(pid, fdi, AsOf);
        var planned = ShowPlanned && AsOf is null ? state.PlannedStateOf(pid, fdi) : null;
        var appear = Ease.OutCubic(_appear);
        var overlay = ShowRecorded ? 1.0 : 0.0;

        using var fade = dc.PushOpacity(appear);

        // Side view.
        var grow = 0.94 + 0.06 * appear;
        var sideMatrix = ToothArt.SideMatrix(fdi, f.Cervical, f.SideScale * grow);
        DrawGum(dc, f, fdi);
        using (dc.PushTransform(sideMatrix))
        {
            ToothArt.DrawSide(dc, fdi, st, f.SideScale * grow, overlay);
            if (planned is not null) ToothArt.DrawSidePlan(dc, fdi, st, planned, f.SideScale * grow);
        }

        // View from above.
        var m = Matrix.CreateScale(grow, grow) * f.Occlusal;
        using (dc.PushTransform(m))
        {
            ToothArt.DrawOcclusal(dc, fdi, st, f.OcclusalScale * grow, true, overlay);
            if (planned is not null) ToothArt.DrawOcclusalPlan(dc, fdi, st, planned, f.OcclusalScale * grow);
            if (!st.Missing || st.Implant)
            {
                for (var k = 0; k < 5; k++)
                {
                    var surface = Teeth.SurfaceOrder[k];
                    var g = ToothArt.SurfaceGeometry(fdi, surface);
                    if (_hover == surface && CanSelectSurfaces && _surfaceT[k] < 0.5)
                        dc.DrawGeometry(Palette.Brush(Palette.Sage, 0.5), new Pen(Palette.SageDeepBrush, 1.0 / f.OcclusalScale), g);
                    var t = _surfaceT[k];
                    if (t <= 0.01) continue;
                    var e = Ease.OutBack(t);
                    dc.DrawGeometry(Palette.Brush(Palette.Copper, 0.2 * t),
                        new Pen(Palette.CopperBrush, (0.8 + 1.4 * e) / f.OcclusalScale, null, PenLineCap.Round, PenLineJoin.Round), g);
                }
            }
        }

        if (!ShowCaptions) return;

        // Letters beside the surfaces, and captions under the two views.
        var selected = state.SelectedSurfaces;
        var dd = ToothArt.Dimensions(fdi);
        for (var k = 0; k < 5; k++)
        {
            var surface = Teeth.SurfaceOrder[k];
            if (surface == Surfaces.Occlusal) continue;
            var p = LabelPoint(f, dd, surface);
            var on = CanSelectSurfaces && (selected & surface) != 0;
            dc.DrawEllipse(on ? Palette.CopperBrush : Palette.Brush(Palette.White, 0.9), new Pen(on ? Palette.CopperBrush : Palette.Brush(Palette.Divider), 1), p, 10.5, 10.5);
            Palette.DrawCentred(dc, Teeth.SurfaceName(surface, fdi)[..1], Palette.SansSemiBold, 10.5, on ? Palette.WhiteBrush : Palette.MutedBrush, p);
        }
        var sideLabel = st.Missing && !st.Implant ? "Missing tooth" : (Teeth.IsUpper(fdi) ? "Buccal aspect, roots above" : "Buccal aspect, roots below");
        Palette.DrawCentred(dc, sideLabel, Palette.SerifItalic, 12.5, Palette.MutedBrush, new Point(f.Side.Center.X, f.Side.Bottom - 11));
        var topLabel = selected != Surfaces.None && CanSelectSurfaces
            ? SurfaceList(selected, fdi)
            : (CanSelectSurfaces ? "Select surfaces" : (Teeth.IsAnterior(fdi) ? "Incisal view" : "Occlusal view"));
        Palette.DrawCentred(dc, topLabel, Palette.SerifItalic, 12.5, selected != Surfaces.None && CanSelectSurfaces ? Palette.CopperBrush : Palette.MutedBrush,
            new Point(f.Top.Center.X, f.Top.Bottom - 11));
    }

    private static string SurfaceList(Surfaces set, int fdi)
    {
        var names = new List<string>();
        foreach (var s in Teeth.SurfaceOrder)
            if ((set & s) != 0) names.Add(Teeth.SurfaceName(s, fdi).ToLowerInvariant());
        return string.Join(", ", names);
    }

    private static Point LabelPoint(Frame f, ToothArt.Dim d, Surfaces surface)
    {
        var gap = 17 / f.OcclusalScale;
        var local = surface switch
        {
            Surfaces.Mesial => new Point(-d.Width / 2 - gap, 0),
            Surfaces.Distal => new Point(d.Width / 2 + gap, 0),
            Surfaces.Buccal => new Point(0, d.Depth / 2 + gap),
            _ => new Point(0, -d.Depth / 2 - gap)
        };
        return local.Transform(f.Occlusal);
    }

    /// <summary>The gum: a soft band over the root side of the cervical line, so the tooth sits in tissue rather than in space.</summary>
    private void DrawGum(DrawingContext dc, Frame f, int fdi)
    {
        var d = ToothArt.Dimensions(fdi);
        var half = Math.Min(f.Side.Width / 2 - 6, (d.Width / 2 + 5.5) * f.SideScale);
        var dir = f.RootsUp ? -1 : 1;
        var y = f.Cervical.Y;
        var depth = d.RootLength * f.SideScale + 8;
        var x0 = f.Cervical.X - half;
        var x1 = f.Cervical.X + half;
        var crest = 1.7 * f.SideScale;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            // A scalloped margin that rises between teeth and dips at the neck.
            c.BeginFigure(new Point(x0, y - dir * crest), true);
            c.QuadraticBezierTo(new Point(f.Cervical.X - half * 0.5, y + dir * crest * 0.9), new Point(f.Cervical.X, y + dir * crest * 0.75));
            c.QuadraticBezierTo(new Point(f.Cervical.X + half * 0.5, y + dir * crest * 0.9), new Point(x1, y - dir * crest));
            c.LineTo(new Point(x1, y + dir * depth));
            c.LineTo(new Point(x0, y + dir * depth));
            c.EndFigure(true);
        }
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, f.RootsUp ? 1 : 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, f.RootsUp ? 0 : 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Palette.WithAlpha(Palette.Gum, 0.62), 0),
                new GradientStop(Palette.WithAlpha(Palette.GumLight, 0.42), 0.45),
                new GradientStop(Palette.WithAlpha(Palette.GumLight, 0.0), 1)
            }
        };
        var mask = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Colors.Transparent, 0),
                new GradientStop(Colors.Black, 0.22),
                new GradientStop(Colors.Black, 0.78),
                new GradientStop(Colors.Transparent, 1)
            }
        };
        using (dc.PushOpacityMask(mask, new Rect(x0, Math.Min(y - dir * crest, y + dir * depth), x1 - x0, depth + crest)))
            dc.DrawGeometry(brush, null, g);
        // Bone level: a fine dotted line a little way down the root.
        var bone = y + dir * 2.4 * f.SideScale;
        dc.DrawLine(new Pen(Palette.Brush(Palette.DentineLine, 0.6), 1, new DashStyle(new[] { 1.0, 4.0 }, 0), PenLineCap.Round),
            new Point(x0 + half * 0.3, bone), new Point(x1 - half * 0.3, bone));
    }

    // ───────────────────────────── Input ─────────────────────────────

    private Surfaces HitTest(Point p)
    {
        if (Current is not { } fdi) return Surfaces.None;
        var f = ComputeFrame(fdi);
        var d = ToothArt.Dimensions(fdi);
        foreach (var s in Teeth.SurfaceOrder)
        {
            if (s == Surfaces.Occlusal) continue;
            var lp = LabelPoint(f, d, s);
            if (Math.Abs(lp.X - p.X) <= 15 && Math.Abs(lp.Y - p.Y) <= 15) return s;
        }
        return f.Occlusal.TryInvert(out var inv) ? ToothArt.HitSurface(fdi, p.Transform(inv)) : Surfaces.None;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!CanSelectSurfaces) return;
        var hit = e.Pointer.Type == PointerType.Touch ? Surfaces.None : HitTest(e.GetPosition(this));
        if (hit == _hover) return;
        _hover = hit;
        Cursor = hit == Surfaces.None ? Cursor.Default : new Cursor(StandardCursorType.Hand);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover == Surfaces.None) return;
        _hover = Surfaces.None;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!CanSelectSurfaces || State is null) return;
        var hit = HitTest(e.GetPosition(this));
        if (hit == Surfaces.None) return;
        State.ToggleSurface(hit);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!CanSelectSurfaces || State is null) return;
        var s = e.Key switch
        {
            Key.M => Surfaces.Mesial,
            Key.D => Surfaces.Distal,
            Key.O or Key.I => Surfaces.Occlusal,
            Key.B or Key.F => Surfaces.Buccal,
            Key.L or Key.P => Surfaces.Lingual,
            _ => Surfaces.None
        };
        if (s == Surfaces.None) return;
        State.ToggleSurface(s);
        e.Handled = true;
    }
}
