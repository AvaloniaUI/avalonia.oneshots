using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using AtcSimulator.Simulation;
using AtcSimulator.ViewModels;

namespace AtcSimulator.Controls;

/// <summary>
/// The en-route radar picture. Everything is drawn in one <see cref="Render"/> pass: cached world-space
/// geometry goes through the view transform, while symbols and text are placed in screen space.
/// </summary>
public sealed class RadarControl : MapControlBase
{
    private static readonly Color Land = Color.Parse("#1D2622");
    private static readonly Color Sea = Color.Parse("#1A252C");
    private static readonly Color WxLight = Color.Parse("#4C8A93");
    private static readonly Color WxMid = Color.Parse("#5B8FBF");
    private static readonly Color WxHeavy = Color.Parse("#8A8FD2");
    private static readonly Color WxCore = Color.Parse("#D6D2F2");

    private sealed class LabelState
    {
        public Vector Offset, Target;
        public int Cand;
        public bool Manual, OnScreen;
        public Size Size;
        public Rect Rect;
        public Point Screen;
        public string L1 = "", L2 = "", L3 = "";
        public int Key = int.MinValue, Trend, TrendCol = -1, Lines = 1;
        public double Seen;
    }

    private sealed class RangeLine
    {
        public int IdA = -1, IdB = -1;
        public Vec2 A, B;
    }

    private struct Particle
    {
        public Vec2 Pos;
        public double Age, Life;
    }

    public MainViewModel? Vm { get; set; }

    private readonly World _world = World.Instance;
    private StreamGeometry? _land, _lakes, _rivers, _airways, _links, _sectors, _zones;
    private readonly Dictionary<Sector, StreamGeometry> _sectorGeo = new();
    private readonly List<Track> _tracks = new();
    private readonly Dictionary<int, int> _trackIndex = new();
    private readonly Dictionary<int, LabelState> _labels = new();
    private readonly List<int> _order = new();
    private readonly List<Rect> _placed = new();
    private readonly List<RangeLine> _measures = new();
    private RangeLine? _pending;
    private readonly Particle[] _particles = new Particle[130];
    private readonly Random _prng = new(5);
    private readonly List<Vec2> _scratch = new(40);

    private double _layoutTimer, _charW, _lineH, _selAt;
    private int _hoverId = -1, _dragLabelId = -1, _lastSelected = -1;
    private Vector _dragGrab;

    public RadarControl()
    {
        HomeX = 0;
        HomeY = -6;
        HomeSpan = 430;
        MinScale = 0.55;
        MaxScale = 90;
        Cursor = CrossCursor;
    }

    public bool HasMeasures => _measures.Count > 0 || _pending != null;

    public void ClearMeasures()
    {
        _measures.Clear();
        _pending = null;
    }

    public void ResetLabels()
    {
        foreach (var l in _labels.Values) l.Manual = false;
    }

    // ───────────────────────────── per-frame update ─────────────────────────────

    public override void Advance(double dt)
    {
        base.Advance(dt);
        var vm = Vm;
        if (vm == null || W <= 0) return;

        vm.FillTracks(_tracks);
        _trackIndex.Clear();
        for (var i = 0; i < _tracks.Count; i++) _trackIndex[_tracks[i].Id] = i;

        if (vm.SelectedId != _lastSelected)
        {
            _lastSelected = vm.SelectedId;
            _selAt = Wall;
        }

        if (_charW <= 0)
        {
            var probe = Text("0000000000", Mono, 11, Ivory);
            _charW = probe.Width / 10;
            _lineH = Math.Ceiling(probe.Height) - 1;
        }

        UpdateLabelText(vm);
        _layoutTimer -= dt;
        if (_layoutTimer <= 0)
        {
            _layoutTimer = 0.18;
            LayoutLabels(vm);
        }
        var k = Math.Min(1, dt * 9);
        foreach (var l in _labels.Values)
            if (!l.Manual) l.Offset += (l.Target - l.Offset) * k;

        if (vm.ShowWind) UpdateParticles(vm, dt);
    }

    private void UpdateLabelText(MainViewModel vm)
    {
        var density = vm.LabelDensity;
        var time = vm.DisplayTime;
        foreach (var t in _tracks)
        {
            if (!_labels.TryGetValue(t.Id, out var st))
            {
                st = new LabelState { Offset = new Vector(34, -26), Target = new Vector(34, -26) };
                _labels[t.Id] = st;
            }
            st.Seen = Wall;
            var fl = (int)Math.Round(t.Alt / 100.0);
            var gs = (int)Math.Round(t.Gs / 10.0);
            var trend = t.Vs > 300 ? 1 : t.Vs < -300 ? -1 : 0;
            var cfl = t.Live ? (int)Math.Round(t.Info.ClearedAlt(time) / 100.0) : fl;
            var key = HashCode.Combine(fl, gs, trend, cfl, density);
            if (key == st.Key) continue;
            st.Key = key;
            st.Trend = trend;
            var f = t.Info;
            st.L1 = density == 2 ? $"{f.Callsign} {f.Type.Wake}" : f.Callsign;
            var afl = Geo.Fl(t.Alt);
            if (density == 0) { st.L2 = ""; st.L3 = ""; st.Lines = 1; st.TrendCol = -1; }
            else if (density == 1)
            {
                st.L2 = $"{afl}   {gs:00}";
                st.L3 = "";
                st.Lines = 2;
                st.TrendCol = afl.Length + 1;
            }
            else
            {
                st.L2 = trend != 0 && Math.Abs(cfl - fl) > 2 ? $"{afl}   {Geo.Fl(cfl * 100)} {gs:00}" : $"{afl}   {gs:00}";
                st.L3 = $"{f.Type.Code} {f.ArrCode}";
                st.Lines = 3;
                st.TrendCol = afl.Length + 1;
            }
            var chars = Math.Max(st.L1.Length, Math.Max(st.L2.Length, st.L3.Length));
            st.Size = new Size(chars * _charW + 7, st.Lines * _lineH + 4);
        }

        if (_labels.Count > _tracks.Count + 40)
        {
            _order.Clear();
            foreach (var kv in _labels)
                if (Wall - kv.Value.Seen > 5) _order.Add(kv.Key);
            foreach (var id in _order) _labels.Remove(id);
        }
    }

