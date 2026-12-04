using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using HarborRadar.Models;

namespace HarborRadar.Controls;

/// <summary>
/// A plan position indicator: a north-up polar display centred on the station, drawn entirely in one
/// phosphor colour. A beam sweeps round once every <see cref="SweepSeconds"/>; each contact is repainted
/// at its current position as the beam crosses it and then fades until the next pass.
/// </summary>
public sealed class RadarScope : Control
{
    public static readonly StyledProperty<IReadOnlyList<IRadarContact>?> ContactsProperty =
        AvaloniaProperty.Register<RadarScope, IReadOnlyList<IRadarContact>?>(nameof(Contacts));

    public static readonly StyledProperty<object?> SelectedContactProperty =
        AvaloniaProperty.Register<RadarScope, object?>(nameof(SelectedContact), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<double> RangeNmProperty =
        AvaloniaProperty.Register<RadarScope, double>(nameof(RangeNm), 6);

    public static readonly StyledProperty<double> SweepSecondsProperty =
        AvaloniaProperty.Register<RadarScope, double>(nameof(SweepSeconds), 3.75);

    public static readonly StyledProperty<Color> PhosphorProperty =
        AvaloniaProperty.Register<RadarScope, Color>(nameof(Phosphor), Color.Parse("#4CFF7A"));

    public static readonly StyledProperty<Color> ScreenProperty =
        AvaloniaProperty.Register<RadarScope, Color>(nameof(Screen), Color.Parse("#030B06"));

    private const int EchoCount = 4;
    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    private static readonly Geometry Hull = Shape((0, -7.5), (4.4, 5.5), (0, 3), (-4.4, 5.5));
    private static readonly Geometry Diamond = Shape((0, -6.5), (6.5, 0), (0, 6.5), (-6.5, 0));
    private static readonly (double Bearing, double Reach, int Seed)[] Clutter = MakeClutter();

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Dictionary<IRadarContact, Blip> _blips = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, FormattedText> _texts = [];
    private readonly List<IRadarContact> _gone = [];
    private readonly List<(FormattedText Label, Point At, bool Bright)> _labels = [];
    private readonly List<Rect> _taken = [];

    private Palette? _palette;
    private IBrush? _screenBrush;
    private IBrush? _glowBrush;
    private Typeface _typeface = Typeface.Default;
    private Geometry? _land;
    private Geometry? _structures;
    private Geometry? _fairways;
    private Geometry? _buoys;
    private Geometry? _ticks;
    private (double X, double Y, double Radius, double Scale) _chartKey;
    private bool _attached;
    private bool _compactTexts;
    private double _sweep;
    private double _lastStep;

    static RadarScope()
    {
        AffectsRender<RadarScope>(
            ContactsProperty, SelectedContactProperty, RangeNmProperty, PhosphorProperty, ScreenProperty);
        ClipToBoundsProperty.OverrideDefaultValue<RadarScope>(true);
    }

    /// <summary>The contacts to plot. Read every frame, so the list may change freely.</summary>
    public IReadOnlyList<IRadarContact>? Contacts
    {
        get => GetValue(ContactsProperty);
        set => SetValue(ContactsProperty, value);
    }

    /// <summary>The contact the operator tapped, or null.</summary>
    public object? SelectedContact
    {
        get => GetValue(SelectedContactProperty);
        set => SetValue(SelectedContactProperty, value);
    }

    /// <summary>Distance from the centre to the outer ring, in nautical miles.</summary>
    public double RangeNm
    {
        get => GetValue(RangeNmProperty);
        set => SetValue(RangeNmProperty, value);
    }

    /// <summary>Seconds for one turn of the beam.</summary>
    public double SweepSeconds
    {
        get => GetValue(SweepSecondsProperty);
        set => SetValue(SweepSecondsProperty, value);
    }

    public Color Phosphor
    {
        get => GetValue(PhosphorProperty);
        set => SetValue(PhosphorProperty, value);
    }

    public Color Screen
    {
        get => GetValue(ScreenProperty);
        set => SetValue(ScreenProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        // Without this the control would only take pointer input where something happens to be drawn.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

        if (!TryLayout(out var centre, out var radius, out var scale, out var compact))
        {
            return;
        }

        var palette = _palette ??= new Palette(Phosphor);
        var now = _clock.Elapsed.TotalSeconds;
        var range = radius / scale;
        var selected = SelectedContact as IRadarContact;

        if (compact != _compactTexts)
        {
            _compactTexts = compact;
            _texts.Clear();
        }

        EnsureBrushes();
        EnsureChart(centre, radius, scale, compact);

        context.DrawEllipse(_screenBrush, null, centre, radius, radius);
        context.DrawEllipse(_glowBrush, null, centre, radius, radius);

        var disc = new EllipseGeometry(new Rect(centre.X - radius, centre.Y - radius, radius * 2, radius * 2));
        using (context.PushGeometryClip(disc))
        {
            DrawChart(context, palette, centre, scale);
            DrawClutter(context, palette, centre, radius, now);
            DrawGraticule(context, palette, centre, radius, range, compact);
            DrawSweep(context, palette, centre, radius);

            if (selected is not null && _blips.TryGetValue(selected, out var chosen))
            {
                DrawSelection(context, palette, centre, radius, scale, selected, chosen);
            }

            DrawBlips(context, palette, centre, radius, scale, range, now, selected, compact);
        }

        DrawRim(context, palette, centre, radius, compact);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _typeface = new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, FontWeight.Medium);
        _texts.Clear();
        _attached = true;
        RequestFrame();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _attached = false;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PhosphorProperty || change.Property == ScreenProperty)
        {
            _palette = null;
            _screenBrush = null;
            _glowBrush = null;
            _texts.Clear();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!TryLayout(out var centre, out var radius, out _, out _))
        {
            return;
        }

        var at = e.GetPosition(this);
        if (Distance(at, centre) > radius + 6)
        {
            return;
        }

        // A fingertip is less exact than a mouse pointer. Open water clears the selection.
        var reach = e.Pointer.Type == PointerType.Mouse ? 18 : 28;
        SetCurrentValue(SelectedContactProperty, Hit(at, reach));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Cursor = Hit(e.GetPosition(this), 18) is null ? Cursor.Default : HandCursor;
    }

