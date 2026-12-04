using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using SpatialGallery.Models;
using SpatialGallery.Services;
using SpatialGallery.Space;

namespace SpatialGallery.Controls;

/// <summary>
/// Draws the gallery and turns pointer, wheel, touch and keyboard input into camera motion.
/// Each animation frame it steps the session, works out which chunks of space are in view,
/// projects their photos through the camera and paints them back to front.
/// </summary>
public sealed class GalleryCanvas : Control
{
    public static readonly StyledProperty<GallerySession?> SessionProperty =
        AvaloniaProperty.Register<GalleryCanvas, GallerySession?>(nameof(Session));

    /// <summary>The part of the view covered by overlays, so framed photos sit in the clear part.</summary>
    public static readonly StyledProperty<Thickness> ViewPaddingProperty =
        AvaloniaProperty.Register<GalleryCanvas, Thickness>(nameof(ViewPadding));

    /// <summary>Size of the detail card in the bottom right corner, or zero when it is docked elsewhere.</summary>
    public static readonly StyledProperty<Size> DetailCornerProperty =
        AvaloniaProperty.Register<GalleryCanvas, Size>(nameof(DetailCorner));

    private const int FogLevels = 48;
    private const int DustCount = 150;
    private const int DustLevels = 8;
    private const double DustBoxX = 3400;
    private const double DustBoxY = 2400;
    private const double DustBoxZ = 3000;
    private const double DragThreshold = 6;
    private const double DefaultGrabDepth = 1500;
    private const double KeyPanForce = 2900;
    private const double KeyFlyForce = 3400;
    private const double WheelImpulse = 900;

    private struct DrawItem
    {
        public Tile Tile;
        public Bitmap? Bitmap;
        public Matrix Transform;
        public Rect Bounds;
        public double Width;
        public double Height;
        public double Depth;
        public double ScreenWidth;
        public double X0, Y0, X1, Y1, X2, Y2, X3, Y3;
        public float Fog;
        public float Alpha;
        public float Fade;
    }

    private struct DustMote
    {
        public double X0, Y0, X1, Y1, Size;
        public int Level;
        public bool Streak;
    }