    private static Vector Candidate(int i, Size size)
    {
        // Eight compass positions around the target, pushed out far enough to clear the symbol.
        var a = i switch { 0 => 45, 1 => 0, 2 => 315, 3 => 90, 4 => 270, 5 => 135, 6 => 225, _ => 180 } * Math.PI / 180;
        return new Vector(Math.Cos(a) * (size.Width / 2 + 17), -Math.Sin(a) * (size.Height / 2 + 17));
    }

    private static Rect RectFor(Point p, Vector off, Size s) =>
        new(p.X + off.X - s.Width / 2, p.Y + off.Y - s.Height / 2, s.Width, s.Height);

    /// <summary>
    /// Greedy data-block placement. Each label scores its eight candidate positions against blocks
    /// already placed and against other targets; a penalty for moving keeps the picture from jittering.
    /// </summary>
    private void LayoutLabels(MainViewModel vm)
    {
        _placed.Clear();
        _order.Clear();
        for (var i = 0; i < _tracks.Count; i++)
        {
            var t = _tracks[i];
            var st = _labels[t.Id];
            st.Screen = ToScreen(t.Pos);
            st.OnScreen = st.Screen.X > -40 && st.Screen.Y > -40 && st.Screen.X < W + 40 && st.Screen.Y < H + 40;
            if (st.OnScreen) _order.Add(i);
        }
        _order.Sort((a, b) =>
        {
            int Rank(int i)
            {
                var t = _tracks[i];
                if (_labels[t.Id].Manual) return 0;
                if (t.Id == vm.SelectedId) return 1;
                if (t.Alert != AlertLevel.None) return 2;
                return 3;
            }
            var c = Rank(a).CompareTo(Rank(b));
            return c != 0 ? c : _tracks[a].Id.CompareTo(_tracks[b].Id);
        });

        foreach (var i in _order)
        {
            var t = _tracks[i];
            var st = _labels[t.Id];
            if (st.Manual || t.Id == _dragLabelId)
            {
                _placed.Add(RectFor(st.Screen, st.Offset, st.Size));
                continue;
            }
            var best = st.Cand;
            var bestCost = double.MaxValue;
            var head = Vec2.FromBearing(t.Hdg);
            for (var c = 0; c < 8; c++)
            {
                var off = Candidate(c, st.Size);
                var r = RectFor(st.Screen, off, st.Size);
                double cost = c == st.Cand ? 0 : 320 + c * 12;
                foreach (var o in _placed)
                {
                    var ix = Math.Min(r.Right, o.Right) - Math.Max(r.X, o.X);
                    var iy = Math.Min(r.Bottom, o.Bottom) - Math.Max(r.Y, o.Y);
                    if (ix > 0 && iy > 0) cost += ix * iy * 1.2 + 200;
                }
                foreach (var j in _order)
                {
                    if (j == i) continue;
                    var p = _labels[_tracks[j].Id].Screen;
                    if (p.X > r.X - 7 && p.X < r.Right + 7 && p.Y > r.Y - 7 && p.Y < r.Bottom + 7) cost += 450;
                }
                // Keep the block off the track vector.
                var len = Math.Sqrt(off.X * off.X + off.Y * off.Y);
                if ((off.X * head.X - off.Y * head.Y) / len > 0.82) cost += 140;
                if (r.X < 4 || r.Y < 4 || r.Right > W - 4 || r.Bottom > H - 4) cost += 260;
                if (cost < bestCost) { bestCost = cost; best = c; }
            }
            st.Cand = best;
            st.Target = Candidate(best, st.Size);
            _placed.Add(RectFor(st.Screen, st.Target, st.Size));
        }
    }

    private void UpdateParticles(MainViewModel vm, double dt)
    {
        var wx = vm.Engine.Weather;
        var t = vm.WeatherTime;
        var tl = ToWorld(new Point(0, 0));
        var br = ToWorld(new Point(W, H));
        for (var i = 0; i < _particles.Length; i++)
        {
            ref var p = ref _particles[i];
            p.Age += dt;
            if (p.Life <= 0 || p.Age > p.Life || p.Pos.X < tl.X - 20 || p.Pos.X > br.X + 20 || p.Pos.Y > tl.Y + 20 || p.Pos.Y < br.Y - 20)
            {
                p.Pos = new Vec2(tl.X + _prng.NextDouble() * (br.X - tl.X), br.Y + _prng.NextDouble() * (tl.Y - br.Y));
                p.Life = 3 + _prng.NextDouble() * 4;
                p.Age = p.Life <= 0 ? 0 : _prng.NextDouble() * 0.5;
                continue;
            }
            // Wind streaks drift faster than real time so the flow reads at a glance.
            p.Pos += wx.WindAt(p.Pos, t) * (dt * 0.11 * Math.Min(3, 2.2 / Math.Max(0.6, Scale)));
        }
    }

    // ───────────────────────────── input ─────────────────────────────

    private int HitTrack(Point p, bool labelsOnly = false)
    {
        var best = -1;
        var bestD = 12.0 * 12.0;
        foreach (var t in _tracks)
        {
            if (!_labels.TryGetValue(t.Id, out var st) || !st.OnScreen) continue;
            if (st.Rect.Contains(p)) return t.Id;
            if (labelsOnly) continue;
            var dx = st.Screen.X - p.X;
            var dy = st.Screen.Y - p.Y;
            var d = dx * dx + dy * dy;
            if (d < bestD) { bestD = d; best = t.Id; }
        }
        return best;
    }

    protected override bool BeginInteraction(Point p, PointerPressedEventArgs e)
    {
        var vm = Vm;
        if (vm == null || vm.Tool != RadarTool.Select) return false;
        var id = HitTrack(p, true);
        if (id < 0) return false;
        var st = _labels[id];
        if (e.ClickCount >= 2)
        {
            st.Manual = false;
            return true;
        }
        _dragLabelId = id;
        _dragGrab = new Vector(p.X - (st.Screen.X + st.Offset.X), p.Y - (st.Screen.Y + st.Offset.Y));
        return true;
    }

    protected override void ContinueInteraction(Point p)
    {
        if (_dragLabelId < 0 || !_labels.TryGetValue(_dragLabelId, out var st)) return;
        st.Manual = true;
        st.Offset = st.Target = new Vector(p.X - _dragGrab.X - st.Screen.X, p.Y - _dragGrab.Y - st.Screen.Y);
        Cursor = MoveCursor;
    }