    private static Geometry Shape(params (double X, double Y)[] points)
    {
        var geometry = new StreamGeometry();
        using (var figure = geometry.Open())
        {
            figure.BeginFigure(new Point(points[0].X, points[0].Y), true);
            for (var i = 1; i < points.Length; i++)
            {
                figure.LineTo(new Point(points[i].X, points[i].Y));
            }

            figure.EndFigure(true);
        }

        return geometry;
    }

    /// <summary>Sea clutter: fixed speckle on the seaward side, thickest close to the aerial.</summary>
    private static (double Bearing, double Reach, int Seed)[] MakeClutter()
    {
        var random = new Random(1907);
        var points = new (double, double, int)[150];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = (95 + (random.NextDouble() * 180), 0.05 + (Math.Pow(random.NextDouble(), 1.7) * 0.5), random.Next());
        }

        return points;
    }

    private static double Distance(Point a, Point b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    private static Point Polar(Point centre, double bearing, double distance)
    {
        var radians = bearing * Math.PI / 180;
        return new Point(centre.X + (Math.Sin(radians) * distance), centre.Y - (Math.Cos(radians) * distance));
    }

    private static Point ToScreen(Point centre, double scale, double x, double y) =>
        new(centre.X + (x * scale), centre.Y - (y * scale));

    private bool TryLayout(out Point centre, out double radius, out double scale, out bool compact)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        compact = size < 480;
        centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        radius = (size / 2) - (compact ? 20 : 26);
        scale = radius / Math.Max(0.1, RangeNm);
        return radius > 40;
    }

    private void RequestFrame() => TopLevel.GetTopLevel(this)?.RequestAnimationFrame(OnFrame);

    private void OnFrame(TimeSpan time)
    {
        if (!_attached)
        {
            return;
        }

        Step(_clock.Elapsed.TotalSeconds);
        if (IsEffectivelyVisible)
        {
            InvalidateVisual();
        }

        RequestFrame();
    }

    /// <summary>Turns the beam and repaints every contact it has crossed since the last frame.</summary>
    private void Step(double now)
    {
        var period = Math.Max(1, SweepSeconds);
        var previous = _sweep;
        _sweep = now / period * 360 % 360;
        var advance = Geo.Normalize(_sweep - previous);

        // After a long gap (a hidden browser tab) the beam has been right round: repaint everything.
        var stalled = now - _lastStep > period / 2;
        _lastStep = now;

        var contacts = Contacts;
        if (contacts is null || contacts.Count == 0)
        {
            _blips.Clear();
            return;
        }

        foreach (var contact in contacts)
        {
            if (!_blips.TryGetValue(contact, out var blip))
            {
                blip = new Blip();
                _blips[contact] = blip;
                blip.Paint(contact, now, period);
                continue;
            }

            if (stalled || Geo.Normalize(Geo.Bearing(contact.X, contact.Y) - previous) <= advance)
            {
                blip.Paint(contact, now, period);
            }
        }

        if (_blips.Count > contacts.Count)
        {
            _gone.Clear();
            foreach (var known in _blips.Keys)
            {
                var present = false;
                foreach (var contact in contacts)
                {
                    present |= ReferenceEquals(contact, known);
                }

                if (!present)
                {
                    _gone.Add(known);
                }
            }

            foreach (var lost in _gone)
            {
                _blips.Remove(lost);
            }
        }
    }

    private IRadarContact? Hit(Point at, double reach)
    {
        if (!TryLayout(out var centre, out _, out var scale, out _))
        {
            return null;
        }

        IRadarContact? nearest = null;
        foreach (var (contact, blip) in _blips)
        {
            var distance = Distance(at, ToScreen(centre, scale, blip.X, blip.Y));
            if (distance < reach)
            {
                reach = distance;
                nearest = contact;
            }
        }

        return nearest;
    }

    private void EnsureBrushes()
    {
        if (_screenBrush is not null)
        {
            return;
        }

        var glow = Phosphor;
        _screenBrush = new ImmutableSolidColorBrush(Screen);
        _glowBrush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb(30, glow.R, glow.G, glow.B), 0),
                new GradientStop(Color.FromArgb(12, glow.R, glow.G, glow.B), 0.7),
                new GradientStop(Color.FromArgb(3, glow.R, glow.G, glow.B), 1),
            },
        }.ToImmutable();
    }

    /// <summary>Rebuilds the coastline in screen coordinates when the size or the range has changed.</summary>
    private void EnsureChart(Point centre, double radius, double scale, bool compact)
    {
        var key = (centre.X, centre.Y, radius, scale);
        if (_land is not null && key == _chartKey)
        {
            return;
        }

        _chartKey = key;
        _land = Lines(HarborChart.Land, true, centre, scale);
        _structures = Lines(HarborChart.Structures, false, centre, scale);
        _fairways = Lines(HarborChart.Fairways, false, centre, scale);

        var buoys = new StreamGeometry();
        using (var figure = buoys.Open())
        {
            foreach (var (x, y) in HarborChart.Buoys)
            {
                var at = ToScreen(centre, scale, x, y);
                figure.BeginFigure(new Point(at.X, at.Y - 3.5), false);
                figure.LineTo(new Point(at.X + 3.5, at.Y));
                figure.LineTo(new Point(at.X, at.Y + 3.5));
                figure.LineTo(new Point(at.X - 3.5, at.Y));
                figure.EndFigure(true);
            }
        }

        _buoys = buoys;

        var ticks = new StreamGeometry();
        using (var figure = ticks.Open())
        {
            for (var bearing = 0; bearing < 360; bearing += compact ? 10 : 5)
            {
                var length = bearing % 30 == 0 ? 10 : bearing % 10 == 0 ? 6 : 3;
                figure.BeginFigure(Polar(centre, bearing, radius - length), false);
                figure.LineTo(Polar(centre, bearing, radius));
                figure.EndFigure(false);
            }
        }

        _ticks = ticks;
    }

    private static Geometry Lines((double X, double Y)[][] lines, bool closed, Point centre, double scale)
    {
        var geometry = new StreamGeometry();
        using (var figure = geometry.Open())
        {
            foreach (var line in lines)
            {
                figure.BeginFigure(ToScreen(centre, scale, line[0].X, line[0].Y), closed);
                for (var i = 1; i < line.Length; i++)
                {
                    figure.LineTo(ToScreen(centre, scale, line[i].X, line[i].Y));
                }

                figure.EndFigure(closed);
            }
        }

        return geometry;
    }

    private void DrawChart(DrawingContext context, Palette palette, Point centre, double scale)
    {
        context.DrawGeometry(palette.Brush(0.075), palette.Pen(0.42, 1.2), _land!);
        context.DrawGeometry(null, palette.Pen(0.15, 1, true), _fairways!);
        context.DrawGeometry(null, palette.Pen(0.62, 1.8), _structures!);
        context.DrawGeometry(null, palette.Pen(0.45, 1), _buoys!);

        var (x, y, reach) = HarborChart.Anchorage;
        context.DrawEllipse(null, palette.Pen(0.2, 1, true), ToScreen(centre, scale, x, y), reach * scale, reach * scale);
    }

    private void DrawClutter(DrawingContext context, Palette palette, Point centre, double radius, double now)
    {
        var period = Math.Max(1, SweepSeconds);
        var turn = (int)(now / period);
        foreach (var (bearing, reach, seed) in Clutter)
        {
            // Each speck lights as the beam passes and dies away within a second. Not every pass returns an echo.
            var age = Geo.Normalize(_sweep - bearing) / 360 * period;
            if (age > 1.1 || ((seed + (turn * 7919)) & 3) == 0)
            {
                continue;
            }

            var at = Polar(centre, bearing, reach * radius);
            context.FillRectangle(palette.Brush(0.42 * Math.Exp(-age / 0.3)), new Rect(at.X - 1, at.Y - 1, 2, 2));
        }
    }

    private void DrawGraticule(DrawingContext context, Palette palette, Point centre, double radius, double range, bool compact)
    {
        for (var bearing = 0; bearing < 360; bearing += 30)
        {
            var pen = palette.Pen(bearing % 90 == 0 ? 0.17 : 0.09, 1);
            context.DrawLine(pen, Polar(centre, bearing, 14), Polar(centre, bearing, radius));
        }

        for (var ring = 1; ring <= 3; ring++)
        {
            var reach = radius * ring / 3;
            if (ring < 3)
            {
                context.DrawEllipse(null, palette.Pen(0.27, 1), centre, reach, reach);
            }

            var miles = range * ring / 3;
            var label = Text("ring", miles.ToString(miles < 1 ? "0.00" : "0.0", CultureInfo.InvariantCulture), compact ? 8.5 : 9.5, palette.Brush(0.55));
            context.DrawText(label, new Point(centre.X + 5, centre.Y - reach + (ring < 3 ? 3 : 12)));
        }

        context.DrawEllipse(palette.Brush(0.95), null, centre, 2.5, 2.5);
        context.DrawEllipse(null, palette.Pen(0.5, 1), centre, 6.5, 6.5);
    }

    private void DrawSweep(DrawingContext context, Palette palette, Point centre, double radius)
    {
        // The conic gradient starts at the beam and runs clockwise, so its last quarter is the afterglow behind it.
        var glow = Phosphor;
        var clear = Color.FromArgb(0, glow.R, glow.G, glow.B);
        var trail = new ConicGradientBrush
        {
            Center = RelativePoint.Center,
            Angle = _sweep,
            GradientStops =
            {
                new GradientStop(clear, 0),
                new GradientStop(clear, 0.74),
                new GradientStop(Color.FromArgb(20, glow.R, glow.G, glow.B), 0.88),
                new GradientStop(Color.FromArgb(92, glow.R, glow.G, glow.B), 1),
            },
        }.ToImmutable();

        context.DrawEllipse(trail, null, centre, radius, radius);
        context.DrawLine(palette.Pen(0.95, 1.6), centre, Polar(centre, _sweep, radius));
    }

    private void DrawSelection(
        DrawingContext context, Palette palette, Point centre, double radius, double scale, IRadarContact contact, Blip blip)
    {
        var at = ToScreen(centre, scale, blip.X, blip.Y);
        var reach = Geo.Distance(blip.X, blip.Y) * scale;

        // Range marker through the contact and a bearing line out to the rim.
        var marker = palette.Pen(0.42, 1, true);
        context.DrawEllipse(null, marker, centre, reach, reach);
        context.DrawLine(marker, centre, Polar(centre, Geo.Bearing(blip.X, blip.Y), radius));

        var track = contact.Track;
        if (track.Count == 0)
        {
            return;
        }

        var line = palette.Pen(0.5, 1.2);
        var dot = palette.Brush(0.75);
        var from = ToScreen(centre, scale, track[0].X, track[0].Y);
        for (var i = 0; i < track.Count; i++)
        {
            var to = ToScreen(centre, scale, track[i].X, track[i].Y);
            if (i > 0)
            {
                context.DrawLine(line, from, to);
            }

            context.DrawEllipse(dot, null, to, 1.7, 1.7);
            from = to;
        }

        context.DrawLine(line, from, at);
    }

    private void DrawBlips(
        DrawingContext context,
        Palette palette,
        Point centre,
        double radius,
        double scale,
        double range,
        double now,
        IRadarContact? selected,
        bool compact)
    {
        var period = Math.Max(1, SweepSeconds);
        foreach (var (contact, blip) in _blips)
        {
            if (Geo.Distance(blip.X, blip.Y) > range * 1.03)
            {
                continue;
            }

            var at = ToScreen(centre, scale, blip.X, blip.Y);
            var chosen = ReferenceEquals(contact, selected);
            var distress = blip.Status == VesselStatus.Distress;

            // Fresh paint is full brightness; it decays towards a floor so the contact never quite vanishes.
            var glow = distress ? 1 : 0.34 + (0.66 * Math.Exp(-(now - blip.PaintedAt) / 1.3));
            if (chosen)
            {
                glow = Math.Max(glow, 0.8);
            }

            for (var i = 0; i < blip.Echoes; i++)
            {
                var echo = blip.Echo[i];
                var fade = 1 - ((now - echo.At) / (period * (EchoCount + 1)));
                if (fade > 0)
                {
                    context.DrawEllipse(palette.Brush(0.34 * fade), null, ToScreen(centre, scale, echo.X, echo.Y), 1.6, 1.6);
                }
            }

            context.DrawEllipse(palette.Brush(0.13 * glow), null, at, 10, 10);

            switch (blip.Status)
            {
                case VesselStatus.Underway:
                    // A line along the course, longer the faster she goes, and a hull pointing where the bow points.
                    using (context.PushTransform(Rotate(blip.Course, at)))
                    {
                        context.DrawLine(palette.Pen(0.8 * glow, 1.2), new Point(0, -7), new Point(0, -9 - Math.Min(32, blip.Speed * 1.6)));
                    }

                    using (context.PushTransform(Rotate(blip.Heading, at)))
                    {
                        context.DrawGeometry(palette.Brush(glow), null, Hull);
                    }

                    break;

                case VesselStatus.Anchored:
                {
                    // A ring that breathes slowly, like a ship riding to her cable.
                    var swell = 5.4 + (0.9 * Math.Sin((now * 2.1) + (blip.X * 9)));
                    context.DrawEllipse(null, palette.Pen(glow, 1.5), at, swell, swell);
                    context.DrawEllipse(palette.Brush(glow), null, at, 1.8, 1.8);
                    break;
                }

                case VesselStatus.Moored:
                    context.FillRectangle(palette.Brush(0.8 * glow), new Rect(at.X - 3.5, at.Y - 3.5, 7, 7));
                    break;

                default:
                {
                    // Distress never fades: it flashes and sends out rings until someone looks at it.
                    for (var ring = 0; ring < 2; ring++)
                    {
                        var phase = ((now / 1.5) + (ring * 0.5)) % 1;
                        var reach = 7 + (24 * phase);
                        context.DrawEllipse(null, palette.Pen(0.8 * (1 - phase), 1.4), at, reach, reach);
                    }

                    using (context.PushTransform(Matrix.CreateTranslation(at.X, at.Y)))
                    {
                        context.DrawGeometry(now * 2.5 % 1 < 0.6 ? palette.Brush(1) : null, palette.Pen(1, 1.5), Diamond);
                    }

                    break;
                }
            }

            if (chosen)
            {
                DrawBrackets(context, palette.Pen(1, 1.4), at);
            }

            // Names are placed after every blip is drawn, so that none of them covers a contact.
            _taken.Add(new Rect(at.X - 9, at.Y - 9, 18, 18));
            if (chosen || distress || !compact)
            {
                var bright = chosen || distress;
                var label = Text(bright ? "name-bright" : "name", contact.Name, compact ? 9 : 10, palette.Brush(bright ? 1 : 0.58));
                _labels.Add((label, at, bright));
            }
        }

        // The selected contact and any in distress get first choice of position.
        PlaceLabels(context, centre, radius, true);
        PlaceLabels(context, centre, radius, false);
        _labels.Clear();
        _taken.Clear();
    }

    /// <summary>
    /// Puts each name beside its blip, trying the four corners in turn and taking the first that is
    /// clear of other blips and names. A name with nowhere to go is left out for this frame, unless it matters.
    /// </summary>
    private void PlaceLabels(DrawingContext context, Point centre, double radius, bool priority)
    {
        foreach (var (label, at, bright) in _labels)
        {
            if (bright != priority)
            {
                continue;
            }

            var width = label.Width;
            var height = label.Height;
            Rect? place = null;
            for (var corner = 0; corner < 6 && place is null; corner++)
            {
                var x = corner % 2 == 0 ? at.X + 12 : at.X - 12 - width;
                var y = corner switch
                {
                    0 or 1 => at.Y - 8 - height,
                    2 or 3 => at.Y + 8,
                    _ => at.Y - (height / 2),
                };
                var candidate = new Rect(x, y, width, height);

                var clear = Distance(candidate.Center, centre) + (width / 2) < radius;
                foreach (var taken in _taken)
                {
                    clear &= !taken.Intersects(candidate);
                }

                if (clear)
                {
                    place = candidate;
                }
            }

            if (place is null && priority)
            {
                place = new Rect(at.X + 12, at.Y - 8 - height, width, height);
            }

            if (place is { } spot)
            {
                _taken.Add(spot.Inflate(2));
                context.DrawText(label, spot.TopLeft);
            }
        }
    }

    private static Matrix Rotate(double bearing, Point at) =>
        Matrix.CreateRotation(bearing * Math.PI / 180) * Matrix.CreateTranslation(at.X, at.Y);

    private static void DrawBrackets(DrawingContext context, IPen pen, Point at)
    {
        const double Half = 13;
        const double Arm = 5;
        for (var sx = -1; sx <= 1; sx += 2)
        {
            for (var sy = -1; sy <= 1; sy += 2)
            {
                var corner = new Point(at.X + (sx * Half), at.Y + (sy * Half));
                context.DrawLine(pen, corner, new Point(corner.X - (sx * Arm), corner.Y));
                context.DrawLine(pen, corner, new Point(corner.X, corner.Y - (sy * Arm)));
            }
        }
    }

    private void DrawRim(DrawingContext context, Palette palette, Point centre, double radius, bool compact)
    {
        context.DrawEllipse(null, palette.Pen(0.8, 1.5), centre, radius, radius);
        context.DrawGeometry(null, palette.Pen(0.55, 1), _ticks!);

        for (var bearing = 0; bearing < 360; bearing += 30)
        {
            var cardinal = bearing % 90 == 0;
            var label = Text(
                cardinal ? "bearing-bright" : "bearing",
                bearing.ToString("000", CultureInfo.InvariantCulture),
                compact ? 8.5 : 10,
                palette.Brush(cardinal ? 0.9 : 0.55));
            var at = Polar(centre, bearing, radius + (compact ? 11 : 14));
            context.DrawText(label, new Point(at.X - (label.Width / 2), at.Y - (label.Height / 2)));
        }
    }

    /// <summary>Laying out text is the costly part of a frame, so each label is built once and kept.</summary>
    private FormattedText Text(string kind, string text, double size, IBrush brush)
    {
        var key = kind + ":" + text;
        if (!_texts.TryGetValue(key, out var formatted))
        {
            formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, size, brush);
            _texts[key] = formatted;
        }

        return formatted;
    }

    /// <summary>What the beam last saw of one contact.</summary>
    private sealed class Blip
    {
        public double X { get; private set; }

        public double Y { get; private set; }

        public double Speed { get; private set; }

        public double Course { get; private set; }

        public double Heading { get; private set; }

        public VesselStatus Status { get; private set; }

        public double PaintedAt { get; private set; } = double.NegativeInfinity;

        public (double X, double Y, double At)[] Echo { get; } = new (double, double, double)[EchoCount];

        public int Echoes { get; private set; }

        public void Paint(IRadarContact contact, double now, double period)
        {
            // Leave an echo where the last paint was, if the contact has moved far enough to tell them apart.
            var seen = !double.IsNegativeInfinity(PaintedAt);
            if (seen && Geo.Distance(contact.X - X, contact.Y - Y) > 0.004 && now - PaintedAt < period * 2)
            {
                for (var i = EchoCount - 1; i > 0; i--)
                {
                    Echo[i] = Echo[i - 1];
                }

                Echo[0] = (X, Y, PaintedAt);
                Echoes = Math.Min(EchoCount, Echoes + 1);
            }

            X = contact.X;
            Y = contact.Y;
            Speed = contact.SpeedKn;
            Course = contact.CourseDeg;
            Heading = contact.HeadingDeg;
            Status = contact.Status;
            PaintedAt = now;
        }
    }

    /// <summary>One colour at many strengths. Brushes and pens are made on first use and reused every frame.</summary>
    private sealed class Palette(Color color)
    {
        private const int Levels = 40;
        private static readonly ImmutableDashStyle Dashes = new([4, 4], 0);
        private readonly ImmutableSolidColorBrush?[] _brushes = new ImmutableSolidColorBrush?[Levels + 1];
        private readonly Dictionary<int, IPen> _pens = [];

        public ImmutableSolidColorBrush Brush(double opacity)
        {
            var level = (int)Math.Round(Math.Clamp(opacity, 0, 1) * Levels);
            return _brushes[level] ??= new ImmutableSolidColorBrush(color, level / (double)Levels);
        }

        public IPen Pen(double opacity, double thickness, bool dashed = false)
        {
            var brush = Brush(opacity);
            var level = (int)Math.Round(Math.Clamp(opacity, 0, 1) * Levels);
            var key = level | ((int)Math.Round(thickness * 10) << 8) | (dashed ? 1 << 20 : 0);
            if (!_pens.TryGetValue(key, out var pen))
            {
                pen = new ImmutablePen(brush, thickness, dashed ? Dashes : null, PenLineCap.Round);
                _pens[key] = pen;
            }

            return pen;
        }
    }
}