    private static readonly Color s_backdrop = Color.FromRgb(6, 7, 11);
    private static readonly IImmutableBrush s_backdropBrush = new ImmutableSolidColorBrush(s_backdrop);
    private static readonly IImmutableBrush[] s_fog = BuildVeils(FogLevels, s_backdrop, 255);
    private static readonly IImmutableBrush[] s_dustBrushes = BuildVeils(DustLevels, Colors.White, 150);
    private static readonly IPen[] s_dustPens = BuildPens(s_dustBrushes, 1.1);
    private static readonly IImmutableBrush s_hoverVeil = new ImmutableSolidColorBrush(Color.FromArgb(24, 255, 255, 255));
    private static readonly IImmutableBrush s_hoverStroke = new ImmutableSolidColorBrush(Color.FromArgb(170, 255, 255, 255));
    private static readonly IImmutableBrush s_selectStroke = new ImmutableSolidColorBrush(Color.FromArgb(240, 255, 255, 255));
    private static readonly IImmutableBrush s_coolGlow = MakeGlow(Color.FromRgb(52, 84, 190), 44);
    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);

    private readonly ThumbnailCache _cache = new();
    private readonly Dictionary<int, IImmutableBrush> _placeholders = new();
    private readonly Dictionary<int, Point> _pointers = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly double[] _dustX = new double[DustCount];
    private readonly double[] _dustY = new double[DustCount];
    private readonly double[] _dustZ = new double[DustCount];
    private readonly DustMote[] _dust = new DustMote[DustCount];
    private DrawItem[] _items = new DrawItem[256];
    private double[] _keys = new double[256];
    private int _count;
    private int _dustVisible;

    private GallerySession? _session;
    private TopLevel? _topLevel;
    private bool _attached;
    private bool _frameRequested;
    private long _frame;
    private double _lastTick;
    private bool _dirty = true;
    private double _animateUntil;
    private double _statsAt;
    private int _statsFrames;
    private int _visibleChunks;
    private double _nearbyAt = -1;

    private Point _pointerPos;
    private bool _pointerInside;
    private Point _pressPos;
    private double _pressTime;
    private bool _dragging;
    private double _grabDepth = DefaultGrabDepth;
    private Point _lastMovePos;
    private double _lastMoveTime;
    private double _dragVx;
    private double _dragVy;
    private double _pinchDistance;
    private Point _pinchCentre;
    private double _pinchVz;
    private Tile? _hover;

    private bool _keyLeft;
    private bool _keyRight;
    private bool _keyUp;
    private bool _keyDown;
    private bool _keyForward;
    private bool _keyBack;

    private double _focus;
    private double _ambientR = 70;
    private double _ambientG = 90;
    private double _ambientB = 160;
    private Color _glowColor;
    private IImmutableBrush _glowBrush = MakeGlow(Color.FromRgb(70, 90, 160), 40);

    public GalleryCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.MediumQuality);

        var rng = new Rng(0xD057D057u);
        for (var i = 0; i < DustCount; i++)
        {
            _dustX[i] = rng.NextDouble() * DustBoxX;
            _dustY[i] = rng.NextDouble() * DustBoxY;
            _dustZ[i] = rng.NextDouble() * DustBoxZ;
        }

        _cache.Updated += MarkDirty;
        AddHandler(PointerTouchPadGestureMagnifyEvent, OnTouchPadMagnify);
    }

    public GallerySession? Session
    {
        get => GetValue(SessionProperty);
        set => SetValue(SessionProperty, value);
    }

    public Thickness ViewPadding
    {
        get => GetValue(ViewPaddingProperty);
        set => SetValue(ViewPaddingProperty, value);
    }

    public Size DetailCorner
    {
        get => GetValue(DetailCornerProperty);
        set => SetValue(DetailCornerProperty, value);
    }

    /// <summary>Raised after each redraw, so the frosted overlays can repaint what is behind them.</summary>
    public event EventHandler? FrameAdvanced;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == SessionProperty)
        {
            if (_session is not null)
            {
                _session.SelectionChanged -= OnSelectionChanged;
                _session.FilterChanged -= MarkDirty;
            }

            _session = change.GetNewValue<GallerySession?>();
            if (_session is not null)
            {
                _session.SelectionChanged += OnSelectionChanged;
                _session.FilterChanged += MarkDirty;
            }

            _dirty = true;
        }
        else if (change.Property == ViewPaddingProperty || change.Property == DetailCornerProperty ||
                 change.Property == BoundsProperty)
        {
            _dirty = true;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _attached = true;
        _lastTick = _clock.Elapsed.TotalSeconds;
        _statsAt = _lastTick;
        _dirty = true;
        RequestFrame();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        _topLevel = null;
    }

    private void MarkDirty() => _dirty = true;

    private void OnSelectionChanged()
    {
        _cache.SetLarge(_session?.Selected?.Photo);
        _dirty = true;
    }

    // ------------------------------------------------------------------ frame loop

    private void RequestFrame()
    {
        if (!_attached || _frameRequested || _topLevel is null)
            return;

        _frameRequested = true;
        _topLevel.RequestAnimationFrame(OnFrame);
    }

    private void OnFrame(TimeSpan time)
    {
        _frameRequested = false;
        if (!_attached)
            return;

        Tick();
        RequestFrame();
    }

    private void Tick()
    {
        var now = _clock.Elapsed.TotalSeconds;
        var dt = Math.Clamp(now - _lastTick, 0, 0.05);
        _lastTick = now;
        _frame++;
        _statsFrames++;

        var session = _session;
        if (session is null)
            return;

        var bounds = Bounds;
        var padding = ViewPadding;
        var corner = DetailCorner;
        session.SetViewport(new Viewport(bounds.Width, bounds.Height, padding.Left, padding.Top, padding.Right,
            padding.Bottom, corner.Width, corner.Height));

        ApplyKeys(session.Camera, dt);
        var changed = session.Advance(dt);

        var cachedBefore = _cache.CachedCount;
        _cache.Pump(_frame, now, allowLargeDecode: !session.Camera.IsGliding);
        changed |= _cache.CachedCount != cachedBefore;

        // Ease the spotlight on the selected photo in and out.
        var focusTarget = session.Selected is not null ? 1.0 : 0.0;
        if (Math.Abs(focusTarget - _focus) > 0.0005)
        {
            _focus += (focusTarget - _focus) * (1 - Math.Exp(-7 * dt));
            if (Math.Abs(focusTarget - _focus) < 0.004)
                _focus = focusTarget;
            changed = true;
        }

        if (now - _nearbyAt > 0.35)
        {
            _nearbyAt = now;
            session.RefreshNearby();
        }

        changed |= UpdateAmbient(session, dt);

        // Nothing moving and nothing loading: skip the redraw entirely.
        if (changed || _dirty || now < _animateUntil)
        {
            _dirty = false;
            _cache.Evict(_frame);
            session.TrimChunks(_frame);
            BuildDrawList(session, now);
            UpdateHover(session);
            InvalidateVisual();
            FrameAdvanced?.Invoke(this, EventArgs.Empty);
        }

        if (now - _statsAt >= 0.5)
        {
            var fps = (int)Math.Round(_statsFrames / (now - _statsAt));
            _statsAt = now;
            _statsFrames = 0;
            session.ReportStats(new GalleryStats(fps, _visibleChunks, _count, _cache.CachedCount));
        }
    }

    private void ApplyKeys(Camera camera, double dt)
    {
        var x = (_keyRight ? 1 : 0) - (_keyLeft ? 1 : 0);
        var y = (_keyDown ? 1 : 0) - (_keyUp ? 1 : 0);
        var z = (_keyForward ? 1 : 0) - (_keyBack ? 1 : 0);
        if (x == 0 && y == 0 && z == 0)
            return;

        camera.CancelGlide();
        camera.Push(x * KeyPanForce * dt, y * KeyPanForce * dt, z * KeyFlyForce * dt);
    }

    private bool UpdateAmbient(GallerySession session, double dt)
    {
        // The backdrop glow drifts towards the colour of the nearest cluster.
        double targetR = 70, targetG = 90, targetB = 160;
        if (session.Nearby.Count > 0)
        {
            var accent = session.Nearby[0].Collection.Accent;
            targetR = (accent >> 16) & 0xFF;
            targetG = (accent >> 8) & 0xFF;
            targetB = accent & 0xFF;
        }

        var blend = 1 - Math.Exp(-1.4 * dt);
        _ambientR += (targetR - _ambientR) * blend;
        _ambientG += (targetG - _ambientG) * blend;
        _ambientB += (targetB - _ambientB) * blend;

        var color = Color.FromRgb((byte)((int)_ambientR & ~3), (byte)((int)_ambientG & ~3), (byte)((int)_ambientB & ~3));
        if (color == _glowColor)
            return false;

        _glowColor = color;
        _glowBrush = MakeGlow(color, 40);
        return true;
    }

    // ------------------------------------------------------------------ projection

    private void BuildDrawList(GallerySession session, double now)
    {
        _count = 0;
        _dustVisible = 0;
        _visibleChunks = 0;

        var view = session.Viewport;
        var w = view.Width;
        var h = view.Height;
        if (w < 2 || h < 2)
            return;

        var camera = session.Camera;
        var f = view.Focal;
        var cx = w / 2;
        var cy = h / 2;

        // Camera rotation: yaw about the vertical axis, then pitch about the horizontal one.
        var cosYaw = Math.Cos(camera.Yaw);
        var sinYaw = Math.Sin(camera.Yaw);
        var cosPitch = Math.Cos(camera.Pitch);
        var sinPitch = Math.Sin(camera.Pitch);
        double r11 = cosYaw, r13 = -sinYaw;
        double r21 = -sinPitch * sinYaw, r22 = cosPitch, r23 = -sinPitch * cosYaw;
        double r31 = cosPitch * sinYaw, r32 = sinPitch, r33 = cosPitch * cosYaw;

        BuildDust(camera, w, h, f, r11, r13, r21, r22, r23, r31, r32, r33);

        var selected = session.Selected;
        var selectedDepth = double.MaxValue;
        if (selected is not null)
        {
            selectedDepth = r31 * (selected.X - camera.X) + r32 * (selected.Y - camera.Y) +
                            r33 * (selected.Z - camera.Z);
        }

        var time = session.Time;
        var animating = false;

        // Walk the lattice cells that the view volume touches, nearest layer first.
        const double padX = GallerySession.CellX * 0.1 + 340;
        const double padY = GallerySession.CellY * 0.1 + 340;
        const double padZ = GallerySession.CellZ * 0.1;
        var k0 = (int)Math.Floor((camera.Z + GallerySession.Near - padZ) / GallerySession.CellZ);
        var k1 = (int)Math.Floor((camera.Z + GallerySession.Far + padZ) / GallerySession.CellZ);

        for (var k = k0; k <= k1; k++)
        {
            var layerFar = Math.Min(GallerySession.Far, (k + 1) * GallerySession.CellZ + padZ - camera.Z);
            if (layerFar <= GallerySession.Near)
                continue;

            var halfX = cx / f * layerFar + layerFar * 0.12 + padX;
            var halfY = cy / f * layerFar + layerFar * 0.12 + padY;
            var i0 = (int)Math.Floor((camera.X - halfX) / GallerySession.CellX);
            var i1 = (int)Math.Floor((camera.X + halfX) / GallerySession.CellX);
            var j0 = (int)Math.Floor((camera.Y - halfY) / GallerySession.CellY);
            var j1 = (int)Math.Floor((camera.Y + halfY) / GallerySession.CellY);

            for (var j = j0; j <= j1; j++)
            for (var i = i0; i <= i1; i++)
            {
                var cluster = session.GetCluster(i, j, k, _frame);
                var before = _count;

                foreach (var tile in cluster.Tiles)
                {
                    var dx = tile.X - camera.X;
                    var dy = tile.Y - camera.Y;
                    var dz = tile.Z - camera.Z;
                    var depth = r31 * dx + r32 * dy + r33 * dz;
                    if (depth < GallerySession.Near || depth > GallerySession.Far)
                        continue;

                    var camX = r11 * dx + r13 * dz;
                    var camY = r21 * dx + r22 * dy + r23 * dz;

                    // Cheap reject on a bounding circle before doing the full projection.
                    var reach = f * Math.Max(tile.Width, tile.Height) * 0.75 / depth;
                    var sx = cx + f * camX / depth;
                    var sy = cy + f * camY / depth;
                    if (sx + reach < 0 || sx - reach > w || sy + reach < 0 || sy - reach > h)
                        continue;

                    // Tiles pop into place when their chunk is first shown or re-filtered.
                    var age = time - tile.Born;
                    if (age < 0)
                    {
                        animating = true;
                        continue;
                    }

                    var scale = 1.0;
                    var appear = 1.0;
                    if (age < 0.55)
                    {
                        var t = age / 0.55 - 1;
                        scale = 1 + 2.70158 * t * t * t + 1.70158 * t * t;
                        appear = Math.Min(1, age / 0.3);
                        animating = true;
                        if (scale < 0.02)
                            continue;
                    }

                    var fog = SmoothStep(GallerySession.FogStart, GallerySession.Far, depth);
                    fog = 1 - (1 - fog) * appear;
                    var alpha = Math.Clamp((depth - GallerySession.Near) /
                                           (GallerySession.NearFade - GallerySession.Near), 0, 1);

                    // With a photo framed, clear what is in front of it and dim what is behind.
                    if (selected is not null || _focus > 0)
                    {
                        if (!ReferenceEquals(tile, selected))
                        {
                            if (depth < selectedDepth - 1 && selected is not null)
                                alpha *= 1 - _focus;
                            else
                                fog = Math.Max(fog, 0.66 * _focus);
                        }
                        else
                        {
                            fog = 0;
                        }
                    }

                    if (fog > 0.985 || alpha < 0.02)
                        continue;

                    var tw = tile.Width * scale;
                    var th = tile.Height * scale;

                    // The tile is a plane parallel to the world XY plane. Its local (u, v) maps
                    // to camera space as origin + u*a + v*b, which projects to a 3x3 homography.
                    double ax = r11, ay = r21, az = r31;
                    double bx = 0, by = r22, bz = r32;
                    var ox = camX - tw / 2 * ax - th / 2 * bx;
                    var oy = camY - tw / 2 * ay - th / 2 * by;
                    var oz = depth - tw / 2 * az - th / 2 * bz;
                    if (oz < 8)
                        continue;

                    var inv = 1 / oz;
                    var m11 = (f * ax + cx * az) * inv;
                    var m12 = (f * ay + cy * az) * inv;
                    var m13 = az * inv;
                    var m21 = (f * bx + cx * bz) * inv;
                    var m22 = (f * by + cy * bz) * inv;
                    var m23 = bz * inv;
                    var m31 = (f * ox + cx * oz) * inv;
                    var m32 = (f * oy + cy * oz) * inv;

                    // Corners: (0,0) (w,0) (w,h) (0,h).
                    var x0 = m31;
                    var y0 = m32;
                    var wq = tw * m13 + 1;
                    var x1 = (tw * m11 + m31) / wq;
                    var y1 = (tw * m12 + m32) / wq;
                    wq = tw * m13 + th * m23 + 1;
                    var x2 = (tw * m11 + th * m21 + m31) / wq;
                    var y2 = (tw * m12 + th * m22 + m32) / wq;
                    wq = th * m23 + 1;
                    var x3 = (th * m21 + m31) / wq;
                    var y3 = (th * m22 + m32) / wq;

                    var minX = Math.Min(Math.Min(x0, x1), Math.Min(x2, x3));
                    var maxX = Math.Max(Math.Max(x0, x1), Math.Max(x2, x3));
                    var minY = Math.Min(Math.Min(y0, y1), Math.Min(y2, y3));
                    var maxY = Math.Max(Math.Max(y0, y1), Math.Max(y2, y3));
                    if (maxX < 0 || minX > w || maxY < 0 || minY > h)
                        continue;

                    var screenWidth = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));

                    Bitmap? bitmap = null;
                    var fade = 0.0;
                    if (screenWidth > 12 && fog < 0.94)
                    {
                        var isSelected = ReferenceEquals(tile, selected);
                        bitmap = _cache.Get(tile.Photo, isSelected ? -1 : depth, _frame, out var readyAt);
                        if (bitmap is not null)
                        {
                            fade = Math.Min(1, (now - readyAt) / 0.35);
                            if (fade < 1)
                                animating = true;
                        }

                        if (isSelected && _cache.GetLarge(tile.Photo) is { } large)
                        {
                            bitmap = large;
                            fade = 1;
                        }
                    }

                    if (_count == _items.Length)
                    {
                        Array.Resize(ref _items, _items.Length * 2);
                        Array.Resize(ref _keys, _keys.Length * 2);
                    }

                    _keys[_count] = -depth;
                    ref var item = ref _items[_count++];
                    item.Tile = tile;
                    item.Bitmap = bitmap;
                    item.Transform = new Matrix(m11, m12, m13, m21, m22, m23, m31, m32, 1);
                    item.Bounds = new Rect(minX, minY, maxX - minX, maxY - minY);
                    item.Width = tw;
                    item.Height = th;
                    item.Depth = depth;
                    item.ScreenWidth = screenWidth;
                    item.X0 = x0;
                    item.Y0 = y0;
                    item.X1 = x1;
                    item.Y1 = y1;
                    item.X2 = x2;
                    item.Y2 = y2;
                    item.X3 = x3;
                    item.Y3 = y3;
                    item.Fog = (float)fog;
                    item.Alpha = (float)alpha;
                    item.Fade = (float)fade;
                }

                if (_count > before)
                    _visibleChunks++;
            }
        }

        // Painter's algorithm: farthest first.
        Array.Sort(_keys, _items, 0, _count);

        if (animating)
            _animateUntil = now + 0.12;
    }

    private void BuildDust(Camera camera, double w, double h, double f,
        double r11, double r13, double r21, double r22, double r23, double r31, double r32, double r33)
    {
        // A box of motes that wraps around the camera, so the dust never runs out.
        const double trail = 0.045;
        var cx = w / 2;
        var cy = h / 2;
        var vx = camera.ActualVx * trail;
        var vy = camera.ActualVy * trail;
        var vz = camera.ActualVz * trail;

        for (var i = 0; i < DustCount; i++)
        {
            var rx = Wrap(_dustX[i] - camera.X, DustBoxX) - DustBoxX / 2;
            var ry = Wrap(_dustY[i] - camera.Y, DustBoxY) - DustBoxY / 2;
            var rz = Wrap(_dustZ[i] - camera.Z, DustBoxZ);

            var depth = r31 * rx + r32 * ry + r33 * rz;
            if (depth < 40)
                continue;

            var sx = cx + f * (r11 * rx + r13 * rz) / depth;
            var sy = cy + f * (r21 * rx + r22 * ry + r23 * rz) / depth;
            if (sx < -8 || sx > w + 8 || sy < -8 || sy > h + 8)
                continue;

            var visibility = (1 - SmoothStep(0.55, 1, rz / DustBoxZ)) * SmoothStep(40, 420, depth);
            var level = (int)(visibility * (DustLevels - 1) + 0.5);
            if (level <= 0)
                continue;

            ref var mote = ref _dust[_dustVisible++];
            mote.X0 = sx;
            mote.Y0 = sy;
            mote.Size = Math.Clamp(f * 2.4 / depth, 0.8, 2.6);
            mote.Level = level;
            mote.Streak = false;

            // Where the mote was a moment ago, relative to the camera: fast flight draws streaks.
            var px = rx + vx;
            var py = ry + vy;
            var pz = rz + vz;
            var previousDepth = r31 * px + r32 * py + r33 * pz;
            if (previousDepth > 20)
            {
                var x1 = cx + f * (r11 * px + r13 * pz) / previousDepth;
                var y1 = cy + f * (r21 * px + r22 * py + r23 * pz) / previousDepth;
                if ((x1 - sx) * (x1 - sx) + (y1 - sy) * (y1 - sy) > 2.5)
                {
                    mote.X1 = x1;
                    mote.Y1 = y1;
                    mote.Streak = true;
                }
            }
        }
    }

    private Tile? HitTest(Point point)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            ref var item = ref _items[i];
            if (item.Alpha < 0.5f || !item.Bounds.Contains(point))
                continue;

            if (InsideQuad(ref item, point.X, point.Y))
                return item.Tile;
        }

        return null;
    }

    private static bool InsideQuad(ref DrawItem item, double x, double y)
    {
        var a = Cross(item.X0, item.Y0, item.X1, item.Y1, x, y);
        var b = Cross(item.X1, item.Y1, item.X2, item.Y2, x, y);
        var c = Cross(item.X2, item.Y2, item.X3, item.Y3, x, y);
        var d = Cross(item.X3, item.Y3, item.X0, item.Y0, x, y);
        return (a >= 0 && b >= 0 && c >= 0 && d >= 0) || (a <= 0 && b <= 0 && c <= 0 && d <= 0);
    }

    private static double Cross(double ax, double ay, double bx, double by, double px, double py) =>
        (bx - ax) * (py - ay) - (by - ay) * (px - ax);

    private double DepthOf(Tile tile)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_items[i].Tile, tile))
                return _items[i].Depth;
        }

        return DefaultGrabDepth;
    }

    private void UpdateHover(GallerySession session)
    {
        var hit = _pointerInside && _pointers.Count == 0 ? HitTest(_pointerPos) : null;
        if (ReferenceEquals(hit, _hover))
            return;

        _hover = hit;
        session.SetHover(hit);
        Cursor = hit is not null ? s_handCursor : Cursor.Default;
    }

    // ------------------------------------------------------------------ painting

    public override void Render(DrawingContext context)
    {
        PaintScene(context, new Rect(Bounds.Size), simple: false);
    }

    /// <summary>
    /// Paints the current frame. <paramref name="simple"/> skips dust, outlines and rounded
    /// corners: it is what the frosted overlays blur, so the detail would be lost anyway.
    /// </summary>
    internal void PaintScene(DrawingContext context, Rect region, bool simple)
    {
        PaintBackdrop(context, Bounds.Size);

        if (!simple)
        {
            for (var i = 0; i < _dustVisible; i++)
            {
                ref var mote = ref _dust[i];
                if (mote.Streak)
                {
                    context.DrawLine(s_dustPens[mote.Level], new Point(mote.X0, mote.Y0), new Point(mote.X1, mote.Y1));
                }
                else
                {
                    var half = mote.Size / 2;
                    context.FillRectangle(s_dustBrushes[mote.Level],
                        new Rect(mote.X0 - half, mote.Y0 - half, mote.Size, mote.Size));
                }
            }
        }

        var selected = _session?.Selected;
        for (var i = 0; i < _count; i++)
        {
            ref var item = ref _items[i];
            if (!item.Bounds.Intersects(region))
                continue;
            if (simple && item.Alpha < 0.5f)
                continue;

            PaintTile(context, ref item, simple, selected);
        }
    }

    private void PaintBackdrop(DrawingContext context, Size size)
    {
        context.FillRectangle(s_backdropBrush, new Rect(size));

        var extent = Math.Max(size.Width, size.Height);
        context.FillRectangle(_glowBrush,
            new Rect(size.Width * 0.56 - extent * 0.7, size.Height * 0.4 - extent * 0.55, extent * 1.4, extent * 1.1));
        context.FillRectangle(s_coolGlow,
            new Rect(-extent * 0.4, size.Height - extent * 0.5, extent * 0.95, extent * 0.95));
    }

    private void PaintTile(DrawingContext context, ref DrawItem item, bool simple, Tile? selected)
    {
        var rect = new Rect(0, 0, item.Width, item.Height);
        var radius = Math.Min(item.Width, item.Height) * 0.04;
        var isSelected = ReferenceEquals(item.Tile, selected);
        var isHovered = ReferenceEquals(item.Tile, _hover);

        using var transform = context.PushTransform(item.Transform);

        var translucent = !simple && item.Alpha < 0.995f;
        var opacity = translucent ? context.PushOpacity(item.Alpha) : default;

        // Rounding the corners costs a clip per tile, so distant tiles go without.
        var rounded = !simple && item.ScreenWidth > 56;
        var clip = rounded ? context.PushClip(new RoundedRect(rect, new CornerRadius(radius))) : default;

        var bitmap = item.Bitmap;
        if (bitmap is null || item.Fade < 1)
            context.FillRectangle(PlaceholderFor(item.Tile.Photo), rect);

        if (bitmap is not null)
        {
            if (item.Fade < 1 && !simple)
            {
                using (context.PushOpacity(item.Fade))
                    context.DrawImage(bitmap, rect);
            }
            else
            {
                context.DrawImage(bitmap, rect);
            }
        }

        // Distance fog: a veil of the backdrop colour is far cheaper than a real opacity layer.
        if (item.Fog > 0.012f)
            context.FillRectangle(s_fog[(int)(item.Fog * (FogLevels - 1) + 0.5f)], rect);

        if (isHovered && !isSelected && !simple)
            context.FillRectangle(s_hoverVeil, rect);

        if (rounded)
            clip.Dispose();

        if (!simple && (isHovered || isSelected) && item.ScreenWidth > 1)
        {
            var thickness = (isSelected ? 2.2 : 1.6) * item.Width / item.ScreenWidth;
            var pen = new ImmutablePen(isSelected ? s_selectStroke : s_hoverStroke, thickness);
            context.DrawRectangle(null, pen, new RoundedRect(rect, new CornerRadius(radius)));
        }

        if (translucent)
            opacity.Dispose();
    }

    private IImmutableBrush PlaceholderFor(Photo photo)
    {
        if (_placeholders.TryGetValue(photo.Id, out var brush))
            return brush;

        // Until the photo arrives, show a gradient of its own two dominant colours.
        brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(ToColor(photo.Palette[0]), 0),
                new GradientStop(ToColor(photo.Palette[1]), 1),
            },
        }.ToImmutable();
        _placeholders.Add(photo.Id, brush);
        return brush;
    }

    // ------------------------------------------------------------------ pointer input

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var session = _session;
        if (session is null)
            return;

        var point = e.GetCurrentPoint(this);
        if (e.Pointer.Type == PointerType.Mouse && !point.Properties.IsLeftButtonPressed)
            return;

        Focus();
        e.Pointer.Capture(this);
        _pointers[e.Pointer.Id] = point.Position;
        var now = _clock.Elapsed.TotalSeconds;

        if (_pointers.Count == 1)
        {
            _pressPos = point.Position;
            _pressTime = now;
            _dragging = false;
            _lastMovePos = point.Position;
            _lastMoveTime = now;
            _dragVx = _dragVy = _pinchVz = 0;

            // Dragging a photo keeps that photo under the pointer, whatever its depth.
            var grabbed = HitTest(point.Position);
            _grabDepth = grabbed is not null ? Math.Clamp(DepthOf(grabbed), 380, 3400) : DefaultGrabDepth;

            // A press catches a scene that is still coasting.
            if (!session.Camera.IsGliding)
            {
                session.Camera.Vx = 0;
                session.Camera.Vy = 0;
            }
        }
        else if (_pointers.Count == 2)
        {
            BeginUserMotion(session);
            _dragging = true;
            MeasurePinch(out _pinchDistance, out _pinchCentre);
        }

        _dirty = true;
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var session = _session;
        if (session is null)
            return;

        var position = e.GetPosition(this);
        var now = _clock.Elapsed.TotalSeconds;
        var camera = session.Camera;
        var focal = session.Viewport.Focal;

        if (!_pointers.ContainsKey(e.Pointer.Id))
        {
            // Hovering: track the pointer for highlights and a slight look-around.
            if (e.Pointer.Type != PointerType.Touch)
            {
                _pointerPos = position;
                _pointerInside = true;
                var bounds = Bounds;
                if (bounds.Width > 0 && bounds.Height > 0)
                {
                    camera.ParallaxX = Math.Clamp(position.X / bounds.Width * 2 - 1, -1, 1);
                    camera.ParallaxY = Math.Clamp(position.Y / bounds.Height * 2 - 1, -1, 1);
                }

                _dirty = true;
            }

            return;
        }

        if (_pointers.Count == 1)
        {
            if (!_dragging)
            {
                var fromPress = position - _pressPos;
                if (fromPress.X * fromPress.X + fromPress.Y * fromPress.Y < DragThreshold * DragThreshold)
                    return;

                _dragging = true;
                BeginUserMotion(session);
                _lastMovePos = position;
                _lastMoveTime = now;
            }

            var scale = _grabDepth / focal;
            var moveX = -(position.X - _lastMovePos.X) * scale;
            var moveY = -(position.Y - _lastMovePos.Y) * scale;
            camera.X += moveX;
            camera.Y += moveY;

            var elapsed = now - _lastMoveTime;
            if (elapsed > 0.0005)
            {
                _dragVx += (moveX / elapsed - _dragVx) * 0.55;
                _dragVy += (moveY / elapsed - _dragVy) * 0.55;
            }

            _lastMovePos = position;
            _lastMoveTime = now;
            _pointers[e.Pointer.Id] = position;
        }
        else
        {
            // Two fingers: spreading them flies forward, moving them together pans.
            _pointers[e.Pointer.Id] = position;
            MeasurePinch(out var distance, out var centre);
            if (_pinchDistance > 4 && distance > 4)
            {
                var travel = Math.Log(distance / _pinchDistance) * 1700;
                camera.Z += travel;
                var elapsed = now - _lastMoveTime;
                if (elapsed > 0.0005)
                    _pinchVz += (travel / elapsed - _pinchVz) * 0.5;
            }

            var scale = DefaultGrabDepth / focal;
            camera.X -= (centre.X - _pinchCentre.X) * scale;
            camera.Y -= (centre.Y - _pinchCentre.Y) * scale;
            _pinchDistance = distance;
            _pinchCentre = centre;
            _lastMoveTime = now;
        }

        _dirty = true;
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var session = _session;
        if (session is null || !_pointers.Remove(e.Pointer.Id))
            return;

        e.Pointer.Capture(null);
        var now = _clock.Elapsed.TotalSeconds;
        var camera = session.Camera;

        if (_pointers.Count == 0)
        {
            camera.IsDragging = false;
            if (_dragging)
            {
                // Let go while moving: the scene keeps the finger's speed and coasts to a stop.
                if (now - _lastMoveTime < 0.09)
                    camera.Push(_dragVx, _dragVy, _pinchVz);
            }
            else if (now - _pressTime < 0.8)
            {
                session.Select(HitTest(e.GetPosition(this)));
            }

            _dragging = false;
        }
        else
        {
            // Back to one finger: carry on panning from where it is now.
            foreach (var remaining in _pointers.Values)
                _lastMovePos = remaining;
            _lastMoveTime = now;
            _dragVx = _dragVy = _pinchVz = 0;
            _grabDepth = DefaultGrabDepth;
        }

        _dirty = true;
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_pointers.Remove(e.Pointer.Id) && _pointers.Count == 0)
        {
            _dragging = false;
            if (_session is not null)
                _session.Camera.IsDragging = false;
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointerInside = false;
        if (_session is not null)
        {
            _session.Camera.ParallaxX = 0;
            _session.Camera.ParallaxY = 0;
        }

        _dirty = true;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var session = _session;
        if (session is null)
            return;

        var view = session.Viewport;
        var camera = session.Camera;
        var position = e.GetPosition(this);
        camera.CancelGlide();

        // Scroll flies forward and back, steering towards whatever the pointer is over.
        var thrust = e.Delta.Y * WheelImpulse;
        var steerX = (position.X - view.Width / 2) / view.Focal;
        var steerY = (position.Y - view.Height / 2) / view.Focal;
        camera.Push(thrust * steerX - e.Delta.X * WheelImpulse * 0.6, thrust * steerY, thrust);

        _dirty = true;
        e.Handled = true;
    }

    private void OnTouchPadMagnify(object? sender, PointerDeltaEventArgs e)
    {
        var session = _session;
        if (session is null)
            return;

        session.Camera.CancelGlide();
        session.Camera.Push(0, 0, e.Delta.X * 2600);
        _dirty = true;
        e.Handled = true;
    }

    private static void BeginUserMotion(GallerySession session)
    {
        session.Camera.CancelGlide();
        session.Camera.IsDragging = true;
        session.Camera.Vx = 0;
        session.Camera.Vy = 0;
    }

    private void MeasurePinch(out double distance, out Point centre)
    {
        Point first = default, second = default;
        var index = 0;
        foreach (var point in _pointers.Values)
        {
            if (index == 0) first = point;
            else if (index == 1) second = point;
            index++;
        }

        var delta = second - first;
        distance = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
        centre = new Point((first.X + second.X) / 2, (first.Y + second.Y) / 2);
    }

    // ------------------------------------------------------------------ keyboard input

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var session = _session;
        if (session is null || e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            return;

        switch (e.Key)
        {
            case Key.Left when session.Selected is not null:
                session.SelectAdjacent(-1);
                break;
            case Key.Right when session.Selected is not null:
                session.SelectAdjacent(1);
                break;
            case Key.Escape:
                session.Select(null);
                break;
            case Key.Home or Key.R:
                session.ResetView();
                break;
            default:
                if (!SetKey(e.Key, true))
                    return;
                break;
        }

        _dirty = true;
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (SetKey(e.Key, false))
            e.Handled = true;
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _keyLeft = _keyRight = _keyUp = _keyDown = _keyForward = _keyBack = false;
    }

    private bool SetKey(Key key, bool down)
    {
        switch (key)
        {
            case Key.Left or Key.A:
                _keyLeft = down;
                return true;
            case Key.Right or Key.D:
                _keyRight = down;
                return true;
            case Key.Up:
                _keyUp = down;
                return true;
            case Key.Down:
                _keyDown = down;
                return true;
            case Key.W or Key.PageUp or Key.Add or Key.OemPlus:
                _keyForward = down;
                return true;
            case Key.S or Key.PageDown or Key.Subtract or Key.OemMinus:
                _keyBack = down;
                return true;
            default:
                return false;
        }
    }

    // ------------------------------------------------------------------ helpers

    private static double Wrap(double value, double size) => value - Math.Floor(value / size) * size;

    private static double SmoothStep(double from, double to, double value)
    {
        var t = Math.Clamp((value - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static Color ToColor(uint rgb) =>
        Color.FromRgb((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));

    private static IImmutableBrush[] BuildVeils(int levels, Color color, int maxAlpha)
    {
        var brushes = new IImmutableBrush[levels];
        for (var i = 0; i < levels; i++)
        {
            var alpha = (byte)Math.Round(maxAlpha * i / (double)(levels - 1));
            brushes[i] = new ImmutableSolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        }

        return brushes;
    }

    private static IPen[] BuildPens(IImmutableBrush[] brushes, double thickness)
    {
        var pens = new IPen[brushes.Length];
        for (var i = 0; i < pens.Length; i++)
            pens[i] = new ImmutablePen(brushes[i], thickness);
        return pens;
    }

    private static IImmutableBrush MakeGlow(Color color, byte alpha) =>
        new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb(alpha, color.R, color.G, color.B), 0),
                new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1),
            },
        }.ToImmutable();
}