    protected override void EndInteraction(Point p, bool moved) => _dragLabelId = -1;

    protected override void OnClick(Point p)
    {
        var vm = Vm;
        if (vm == null) return;
        var id = HitTrack(p);
        switch (vm.Tool)
        {
            case RadarTool.Select:
                vm.SelectFlight(id);
                break;
            case RadarTool.Measure:
            {
                var w = ToWorld(p);
                if (_pending == null) _pending = new RangeLine { IdA = id, A = w, B = w };
                else
                {
                    _pending.IdB = id;
                    _pending.B = w;
                    _measures.Add(_pending);
                    if (_measures.Count > 6) _measures.RemoveAt(0);
                    _pending = null;
                }
                break;
            }
            case RadarTool.Sector:
                vm.Inspect(ToWorld(p));
                break;
        }
    }

    protected override void OnHover(Point p)
    {
        _hoverId = HitTrack(p);
        Cursor = _hoverId >= 0 && Vm?.Tool == RadarTool.Select ? HandCursor : CrossCursor;
    }

    // ───────────────────────────── rendering ─────────────────────────────

    private void EnsureGeometry()
    {
        if (_land != null) return;
        _land = new StreamGeometry();
        using (var c = _land.Open())
            foreach (var poly in _world.Land) AddFigure(c, poly, true);
        _lakes = new StreamGeometry();
        using (var c = _lakes.Open())
            foreach (var poly in _world.Lakes) AddFigure(c, poly, true);
        _rivers = new StreamGeometry();
        using (var c = _rivers.Open())
            foreach (var r in _world.Rivers) AddFigure(c, r, false);

        _airways = new StreamGeometry();
        _links = new StreamGeometry();
        using (var ca = _airways.Open())
        using (var cl = _links.Open())
        {
            foreach (var (a, b) in _world.Links)
            {
                var target = a.Kind == FixKind.Airport || b.Kind == FixKind.Airport ? cl : ca;
                target.BeginFigure(new Point(a.Pos.X, a.Pos.Y), false);
                target.LineTo(new Point(b.Pos.X, b.Pos.Y));
                target.EndFigure(false);
            }
        }

        _sectors = new StreamGeometry();
        using (var c = _sectors.Open())
            foreach (var s in _world.Sectors) AddFigure(c, s.Poly, true);
        foreach (var s in _world.Sectors) _sectorGeo[s] = Poly(s.Poly, true);
        _zones = new StreamGeometry();
        using (var c = _zones.Open())
            foreach (var z in _world.Zones) AddFigure(c, z.Poly, true);
    }

    public override void Render(DrawingContext ctx)
    {
        var vm = Vm;
        var bounds = new Rect(0, 0, W, H);
        ctx.FillRectangle(B(vm is { ShowCoast: true } ? Sea : Land), bounds);
        if (vm == null || W < 4 || H < 4) return;
        EnsureGeometry();

        var bright = vm.Brightness;
        var wxTime = vm.WeatherTime;

        using (ctx.PushTransform(WorldMatrix))
        {
            if (vm.ShowCoast) ctx.DrawGeometry(B(Land), WP(GeoBlue, 0.62 * bright, 1), _land!);
            if (vm.ShowWater)
            {
                ctx.DrawGeometry(B(Sea), WP(GeoBlue, 0.5 * bright, 0.8), _lakes!);
                ctx.DrawGeometry(null, WP(GeoBlue, 0.5 * bright, 0.9), _rivers!);
            }
            if (vm.ShowSectors) ctx.DrawGeometry(null, WP(Slate, 0.42 * bright, 1, DashLong), _sectors!);
            if (vm.ShowZones) ctx.DrawGeometry(B(GeoBlue, 0.04 * bright), WP(GeoBlue, 0.55 * bright, 1), _zones!);
            if (vm.ShowAirways)
            {
                ctx.DrawGeometry(null, WP(Slate, 0.3 * bright, 0.8), _airways!);
                ctx.DrawGeometry(null, WP(Slate, 0.2 * bright, 0.8, DashFine), _links!);
            }
            if (vm.InspectedSector is { } isec && _sectorGeo.TryGetValue(isec, out var sg))
                ctx.DrawGeometry(B(Ivory, 0.05), WP(Ivory, 0.75, 1.4), sg);
            if (vm.InspectedZone is { } iz)
                ctx.DrawGeometry(B(GeoBlue, 0.1), WP(Ivory, 0.75, 1.4), Poly(iz.Poly, true));
            DrawWeatherBands(ctx, vm, wxTime);
        }

        if (vm.ShowGrid) DrawGraticule(ctx, bright);
        if (vm.ShowRings) DrawRings(ctx, vm, bright);
        if (vm.ShowCompass) DrawCompass(ctx, bright);
        DrawAirspaceLabels(ctx, vm, bright);
        if (vm.ShowFixes) DrawFixes(ctx, bright);
        if (vm.ShowAirports) DrawAirports(ctx, vm, bright);
        DrawWeatherMarks(ctx, vm, wxTime);
        DrawSweep(ctx);
        DrawTraffic(ctx, vm);
        DrawTools(ctx, vm);
        DrawFurniture(ctx, vm);
    }

    private void DrawWeatherBands(DrawingContext ctx, MainViewModel vm, double t)
    {
        var op = vm.WxOpacity;
        if (op < 0.02 || (!vm.ShowPrecip && !vm.ShowStorms)) return;
        var wx = vm.Engine.Weather;
        foreach (var c in wx.Cells)
        {
            var inten = wx.CellIntensity(c, t);
            if (inten < 0.1) continue;
            var cp = wx.CellPos(c, t);
            var sp = ToScreen(cp);
            var rpx = c.Radius * 1.5 * Scale;
            if (sp.X < -rpx || sp.Y < -rpx || sp.X > W + rpx || sp.Y > H + rpx) continue;

            void Band(double scale, Color color, double alpha)
            {
                _scratch.Clear();
                for (var i = 0; i < 34; i++)
                {
                    var th = i * 2 * Math.PI / 34;
                    var r = wx.CellRadius(c, th, t, Wall) * scale * (0.72 + 0.28 * inten);
                    _scratch.Add(new Vec2(cp.X + Math.Cos(th) * r, cp.Y + Math.Sin(th) * r));
                }
                ctx.DrawGeometry(B(color, alpha * op), WP(color, Math.Min(1, alpha * op * 2.4), 0.8), Poly(_scratch, true));
            }

            if (vm.ShowPrecip)
            {
                Band(1.0, WxLight, 0.24);
                if (inten > 0.42) Band(0.68, WxMid, 0.28);
                if (inten > 0.64) Band(0.42, WxHeavy, 0.32);
            }
            if (vm.ShowStorms && c.Storm && inten > 0.55) Band(0.24, WxCore, 0.42);
        }
    }

    private void DrawWeatherMarks(DrawingContext ctx, MainViewModel vm, double t)
    {
        var op = vm.WxOpacity;
        var wx = vm.Engine.Weather;
        if (vm.ShowStorms && op > 0.05)
        {
            foreach (var c in wx.Cells)
            {
                if (!c.Storm || wx.CellIntensity(c, t) < 0.55) continue;
                var p = ToScreen(wx.CellPos(c, t));
                if (p.X < -60 || p.Y < -60 || p.X > W + 60 || p.Y > H + 60) continue;
                DrawTextAt(ctx, $"CB {c.TopFl}", Mono, 9.5, WxCore, new Point(p.X + 9, p.Y - 5), Math.Min(1, op * 1.5));
                // A brief flicker stands in for lightning.
                if ((int)(Wall * 4 + c.S1 * 7) % 9 == 0)
                {
                    var pen = P(Ivory, 0.85, 1.1);
                    ctx.DrawLine(pen, new Point(p.X - 3, p.Y - 7), new Point(p.X + 2, p.Y - 1));
                    ctx.DrawLine(pen, new Point(p.X + 2, p.Y - 1), new Point(p.X - 2, p.Y + 1));
                    ctx.DrawLine(pen, new Point(p.X - 2, p.Y + 1), new Point(p.X + 3, p.Y + 8));
                }
            }
        }
        if (vm.ShowWind && op > 0.05)
        {
            foreach (var p in _particles)
            {
                if (p.Life <= 0) continue;
                var w = wx.WindAt(p.Pos, t);
                var len = w.Length;
                if (len < 1) continue;
                var a = Math.Sin(Math.PI * Math.Min(1, p.Age / p.Life)) * Math.Min(1, op * 1.3) * 0.55;
                var s = ToScreen(p.Pos);
                var tail = Math.Min(26, 5 + len * 0.42);
                ctx.DrawLine(P(GeoBlue, a, 1), s, new Point(s.X - w.X / len * tail, s.Y + w.Y / len * tail));
            }
        }
    }

    private void DrawGraticule(DrawingContext ctx, double bright)
    {
        var step = Scale > 16 ? 1 / 6.0 : Scale > 5 ? 0.5 : 1.0;
        var pen = P(GeoBlue, 0.13 * bright, 1);
        var tl = ToWorld(new Point(0, 0));
        var br = ToWorld(new Point(W, H));
        var lat0 = Math.Floor(Geo.Lat(br.Y) / step) * step;
        for (var lat = lat0; lat <= Geo.Lat(tl.Y) + step; lat += step)
        {
            var y = ToScreen(new Vec2(0, (lat - Geo.OriginLat) * 60)).Y;
            if (y < 0 || y > H) continue;
            ctx.DrawLine(pen, new Point(0, y), new Point(W, y));
            DrawTextAt(ctx, Geo.FormatLat((lat - Geo.OriginLat) * 60, step < 1), Mono, 9, GeoBlue, new Point(W - 4, y - 1), 0.75 * bright, 1, 1);
        }
        var lon0 = Math.Floor(Geo.Lon(tl.X) / step) * step;
        for (var lon = lon0; lon <= Geo.Lon(br.X) + step; lon += step)
        {
            var x = ToScreen(new Vec2((lon - Geo.OriginLon) * Geo.NmPerDegLon, 0)).X;
            if (x < 0 || x > W) continue;
            ctx.DrawLine(pen, new Point(x, 0), new Point(x, H));
            DrawTextAt(ctx, Geo.FormatLon((lon - Geo.OriginLon) * Geo.NmPerDegLon, step < 1), Mono, 9, GeoBlue, new Point(x + 3, H - 22), 0.75 * bright, 0, 1);
        }
    }

    private void DrawRings(DrawingContext ctx, MainViewModel vm, double bright)
    {
        var c = ToScreen(new Vec2(0, 0));
        var unit = vm.UseKm ? 1 / 1.852 : 1.0;
        var spacing = vm.RingSpacing * unit;
        var pen = P(Mint, 0.13 * bright, 1);
        var n = 0;
        for (var r = spacing; r <= 300.5; r += spacing)
        {
            n++;
            ctx.DrawEllipse(null, pen, c, r * Scale, r * Scale);
            if (spacing * Scale < 26 && n % 2 == 1) continue;
            var lp = ToScreen(Vec2.FromBearing(45, r));
            DrawTextAt(ctx, $"{n * vm.RingSpacing}", Mono, 9, Mint, new Point(lp.X + 3, lp.Y - 11), 0.5 * bright);
        }
        var cross = P(Mint, 0.4 * bright, 1);
        ctx.DrawLine(cross, new Point(c.X - 5, c.Y), new Point(c.X + 5, c.Y));
        ctx.DrawLine(cross, new Point(c.X, c.Y - 5), new Point(c.X, c.Y + 5));
    }

    private void DrawCompass(DrawingContext ctx, double bright)
    {
        const double r = 150;
        var pen = P(Mint, 0.3 * bright, 1);
        for (var d = 0; d < 360; d += 5)
        {
            var len = d % 30 == 0 ? 9 : d % 10 == 0 ? 6 : 3;
            var a = ToScreen(Vec2.FromBearing(d, r));
            var b = ToScreen(Vec2.FromBearing(d, r + len / Scale));
            if ((a.X < -20 && b.X < -20) || (a.Y < -20 && b.Y < -20) || (a.X > W + 20 && b.X > W + 20) || (a.Y > H + 20 && b.Y > H + 20)) continue;
            ctx.DrawLine(pen, a, b);
            if (d % 30 == 0)
            {
                var t = ToScreen(Vec2.FromBearing(d, r + 20 / Scale));
                DrawTextAt(ctx, $"{(d == 0 ? 360 : d):000}", Mono, 9.5, Mint, t, 0.6 * bright, 0.5, 0.5);
            }
        }
        ctx.DrawEllipse(null, P(Mint, 0.16 * bright, 1), ToScreen(new Vec2(0, 0)), r * Scale, r * Scale);
    }

    private void DrawAirspaceLabels(DrawingContext ctx, MainViewModel vm, double bright)
    {
        if (vm.ShowSectors)
        {
            foreach (var s in _world.Sectors)
            {
                var p = ToScreen(s.LabelPos);
                if (p.X < -80 || p.Y < -20 || p.X > W + 20 || p.Y > H + 20) continue;
                DrawTextAt(ctx, $"{s.Name} {s.Code}", Mono, 10, Slate, p, 0.62 * bright);
                DrawTextAt(ctx, $"FL{s.FloorFl}-{s.CeilFl} · {s.Count:00}/{s.Capacity}", Mono, 9, Slate, new Point(p.X, p.Y + 12), 0.45 * bright);
            }
        }
        if (vm.ShowZones)
        {
            foreach (var z in _world.Zones)
            {
                var top = z.Poly[0];
                foreach (var v in z.Poly)
                    if (v.Y > top.Y) top = v;
                var p = ToScreen(top);
                DrawTextAt(ctx, z.Name, Mono, 9, GeoBlue, new Point(p.X, p.Y - 3), 0.8 * bright, 0.5, 1);
            }
            var pen = P(GeoBlue, 0.42 * bright, 1, DashFine);
            foreach (var a in _world.Airports)
                ctx.DrawEllipse(null, pen, ToScreen(a.Pos), 7 * Scale, 7 * Scale);
        }
    }

    private void DrawFixes(DrawingContext ctx, double bright)
    {
        var pen = P(Slate, 0.75 * bright, 1);
        var names = Scale > 0.95;
        foreach (var f in _world.Fixes)
        {
            if (f.Kind == FixKind.Airport) continue;
            var p = ToScreen(f.Pos);
            if (p.X < -30 || p.Y < -30 || p.X > W + 30 || p.Y > H + 30) continue;
            if (f.Kind == FixKind.Boundary)
            {
                ctx.DrawRectangle(null, pen, new Rect(p.X - 3, p.Y - 3, 6, 6));
                ctx.DrawLine(pen, new Point(p.X - 6, p.Y), new Point(p.X + 6, p.Y));
            }
            else
            {
                ctx.DrawLine(pen, new Point(p.X, p.Y - 4), new Point(p.X + 3.5, p.Y + 2.5));
                ctx.DrawLine(pen, new Point(p.X + 3.5, p.Y + 2.5), new Point(p.X - 3.5, p.Y + 2.5));
                ctx.DrawLine(pen, new Point(p.X - 3.5, p.Y + 2.5), new Point(p.X, p.Y - 4));
            }
            if (names) DrawTextAt(ctx, f.Name, Mono, 9, Slate, new Point(p.X + 6, p.Y + 2), 0.72 * bright);
        }
        if (Scale > 3.2)
        {
            foreach (var aw in _world.Airways)
            {
                var a = aw.Fixes[aw.Fixes.Length / 2 - (aw.Fixes.Length > 2 ? 1 : 0)];
                var b = aw.Fixes[Math.Min(aw.Fixes.Length - 1, aw.Fixes.Length / 2)];
                var p = ToScreen((a.Pos + b.Pos) * 0.5);
                if (p.X < 0 || p.Y < 0 || p.X > W || p.Y > H) continue;
                DrawTextAt(ctx, aw.Name, Mono, 8.5, Slate, p, 0.5 * bright, 0.5, 0.5);
            }
        }
    }

    private void DrawAirports(DrawingContext ctx, MainViewModel vm, double bright)
    {
        var wind = vm.Engine.Weather.WindFrom;
        foreach (var a in _world.Airports)
        {
            var p = ToScreen(a.Pos);
            if (p.X < -120 || p.Y < -120 || p.X > W + 120 || p.Y > H + 120) continue;
            var rwyPen = P(Ivory, 0.8 * bright, Math.Max(1.4, Math.Min(4, Scale * 0.05)));
            if (Scale > 2.4)
            {
                var (hdg, _) = a.LandingRunway(wind);
                var far = ToScreen(a.Pos + Vec2.FromBearing(hdg + 180, 13));
                ctx.DrawLine(P(Ivory, 0.3 * bright, 1, Dash), p, far);
                for (var d = 2; d <= 12; d += 2)
                {
                    var tp = ToScreen(a.Pos + Vec2.FromBearing(hdg + 180, d));
                    var n = Vec2.FromBearing(hdg + 90, 3);
                    ctx.DrawLine(P(Ivory, 0.3 * bright, 1), new Point(tp.X - n.X, tp.Y + n.Y), new Point(tp.X + n.X, tp.Y - n.Y));
                }
            }
            foreach (var r in a.Runways)
            {
                var half = Vec2.FromBearing(r.HeadingDeg, Math.Max(r.LengthNm / 2, 4.5 / Scale));
                var c = a.Pos + r.Offset;
                ctx.DrawLine(rwyPen, ToScreen(c - half), ToScreen(c + half));
                if (Scale > 22)
                {
                    DrawTextAt(ctx, r.Low, Mono, 9, Ivory, ToScreen(c - half * 1.12), 0.7 * bright, 0.5, 0.5);
                    DrawTextAt(ctx, r.High, Mono, 9, Ivory, ToScreen(c + half * 1.12), 0.7 * bright, 0.5, 0.5);
                }
            }
            if (Scale <= 9) ctx.DrawEllipse(null, P(Ivory, 0.55 * bright, 1), p, 6, 6);
            DrawTextAt(ctx, a.Code, MonoMedium, 10, Ivory, new Point(p.X + 9, p.Y + 5), 0.85 * bright);
            if (Scale > 3.4) DrawTextAt(ctx, a.Name.ToUpperInvariant(), Cond, 11, Ivory, new Point(p.X + 9, p.Y + 17), 0.5 * bright);
        }
    }

    private void DrawSweep(DrawingContext ctx)
    {
        var c = ToScreen(new Vec2(0, 0));
        var ang = Wall * 60 % 360;
        for (var i = 0; i < 12; i++)
        {
            var e = ToScreen(Vec2.FromBearing(ang - i * 1.1, 310));
            ctx.DrawLine(P(Mint, 0.085 * (1 - i / 12.0), 1.5), c, e);
        }
    }

    private double AlongRoute(Track t)
    {
        var f = t.Info;
        if (t.Live) return f.Flown;
        var best = double.MaxValue;
        double along = 0;
        for (var i = 1; i < f.Route.Count; i++)
        {
            var a = f.Route[i - 1].Pos;
            var d = f.Route[i].Pos - a;
            var len2 = Vec2.Dot(d, d);
            var u = len2 <= 0 ? 0 : Geo.Clamp(Vec2.Dot(t.Pos - a, d) / len2, 0, 1);
            var dist = Vec2.Dist(t.Pos, a + d * u);
            if (dist < best) { best = dist; along = f.CumDist[i - 1] + Math.Sqrt(len2) * u; }
        }
        return along;
    }

    private void DrawRoute(DrawingContext ctx, Track t, Color color, double alpha, bool detailed)
    {
        var f = t.Info;
        if (f.Route.Count < 2) return;
        var along = AlongRoute(t);
        var leg = 1;
        while (leg < f.Route.Count - 1 && f.CumDist[leg] <= along) leg++;
        var here = ToScreen(t.Pos);

        if (detailed)
        {
            var past = P(color, alpha * 0.3, 1, DashFine);
            var prev = ToScreen(f.Route[0].Pos);
            for (var i = 1; i < leg; i++)
            {
                var n = ToScreen(f.Route[i].Pos);
                ctx.DrawLine(past, prev, n);
                prev = n;
            }
            ctx.DrawLine(past, prev, here);
        }
        var pen = P(color, alpha, detailed ? 1.3 : 1, Dash);
        var last = here;
        for (var i = leg; i < f.Route.Count; i++)
        {
            var n = ToScreen(f.Route[i].Pos);
            ctx.DrawLine(pen, last, n);
            last = n;
            if (!detailed) continue;
            var rp = f.Route[i];
            var mark = P(color, alpha, 1);
            ctx.DrawLine(mark, new Point(n.X - 4, n.Y), new Point(n.X, n.Y - 4));
            ctx.DrawLine(mark, new Point(n.X, n.Y - 4), new Point(n.X + 4, n.Y));
            ctx.DrawLine(mark, new Point(n.X + 4, n.Y), new Point(n.X, n.Y + 4));
            ctx.DrawLine(mark, new Point(n.X, n.Y + 4), new Point(n.X - 4, n.Y));
            if (rp.IsFix || i == f.Route.Count - 1)
                DrawTextAt(ctx, rp.Name, MonoMedium, 9.5, color, new Point(n.X + 7, n.Y - 13), alpha);
        }
    }

    private void DrawTraffic(DrawingContext ctx, MainViewModel vm)
    {
        var sel = vm.SelectedId;
        var sweep = Wall * 60 % 360;

        // Routes first so that targets sit on top of them.
        foreach (var t in _tracks)
        {
            if (t.Id == sel) continue;
            if (vm.IsPinned(t.Id)) DrawRoute(ctx, t, GeoBlue, 0.7, false);
            else if (vm.ShowAllRoutes) DrawRoute(ctx, t, Slate, 0.28, false);
        }
        if (sel >= 0 && _trackIndex.TryGetValue(sel, out var si)) DrawRoute(ctx, _tracks[si], Ivory, 0.85, true);

        if (!vm.IsPlayback)
        {
            foreach (var c in vm.Engine.Conflicts)
            {
                if (!_trackIndex.TryGetValue(c.A, out var ia) || !_trackIndex.TryGetValue(c.B, out var ib)) continue;
                var col = c.Level == AlertLevel.Red ? Red : Amber;
                var pa = ToScreen(_tracks[ia].Pos);
                var pb = ToScreen(_tracks[ib].Pos);
                ctx.DrawLine(P(col, 0.85, 1.2, DashFine), pa, pb);
                var txt = c.Level == AlertLevel.Red ? $"{c.Lateral:0.0}NM {c.Vertical:0}FT" : $"CONF {c.TimeToGo:0}S";
                DrawTextAt(ctx, txt, MonoMedium, 9.5, col, new Point((pa.X + pb.X) / 2, (pa.Y + pb.Y) / 2 - 6), 1, 0.5, 1);
            }
        }

        var trailLen = vm.TrailLength;
        foreach (var t in _tracks)
        {
            if (!_labels.TryGetValue(t.Id, out var st)) continue;
            var p = ToScreen(t.Pos);
            st.Screen = p;
            st.OnScreen = p.X > -40 && p.Y > -40 && p.X < W + 40 && p.Y < H + 40;
            if (!st.OnScreen) continue;

            var selected = t.Id == sel;
            var color = t.Alert == AlertLevel.Red ? Red : t.Alert == AlertLevel.Amber ? Amber : Mint;

            // History: a dot per recorded position; the selected target also gets its full track line.
            var n = selected ? 24 : trailLen;
            var prev = p;
            for (var i = 0; i < n; i++)
            {
                if (!vm.TrailPoint(t, i, out var wp)) break;
                var tp = ToScreen(wp);
                if (selected) ctx.DrawLine(P(Mint, 0.5 * (1 - i / 26.0), 1), prev, tp);
                prev = tp;
                if (i >= trailLen && !selected) break;
                var fade = 1 - i / (double)Math.Max(n, 1);
                var r = selected ? 1.7 : 1.1 + 0.5 * fade;
                ctx.FillRectangle(B(Mint, (selected ? 0.85 : 0.6) * (0.25 + 0.75 * fade)), new Rect(tp.X - r, tp.Y - r, r * 2, r * 2));
            }

            if (vm.ShowVectors && vm.VectorMinutes > 0)
            {
                var end = ToScreen(t.Pos + Vec2.FromBearing(t.Hdg, t.Gs / 60.0 * vm.VectorMinutes));
                ctx.DrawLine(P(color, 0.8, 1), p, end);
            }

            // Afterglow as the sweep passes the target.
            var behind = Geo.Norm360(sweep - Geo.Bearing(new Vec2(0, 0), t.Pos));
            var glow = Math.Max(0, 1 - behind / 110.0);
            var pen = P(color, 0.72 + 0.28 * glow, 1.3);
            ctx.DrawRectangle(null, pen, new Rect(p.X - 3.5, p.Y - 3.5, 7, 7));
            ctx.FillRectangle(B(color), new Rect(p.X - 1, p.Y - 1, 2, 2));
            if (glow > 0.02) ctx.DrawRectangle(null, P(color, 0.3 * glow, 1), new Rect(p.X - 5.5 - 3 * (1 - glow), p.Y - 5.5 - 3 * (1 - glow), 11 + 6 * (1 - glow), 11 + 6 * (1 - glow)));

            if (t.Alert != AlertLevel.None)
            {
                var pulse = 0.5 + 0.5 * Math.Sin(Wall * (t.Alert == AlertLevel.Red ? 9 : 5));
                ctx.DrawEllipse(null, P(color, 0.45 + 0.5 * pulse, 1.4), p, 10 + pulse * 2, 10 + pulse * 2);
            }
            if (vm.IsPinned(t.Id))
                ctx.DrawLine(P(GeoBlue, 1, 1.6), new Point(p.X - 6, p.Y + 7), new Point(p.X + 6, p.Y + 7));

            if (selected)
            {
                // Brackets close in on the target when it is picked, then breathe slowly.
                var e = Math.Min(1, (Wall - _selAt) / 0.28);
                var half = 7.5 + (1 - e * e * (3 - 2 * e)) * 12 + Math.Sin(Wall * 2.2) * 0.8;
                var bp = P(Ivory, 0.95, 1.3);
                const double arm = 4;
                foreach (var (sx, sy) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                {
                    var cx = p.X + sx * half;
                    var cy = p.Y + sy * half;
                    ctx.DrawLine(bp, new Point(cx, cy), new Point(cx - sx * arm, cy));
                    ctx.DrawLine(bp, new Point(cx, cy), new Point(cx, cy - sy * arm));
                }
            }

            DrawLabel(ctx, t, st, p, color, selected);
        }
    }

    private void DrawLabel(DrawingContext ctx, Track t, LabelState st, Point p, Color color, bool selected)
    {
        var rect = RectFor(p, st.Offset, st.Size);
        st.Rect = rect;
        var hot = selected || t.Id == _hoverId || t.Id == _dragLabelId;
        var alert = t.Alert != AlertLevel.None;

        // Leader from the symbol to the nearest point of the block.
        var nx = Geo.Clamp(p.X, rect.X, rect.Right);
        var ny = Geo.Clamp(p.Y, rect.Y, rect.Bottom);
        var dx = nx - p.X;
        var dy = ny - p.Y;
        var len = Math.Sqrt(dx * dx + dy * dy);
        if (len > 6)
            ctx.DrawLine(P(alert ? color : Mint, st.Manual ? 0.75 : 0.45, 1), new Point(p.X + dx / len * 5, p.Y + dy / len * 5), new Point(nx, ny));
        if (st.Manual) ctx.FillRectangle(B(Mint, 0.8), new Rect(nx - 1.5, ny - 1.5, 3, 3));

        ctx.FillRectangle(B(Land, hot ? 0.92 : 0.55), rect);
        if (hot || alert) ctx.DrawRectangle(null, P(alert ? color : Ivory, selected ? 0.9 : 0.55, 1), rect);

        var text = alert ? color : Ivory;
        var a = hot || alert ? 1.0 : 0.86;
        var x = rect.X + 3.5;
        var y = rect.Y + 1.5;
        ctx.DrawText(Text(st.L1, MonoMedium, 11, text, a), new Point(x, y));
        if (st.Lines >= 2)
        {
            ctx.DrawText(Text(st.L2, Mono, 11, text, a * 0.92), new Point(x, y + _lineH));
            if (st.TrendCol >= 0 && st.Trend != 0)
            {
                var ax = x + (st.TrendCol + 0.5) * _charW;
                var ay = y + _lineH + _lineH / 2 + 0.5;
                var pen = P(text, a, 1.2);
                var s = st.Trend;
                ctx.DrawLine(pen, new Point(ax, ay + 4 * s), new Point(ax, ay - 4 * s));
                ctx.DrawLine(pen, new Point(ax, ay - 4 * s), new Point(ax - 3, ay - 1 * s));
                ctx.DrawLine(pen, new Point(ax, ay - 4 * s), new Point(ax + 3, ay - 1 * s));
            }
        }
        if (st.Lines >= 3) ctx.DrawText(Text(st.L3, Mono, 11, text, a * 0.78), new Point(x, y + _lineH * 2));
    }

    private Vec2 Anchor(int id, Vec2 fallback) =>
        id >= 0 && _trackIndex.TryGetValue(id, out var i) ? _tracks[i].Pos : fallback;

    private void DrawMeasure(DrawingContext ctx, MainViewModel vm, Vec2 a, Vec2 b, double alpha)
    {
        var pa = ToScreen(a);
        var pb = ToScreen(b);
        var pen = P(Ivory, alpha, 1.1);
        ctx.DrawLine(pen, pa, pb);
        ctx.DrawEllipse(null, pen, pa, 3, 3);
        ctx.DrawEllipse(null, pen, pb, 3, 3);
        var d = Vec2.Dist(a, b);
        var dist = vm.UseKm ? $"{d * 1.852:0.0} KM" : $"{d:0.0} NM";
        var txt = $"{Geo.Bearing(a, b):000}° {dist}";
        var mid = new Point((pa.X + pb.X) / 2, (pa.Y + pb.Y) / 2);
        var ft = Text(txt, MonoMedium, 10, Ivory, alpha);
        var r = new Rect(mid.X - ft.Width / 2 - 3, mid.Y - ft.Height - 3, ft.Width + 6, ft.Height + 2);
        ctx.FillRectangle(B(Land, 0.85), r);
        ctx.DrawText(ft, new Point(r.X + 3, r.Y + 1));
    }

    private void DrawTools(DrawingContext ctx, MainViewModel vm)
    {
        for (var i = 0; i < _measures.Count; i++)
        {
            var m = _measures[i];
            m.A = Anchor(m.IdA, m.A);
            m.B = Anchor(m.IdB, m.B);
            DrawMeasure(ctx, vm, m.A, m.B, 0.9);
        }
        if (_pending != null && vm.Tool == RadarTool.Measure)
        {
            _pending.A = Anchor(_pending.IdA, _pending.A);
            var end = _hoverId >= 0 ? Anchor(_hoverId, _pending.A) : ToWorld(CursorPoint);
            DrawMeasure(ctx, vm, _pending.A, end, 0.65);
        }

        if (vm.ShowProjected)
        {
            foreach (var t in _tracks)
            {
                var all = vm.SelectedId < 0 && !vm.HasPins;
                if (!all && t.Id != vm.SelectedId && !vm.IsPinned(t.Id)) continue;
                var along = AlongRoute(t);
                foreach (var min in new[] { 2, 5, 10 })
                {
                    var d = along + t.Gs / 60.0 * min;
                    if (d > t.Info.RouteLength) break;
                    var p = ToScreen(t.Info.PointAt(d));
                    if (p.X < 0 || p.Y < 0 || p.X > W || p.Y > H) continue;
                    ctx.DrawEllipse(null, P(Mint, 0.7, 1), p, 3.5, 3.5);
                    if (!all || min == 5) DrawTextAt(ctx, $"+{min}", Mono, 9, Mint, new Point(p.X + 6, p.Y - 6), 0.75);
                }
            }
        }
    }

    private void DrawFurniture(DrawingContext ctx, MainViewModel vm)
    {
        // A thin status strip along the bottom edge carries the scale, the standing notice and the cursor read-out.
        const double band = 20;
        var top = H - band;
        ctx.FillRectangle(B(Land, 0.86), new Rect(0, top, W, band));
        ctx.DrawLine(P(Slate, 0.4, 1), new Point(0, top + 0.5), new Point(W, top + 0.5));

        var unit = vm.UseKm ? 1 / 1.852 : 1.0;
        var unitName = vm.UseKm ? "KM" : "NM";
        double[] nice = { 0.5, 1, 2, 5, 10, 20, 50, 100, 200 };
        var len = nice[0];
        foreach (var n in nice)
            if (n * unit * Scale <= 110) len = n;
        var px = len * unit * Scale;
        const double x0 = 10;
        var y0 = top + 13.5;
        var pen = P(Ivory, 0.85, 1);
        ctx.DrawLine(pen, new Point(x0, y0), new Point(x0 + px, y0));
        ctx.DrawLine(pen, new Point(x0, y0 - 5), new Point(x0, y0));
        ctx.DrawLine(pen, new Point(x0 + px / 2, y0 - 3), new Point(x0 + px / 2, y0));
        ctx.DrawLine(pen, new Point(x0 + px, y0 - 5), new Point(x0 + px, y0));
        var scaleText = Text($"{len:0.#} {unitName}", Mono, 9.5, Ivory, 0.9);
        ctx.DrawText(scaleText, new Point(x0 + px + 6, top + 4));
        var left = x0 + px + 6 + scaleText.Width + 12;
        if (W > 560)
        {
            var range = Text($"RANGE {W / Scale / 2 / unit:0} {unitName}", Mono, 9.5, Ivory, 0.6);
            ctx.DrawText(range, new Point(left, top + 4));
            left += range.Width + 12;
        }

        var right = W - 8;
        if (CursorInside)
        {
            var c = CursorPoint;
            var hp = P(Ivory, 0.3, 1);
            ctx.DrawLine(hp, new Point(c.X - 26, c.Y), new Point(c.X - 9, c.Y));
            ctx.DrawLine(hp, new Point(c.X + 9, c.Y), new Point(c.X + 26, c.Y));
            ctx.DrawLine(hp, new Point(c.X, c.Y - 26), new Point(c.X, c.Y - 9));
            ctx.DrawLine(hp, new Point(c.X, c.Y + 9), new Point(c.X, c.Y + 26));
            var w = ToWorld(c);
            var rng = w.Length * (vm.UseKm ? 1.852 : 1);
            var ft = Text($"{Geo.FormatLat(w.Y)} {Geo.FormatLon(w.X)}  VAL {Geo.Bearing(new Vec2(0, 0), w):000}°/{rng:0.0} {unitName}", Mono, 9.5, Ivory, 0.92);
            if (ft.Width + left + 12 < W)
            {
                ctx.DrawText(ft, new Point(right - ft.Width, top + 4));
                right -= ft.Width + 12;
            }
        }

        foreach (var note in new[] { "ILLUSTRATIVE SIMULATION · FICTIONAL AIRSPACE · NOT FOR OPERATIONAL USE", "SIMULATION · NOT FOR OPERATIONAL USE", "SIMULATION" })
        {
            var ft = Text(note, Mono, 9, Ivory, 0.55);
            if (ft.Width > right - left) continue;
            ctx.DrawText(ft, new Point(Math.Round((left + right - ft.Width) / 2), top + 4.5));
            break;
        }

        // North marker.
        var np = new Point(W - 18, top - 34);
        ctx.DrawLine(pen, new Point(np.X, np.Y + 9), new Point(np.X, np.Y - 9));
        ctx.DrawLine(pen, new Point(np.X, np.Y - 9), new Point(np.X - 4, np.Y - 3));
        ctx.DrawLine(pen, new Point(np.X, np.Y - 9), new Point(np.X + 4, np.Y - 3));
        DrawTextAt(ctx, "N", Mono, 9.5, Ivory, new Point(np.X, np.Y - 11), 0.85, 0.5, 1);

        if (vm.IsPlayback || Math.Abs(vm.WxOffsetMin) > 0.5)
        {
            var banner = vm.IsPlayback ? $"REPLAY {SimEngine.Hms(vm.Engine.ClockAt(vm.DisplayTime))}" : "";
            if (Math.Abs(vm.WxOffsetMin) > 0.5)
                banner += (banner.Length > 0 ? "  ·  " : "") + $"WX {(vm.WxOffsetMin > 0 ? "PROJECTED +" : "HISTORICAL ")}{vm.WxOffsetMin:0} MIN";
            var ft = Text(banner, MonoMedium, 11, Ivory);
            var r = new Rect(Math.Round(W / 2 - ft.Width / 2 - 8), top - 44, ft.Width + 16, 19);
            ctx.FillRectangle(B(Land, 0.92), r);
            ctx.DrawRectangle(null, P(Ivory, 0.6, 1), r);
            ctx.DrawText(ft, new Point(r.X + 8, r.Y + 2));
        }
    }
}
