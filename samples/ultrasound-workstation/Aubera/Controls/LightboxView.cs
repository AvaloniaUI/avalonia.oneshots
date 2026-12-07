using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Aubera.Sim;
using Aubera.ViewModels;

namespace Aubera.Controls;

/// <summary>
/// Review workspace styled as an illuminated lightbox: a contact sheet of stored imagery,
/// an inspector with magnification and annotation editing, side-by-side comparison and an exam summary.
/// </summary>
public sealed class LightboxView : Surface
{
    static readonly IBrush Frame = Skin.Linear(0xFF2E1A37, 0xFF1A0E20);
    static readonly IBrush Light = Skin.Radial(0xFFFFFBF2, 0xFFE4DAC8, 0.5, 0.42, 0.85);
    static readonly BoxShadows LightGlow = new(new BoxShadow { Blur = 26, Color = Skin.C(0x55FFF3DC) });
    static readonly BoxShadows FilmShadow = new(new BoxShadow { Blur = 9, OffsetY = 3, Color = Skin.C(0x66000000) });
    static readonly BoxShadows PaperShadow = new(new BoxShadow { Blur = 16, OffsetY = 4, Color = Skin.C(0x44000000) });
    static readonly string[] TabNames = { "SHEET", "INSPECT", "COMPARE", "SUMMARY" };
    static readonly (string Id, string Label)[] Tools =
    {
        ("select", "SELECT"), ("dist", "DIST"), ("ellipse", "ELLIPSE"), ("trace", "TRACE"), ("angle", "ANGLE"), ("text", "TEXT"), ("delete", "DELETE"),
    };
    const uint Film = 0xFF0A060D;

    int _tab, _sel = -1, _a = -1, _b = -1;
    double _tile = 0.38, _scroll, _scrollMax, _sumScroll, _sumMax;
    double _zoom = 1;
    Vector _pan;
    string _tool = "select";
    Measure? _selM;
    readonly MeasureEditor _editor = new();
    PaneGeom _ig;
    Rect _zoomTrack, _tileTrack, _clipTrack;
    bool _play;
    double _playAcc;

    static string Time(DateTime t) => t.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    Capture? Sel(MainViewModel vm) => _sel >= 0 && _sel < vm.Exam.Items.Count ? vm.Exam.Items[_sel] : null;

    void Fix(MainViewModel vm)
    {
        int n = vm.Exam.Items.Count;
        if (_sel >= n) _sel = n - 1;
        if (_sel < 0 && n > 0 && _tab != 0) _sel = n - 1;
        if (_a >= n || _a < 0) _a = n > 0 ? Math.Clamp(_sel, 0, n - 1) : -1;
        if (_b >= n || _b < 0) _b = n > 1 ? (_a + 1) % n : _a;
    }

    /// <summary>Advances sequence playback in the inspector.</summary>
    public void Advance(double dt)
    {
        if (Vm is not { } vm || !_play || _tab != 1 || Sel(vm) is not { IsClip: true } c) return;
        _playAcc += dt * 30;
        int adv = (int)_playAcc;
        if (adv <= 0) return;
        _playAcc -= adv;
        c.Index = (c.Index + adv) % c.Frames.Length;
        c.Render();
        InvalidateVisual();
    }

    protected override void Paint(DrawingContext ctx, Rect b, MainViewModel vm)
    {
        Fix(vm);
        var items = vm.Exam.Items;
        ctx.FillRectangle(Frame, b);
        bool narrow = b.Width < 600;

        // header: tabs and return to scanning
        double h1 = 44;
        double backW = narrow ? 64 : 124;
        var back = new Rect(b.Right - 8 - backW, b.Y + 5, backW, h1 - 9);
        Ui.Key(ctx, back, narrow ? "SCAN" : "BACK TO SCAN", false, IsDown("back"), "left", 10, true, null, false);
        AddZone(back, "back");
        double tx = b.X + 8;
        if (b.Width >= 860)
        {
            Skin.Draw(ctx, "REVIEW", Font.SansBold, 13, Skin.Warm, new Point(tx + 6, b.Y + h1 / 2), 0, 0.5);
            Skin.Draw(ctx, vm.Exam.Subject + " · " + vm.Exam.Id + " · " + items.Count + " stored", Font.Sans, 11, Skin.WarmFaint, new Point(tx + 70, b.Y + h1 / 2 + 0.5), 0, 0.5);
            tx += 300;
        }
        double tabW = Math.Min(104, (back.X - 8 - tx) / 4);
        for (int i = 0; i < 4; i++)
        {
            var r = new Rect(tx + i * tabW, b.Y + 5, tabW, h1 - 9);
            Ui.Key(ctx, r, TabNames[i], _tab == i, IsDown("tab", i), null, narrow ? 9 : 10);
            AddZone(r, "tab", i);
        }

        double h2 = _tab == 1 && narrow ? 88 : 48;
        var bar = new Rect(b.X + 8, b.Y + h1, b.Width - 16, h2);
        var panel = new Rect(b.X + 8, b.Y + h1 + h2 + 2, b.Width - 16, Math.Max(20, b.Height - h1 - h2 - 10));
        ctx.DrawRectangle(Light, null, panel, 6, 6, LightGlow);
        AddZone(panel, "bg");

        if (items.Count == 0)
        {
            Skin.Draw(ctx, "No stored imagery yet", Font.SansBold, 15, Skin.Ink, new Point(panel.Center.X, panel.Center.Y - 12), 0.5, 1);
            Skin.Draw(ctx, "Use STORE or CLIP on the console while scanning.", Font.Sans, 12, Skin.InkDim, new Point(panel.Center.X, panel.Center.Y - 6), 0.5, 0);
            return;
        }
        switch (_tab)
        {
            case 0: PaintSheet(ctx, bar, panel, vm); break;
            case 1: PaintInspect(ctx, bar, panel, vm, narrow); break;
            case 2: PaintCompare(ctx, bar, panel, vm); break;
            default: PaintSummary(ctx, bar, panel, vm); break;
        }
    }

    static string Caption(Capture c) => c.PresetName + " · " + c.ProbeModel + " · " + c.ModeName + " · " + Skin.F(c.F.Depth) + " cm";

    // ─────────────────────────────────────────────── contact sheet

    void PaintSheet(DrawingContext ctx, Rect bar, Rect panel, MainViewModel vm)
    {
        var items = vm.Exam.Items;
        var sel = Sel(vm);
        double slW = Math.Clamp(bar.Width * 0.24, 86, 210);
        _tileTrack = Ui.Slider(ctx, new Rect(bar.X + 4, bar.Y + 4, slW, bar.Height - 8), _tile, "TILE SIZE", "", IsDown("tile-size"));
        AddZone(_tileTrack, "tile-size");
        string[] labels = bar.Width < 560 ? new[] { "INSPECT", "A", "B", "SUMMARY", "DELETE" } : new[] { "INSPECT", "COMPARE A", "COMPARE B", "IN SUMMARY", "DELETE" };
        double kx = bar.X + slW + 14, kw = Math.Min(104, (bar.Right - kx) / 5);
        kx = bar.Right - kw * 5;
        for (int i = 0; i < 5; i++)
        {
            var r = new Rect(kx + i * kw, bar.Y + 4, kw, bar.Height - 8);
            bool lit = sel != null && (i == 1 ? _a == _sel : i == 2 ? _b == _sel : i == 3 && sel.Include);
            Ui.Key(ctx, r, labels[i], lit, IsDown("act", i), null, kw < 70 ? 8.5 : 9.5, sel != null, null, false);
            AddZone(r, "act", i);
        }

        using var clip = ctx.PushClip(new RoundedRect(panel, 6));
        double gap = 12;
        double want = 118 + (330 - 118) * _tile;
        int cols = Math.Max(1, (int)((panel.Width - gap) / (want + gap)));
        double tw = (panel.Width - gap - cols * gap) / cols;
        double imgH = Math.Round(tw * 0.8), th = imgH + 38;
        int rows = (items.Count + cols - 1) / cols;
        double total = rows * (th + gap) + gap;
        _scrollMax = Math.Max(0, total - panel.Height);
        _scroll = Math.Clamp(_scroll, 0, _scrollMax);
        for (int i = 0; i < items.Count; i++)
        {
            var c = items[i];
            var r = new Rect(panel.X + gap + (i % cols) * (tw + gap), panel.Y + gap + (i / cols) * (th + gap) - _scroll, tw, th);
            if (r.Bottom < panel.Y || r.Y > panel.Bottom) continue;
            ctx.DrawRectangle(Skin.Brush(Film), null, r, 5, 5, FilmShadow);
            var img = new Rect(r.X + 4, r.Y + 4, r.Width - 8, imgH - 4);
            PanePainter.Draw(ctx, img, c, new PaneOpts { Mini = true });
            double bx = img.X + 5;
            if (c.IsClip) bx += Badge(ctx, "SEQ " + c.Frames.Length, new Point(bx, img.Y + 5), Skin.Coral) + 4;
            if (c.Measures.Count > 0) Badge(ctx, c.Measures.Count + " M", new Point(bx, img.Y + 5), Skin.Caliper);
            double rx = img.Right - 5;
            if (_b == i) rx -= Badge(ctx, "B", new Point(rx - 16, img.Y + 5), Skin.Lav0) + 4;
            if (_a == i) Badge(ctx, "A", new Point(rx - 16, img.Y + 5), Skin.Lav0);
            Skin.Draw(ctx, "#" + c.Id.ToString("00") + "  " + Time(c.Time), Font.MonoMed, 10, Skin.ScreenText, new Point(r.X + 8, r.Y + imgH + 4));
            string cap = tw < 190 ? c.PresetName + " · " + c.ModeShort : Caption(c);
            Skin.Draw(ctx, cap, Font.Sans, 9.5, Skin.ScreenDim, new Point(r.X + 8, r.Y + imgH + 19));
            var inc = new Rect(r.Right - 26, r.Y + imgH + 9, 18, 18);
            ctx.DrawRectangle(c.Include ? Skin.Brush(Skin.Coral) : null, Skin.Pen(c.Include ? Skin.Coral : Skin.ScreenFaint, 1.2), inc, 4, 4);
            if (c.Include) Icons.Draw(ctx, "check", inc.Center, 12, 0xFF2A0D0A);
            if (i == _sel) ctx.DrawRectangle(null, Skin.Pen(Skin.Coral, 2), r.Inflate(2), 7, 7);
            var vis = r.Intersect(panel);
            AddZone(vis, "tile", i);
            AddZone(inc.Inflate(6).Intersect(panel), "inc", i);
        }
        if (_scrollMax > 0)
        {
            double bh = Math.Max(24, panel.Height * panel.Height / total), by = panel.Y + 3 + (panel.Height - 6 - bh) * (_scroll / _scrollMax);
            ctx.DrawRectangle(Skin.Brush(0x662A1731), null, new Rect(panel.Right - 6, by, 3, bh), 1.5, 1.5);
        }
    }

    static double Badge(DrawingContext ctx, string text, Point p, uint col)
    {
        double w = Skin.Measure(text, Font.MonoMed, 8.5) + 9;
        var r = new Rect(Math.Round(p.X), Math.Round(p.Y), w, 14);
        ctx.DrawRectangle(Skin.Brush(0xC0000000), Skin.Pen(Skin.WithAlpha(col, 0.7), 1), r, 3, 3);
        Skin.Draw(ctx, text, Font.MonoMed, 8.5, col, r.Center, 0.5, 0.5);
        return w;
    }

    // ─────────────────────────────────────────────── inspector

    void PaintInspect(DrawingContext ctx, Rect bar, Rect panel, MainViewModel vm, bool narrow)
    {
        if (Sel(vm) is not { } c) return;
        var rowA = narrow ? new Rect(bar.X, bar.Y, bar.Width, bar.Height / 2) : new Rect(bar.X, bar.Y, bar.Width * 0.42, bar.Height);
        var rowB = narrow ? new Rect(bar.X, bar.Y + bar.Height / 2, bar.Width, bar.Height / 2) : new Rect(rowA.Right + 8, bar.Y, bar.Width - rowA.Width - 8, bar.Height);

        double nw = Math.Min(44, rowA.Width * 0.12);
        var pr = new Rect(rowA.X, rowA.Y + 3, nw, rowA.Height - 6);
        var nx = new Rect(pr.Right, rowA.Y + 3, nw, rowA.Height - 6);
        Ui.Key(ctx, pr, "", false, IsDown("nav", -1), "left", led: false); AddZone(pr, "nav", -1);
        Ui.Key(ctx, nx, "", false, IsDown("nav", 1), "right", led: false); AddZone(nx, "nav", 1);
        double zx = nx.Right + 8, zr = rowA.Right - 4;
        if (c.IsClip)
        {
            var pl = new Rect(zr - nw, rowA.Y + 3, nw, rowA.Height - 6);
            Ui.Key(ctx, pl, "", _play, IsDown("play"), _play ? "pause" : "play", led: false); AddZone(pl, "play");
            zr = pl.X - 8;
        }
        _zoomTrack = Ui.Slider(ctx, new Rect(zx, rowA.Y + 4, Math.Max(40, zr - zx), rowA.Height - 8), (_zoom - 1) / 3, "MAGNIFY", Skin.F(_zoom, "0.0") + "×", IsDown("zoom"));
        AddZone(_zoomTrack, "zoom");

        double kw = rowB.Width / Tools.Length;
        for (int i = 0; i < Tools.Length; i++)
        {
            var r = new Rect(rowB.X + i * kw, rowB.Y + 3, kw, rowB.Height - 6);
            bool lit = i < 6 && _tool == Tools[i].Id;
            Ui.Key(ctx, r, kw >= 84 ? Tools[i].Label : "", lit, IsDown("tool", i), Tools[i].Id, 9, i < 6 || c.Measures.Count > 0, null, false);
            AddZone(r, "tool", i);
        }

        double metaH = 22, clipH = c.IsClip ? 26 : 0;
        var film = new Rect(panel.X + 10, panel.Y + 10, panel.Width - 20, Math.Max(40, panel.Height - 20 - metaH - clipH));
        ctx.DrawRectangle(Skin.Brush(Film), null, film, 5, 5, FilmShadow);
        var pane = film.Deflate(3);
        _ig = PanePainter.Draw(ctx, pane, c, new PaneOpts { Zoom = _zoom, Pan = _pan, Selected = _selM, Handles = true });
        AddZone(pane, "ipane");

        double y = film.Bottom + 4;
        if (c.IsClip)
        {
            _clipTrack = new Rect(film.X + 4, y + 6, film.Width - 96, 10);
            ctx.DrawRectangle(Skin.Brush(0xFF2A1731), null, _clipTrack, 5, 5);
            double f = c.Index / (double)(c.Frames.Length - 1), kx = _clipTrack.X + 7 + (_clipTrack.Width - 14) * f;
            ctx.DrawRectangle(Skin.Brush(Skin.Coral), null, new Rect(_clipTrack.X + 2, _clipTrack.Center.Y - 1, Math.Max(0, kx - _clipTrack.X - 2), 2), 1, 1);
            ctx.DrawRectangle(Ui.Cap, Skin.Pen(0xFF1D1023, 1), new Rect(kx - 7, _clipTrack.Y - 4, 14, 18), 4, 4);
            Skin.Draw(ctx, "FRAME " + (c.Index + 1) + "/" + c.Frames.Length, Font.MonoMed, 10, Skin.Ink, new Point(film.Right - 2, _clipTrack.Center.Y), 1, 0.5);
            AddZone(_clipTrack.Inflate(8), "clip-scrub");
            y += clipH;
        }
        string meta = "#" + c.Id.ToString("00") + " · " + Time(c.Time) + " · " + Caption(c) + (c.Measures.Count > 0 ? " · " + c.Measures.Count + " annotation" + (c.Measures.Count > 1 ? "s" : "") : "");
        double fs = 11;
        while (fs > 8.5 && Skin.Measure(meta, Font.Sans, fs) > film.Width - 4) fs -= 0.5;
        Skin.Draw(ctx, meta, Font.Sans, fs, Skin.Ink, new Point(film.X + 2, y + 3));
    }

    // ─────────────────────────────────────────────── comparison

    void PaintCompare(DrawingContext ctx, Rect bar, Rect panel, MainViewModel vm)
    {
        var items = vm.Exam.Items;
        double half = (bar.Width - 16) * 0.3;
        for (int side = 0; side < 2; side++)
        {
            double x = bar.X + side * (half + 8), nw = Math.Min(40, half * 0.3);
            int idx = side == 0 ? _a : _b;
            var l = new Rect(x, bar.Y + 4, nw, bar.Height - 8);
            var r = new Rect(x + half - nw, bar.Y + 4, nw, bar.Height - 8);
            Ui.Key(ctx, l, "", false, IsDown("cmp", side * 2), "left", led: false); AddZone(l, "cmp", side * 2);
            Ui.Key(ctx, r, "", false, IsDown("cmp", side * 2 + 1), "right", led: false); AddZone(r, "cmp", side * 2 + 1);
            Skin.Draw(ctx, side == 0 ? "A" : "B", Font.SansBold, 9, Skin.Coral, new Point(x + half / 2, bar.Y + 7), 0.5, 0);
            Skin.Draw(ctx, idx >= 0 ? "#" + items[idx].Id.ToString("00") : "--", Font.MonoMed, 12.5, Skin.Warm, new Point(x + half / 2, bar.Bottom - 8), 0.5, 1);
        }
        double zx = bar.X + 2 * half + 24;
        _zoomTrack = Ui.Slider(ctx, new Rect(zx, bar.Y + 4, bar.Right - zx - 4, bar.Height - 8), (_zoom - 1) / 3, "MAGNIFY", Skin.F(_zoom, "0.0") + "×", IsDown("zoom"));
        AddZone(_zoomTrack, "zoom");

        bool stack = panel.Width < panel.Height * 1.1;
        for (int side = 0; side < 2; side++)
        {
            int idx = side == 0 ? _a : _b;
            if (idx < 0) continue;
            var c = items[idx];
            Rect cell = stack
                ? new Rect(panel.X + 10, panel.Y + 8 + side * (panel.Height - 8) / 2, panel.Width - 20, (panel.Height - 8) / 2 - 8)
                : new Rect(panel.X + 10 + side * (panel.Width - 10) / 2, panel.Y + 8, (panel.Width - 10) / 2 - 10, panel.Height - 16);
            string head = (side == 0 ? "A" : "B") + "  ·  #" + c.Id.ToString("00") + " · " + Time(c.Time) + " · " + Caption(c);
            double fs = 10.5;
            while (fs > 8 && Skin.Measure(head, Font.SansBold, fs) > cell.Width - 4) fs -= 0.5;
            Skin.Draw(ctx, head, Font.SansBold, fs, Skin.Ink, new Point(cell.X + 2, cell.Y));
            var film = new Rect(cell.X, cell.Y + 17, cell.Width, Math.Max(20, cell.Height - 17));
            ctx.DrawRectangle(Skin.Brush(Film), null, film, 5, 5, FilmShadow);
            PanePainter.Draw(ctx, film.Deflate(3), c, new PaneOpts { Zoom = _zoom, Pan = _pan });
            AddZone(film, "cpane", side);
        }
    }

    // ─────────────────────────────────────────────── exam summary

    void PaintSummary(DrawingContext ctx, Rect bar, Rect panel, MainViewModel vm)
    {
        var items = vm.Exam.Items;
        int inc = 0;
        foreach (var c in items) if (c.Include) inc++;
        var all = new Rect(bar.Right - 200, bar.Y + 4, 100, bar.Height - 8);
        var none = new Rect(bar.Right - 100, bar.Y + 4, 100, bar.Height - 8);
        Ui.Key(ctx, all, "INCLUDE ALL", false, IsDown("inc-all", 1), null, 9, true, null, false); AddZone(all, "inc-all", 1);
        Ui.Key(ctx, none, "INCLUDE NONE", false, IsDown("inc-all", 0), null, 9, true, null, false); AddZone(none, "inc-all", 0);
        if (bar.Width > 420)
        {
            Skin.Draw(ctx, inc + " of " + items.Count + " in summary", Font.SansBold, 11, Skin.Warm, new Point(bar.X + 8, bar.Center.Y - 1), 0, 1);
            Skin.Draw(ctx, "Chosen on the contact sheet", Font.Sans, 10, Skin.WarmFaint, new Point(bar.X + 8, bar.Center.Y + 1), 0, 0);
        }

        using var clip = ctx.PushClip(new RoundedRect(panel, 6));
        double pw = Math.Min(panel.Width - 20, 800), px = Math.Round(panel.Center.X - pw / 2);
        double pad = pw < 480 ? 14 : 26;
        double top = panel.Y + 12 - _sumScroll;
        double paperH = Math.Max(panel.Height - 24, _sumMax + panel.Height - 24);
        ctx.DrawRectangle(Skin.Brush(0xFFFFFEFA), null, new Rect(px, top, pw, paperH), 3, 3, PaperShadow);
        double x = px + pad, w = pw - 2 * pad, y = top + pad;

        Skin.Draw(ctx, "Examination summary", Font.SansBold, pw < 480 ? 17 : 21, Skin.Ink, new Point(x, y)); y += pw < 480 ? 24 : 29;
        Skin.Draw(ctx, "Aubera S9 ultrasound simulator · illustrative, non-clinical", Font.Sans, 10.5, Skin.InkDim, new Point(x, y)); y += 20;
        ctx.FillRectangle(Skin.Brush(Skin.Coral), new Rect(x, y, w, 2)); y += 12;

        var presets = new List<string>(); var probes = new List<string>();
        foreach (var c in items)
        {
            if (!presets.Contains(c.PresetName)) presets.Add(c.PresetName);
            if (!probes.Contains(c.ProbeModel)) probes.Add(c.ProbeModel);
        }
        var meta = new (string, string)[]
        {
            ("SUBJECT", vm.Exam.Subject), ("EXAM ID", vm.Exam.Id),
            ("DATE", vm.Exam.Started.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("STARTED", Time(vm.Exam.Started)),
            ("STORED", items.Count + " (" + inc + " in summary)"), ("PRESETS", string.Join(", ", presets)),
            ("TRANSDUCERS", string.Join(", ", probes)), ("OPERATOR", "Simulation user"),
        };
        int mc = w >= 440 ? 2 : 1;
        for (int i = 0; i < meta.Length; i++)
        {
            double mx = x + (i % mc) * (w / mc), my = y + (i / mc) * 18;
            Skin.Draw(ctx, meta[i].Item1, Font.SansBold, 8.5, Skin.InkDim, new Point(mx, my + 2));
            Skin.Draw(ctx, meta[i].Item2, Font.Mono, 10.5, Skin.Ink, new Point(mx + 88, my));
        }
        y += ((meta.Length + mc - 1) / mc) * 18 + 14;

        Skin.Draw(ctx, "SELECTED IMAGERY", Font.SansBold, 10, Skin.Ink, new Point(x, y)); y += 18;
        if (inc == 0) { Skin.Draw(ctx, "No images are marked for the summary.", Font.Sans, 11, Skin.InkDim, new Point(x, y)); y += 22; }
        int cols = w >= 520 ? 2 : 1, n = 0;
        double gw = (w - (cols - 1) * 14) / cols, gh = Math.Round(gw * 0.76);
        foreach (var c in items)
        {
            if (!c.Include) continue;
            var cell = new Rect(x + (n % cols) * (gw + 14), y + (n / cols) * (gh + 36), gw, gh);
            if (cell.Bottom > panel.Y - 40 && cell.Y < panel.Bottom + 40)
            {
                ctx.DrawRectangle(Skin.Brush(Film), null, cell, 4, 4);
                PanePainter.Draw(ctx, cell.Deflate(3), c, new PaneOpts { Mini = true });
            }
            Skin.Draw(ctx, "#" + c.Id.ToString("00") + "  " + Time(c.Time) + (c.IsClip ? "  sequence, " + c.Frames.Length + " frames" : ""), Font.MonoMed, 10, Skin.Ink, new Point(cell.X, cell.Bottom + 4));
            Skin.Draw(ctx, Caption(c), Font.Sans, 9.5, Skin.InkDim, new Point(cell.X, cell.Bottom + 18));
            n++;
        }
        y += ((n + cols - 1) / cols) * (gh + 36) + 8;

        Skin.Draw(ctx, "MEASUREMENTS", Font.SansBold, 10, Skin.Ink, new Point(x, y)); y += 18;
        double c1 = x, c2 = x + 54, c3 = x + 100, c4 = x + Math.Min(190, w * 0.42);
        Skin.Draw(ctx, "IMAGE", Font.SansBold, 8.5, Skin.InkDim, new Point(c1, y));
        Skin.Draw(ctx, "LABEL", Font.SansBold, 8.5, Skin.InkDim, new Point(c2, y));
        Skin.Draw(ctx, "TYPE", Font.SansBold, 8.5, Skin.InkDim, new Point(c3, y));
        Skin.Draw(ctx, "VALUE", Font.SansBold, 8.5, Skin.InkDim, new Point(c4, y)); y += 14;
        ctx.FillRectangle(Skin.Brush(0x402A1731), new Rect(x, y, w, 1)); y += 4;
        int rowsM = 0, notes = 0;
        foreach (var c in items)
        {
            if (!c.Include) continue;
            foreach (var m in c.Measures)
            {
                if (m.Kind == MeasureKind.Text) { notes++; continue; }
                Skin.Draw(ctx, "#" + c.Id.ToString("00"), Font.Mono, 10.5, Skin.Ink, new Point(c1, y));
                Skin.Draw(ctx, m.Label, Font.MonoMed, 10.5, Skin.Ink, new Point(c2, y));
                Skin.Draw(ctx, m.KindName, Font.Sans, 10.5, Skin.Ink, new Point(c3, y));
                Skin.Draw(ctx, m.FullValue, Font.Mono, w < 360 ? 9.5 : 10.5, Skin.Ink, new Point(c4, y));
                y += 16; rowsM++;
                ctx.FillRectangle(Skin.Brush(0x162A1731), new Rect(x, y - 1, w, 1));
            }
        }
        if (rowsM == 0) { Skin.Draw(ctx, "No measurements recorded.", Font.Sans, 11, Skin.InkDim, new Point(x, y)); y += 18; }
        y += 14;

        if (notes > 0)
        {
            Skin.Draw(ctx, "ANNOTATIONS", Font.SansBold, 10, Skin.Ink, new Point(x, y)); y += 18;
            foreach (var c in items)
            {
                if (!c.Include) continue;
                foreach (var m in c.Measures)
                {
                    if (m.Kind != MeasureKind.Text) continue;
                    Skin.Draw(ctx, "#" + c.Id.ToString("00"), Font.Mono, 10.5, Skin.Ink, new Point(c1, y));
                    Skin.Draw(ctx, m.Text, Font.Sans, 11, Skin.Ink, new Point(c2, y));
                    y += 16;
                }
            }
            y += 14;
        }
        ctx.FillRectangle(Skin.Brush(0x402A1731), new Rect(x, y, w, 1)); y += 8;
        string d1 = "Illustrative simulation. All imagery, values and identifiers are synthetic";
        string d2 = "and have no diagnostic meaning.";
        if (w >= 560) { Skin.Draw(ctx, d1 + " " + d2, Font.Sans, 10, Skin.InkDim, new Point(x, y)); y += 16; }
        else { Skin.Draw(ctx, d1, Font.Sans, 9, Skin.InkDim, new Point(x, y)); y += 13; Skin.Draw(ctx, d2, Font.Sans, 9, Skin.InkDim, new Point(x, y)); y += 14; }
        y += pad;

        double contentH = y - top;
        _sumMax = Math.Max(0, contentH + 24 - panel.Height);
        _sumScroll = Math.Clamp(_sumScroll, 0, _sumMax);
        if (_sumMax > 0)
        {
            double total = contentH + 24, bh = Math.Max(24, panel.Height * panel.Height / total);
            double by = panel.Y + 3 + (panel.Height - 6 - bh) * (_sumScroll / _sumMax);
            ctx.DrawRectangle(Skin.Brush(0x662A1731), null, new Rect(panel.Right - 6, by, 3, bh), 1.5, 1.5);
        }
    }

    // ─────────────────────────────────────────────── input

    void SetTab(MainViewModel vm, int tab)
    {
        _tab = tab; _play = false;
        _zoom = 1; _pan = default; _selM = null; _tool = "select";
        Fix(vm);
    }

    void SelectCapture(MainViewModel vm, int idx)
    {
        int n = vm.Exam.Items.Count;
        if (n == 0) return;
        _sel = ((idx % n) + n) % n;
        _selM = null; _play = false; _pan = default;
    }

    void SetZoom(double z)
    {
        _zoom = Math.Clamp(z, 1, 4);
        if (_zoom <= 1.001) _pan = default;
    }

    void ScrubClip(MainViewModel vm, Point p)
    {
        if (Sel(vm) is not { IsClip: true } c) return;
        _play = false;
        double f = Math.Clamp((p.X - _clipTrack.X - 7) / Math.Max(1, _clipTrack.Width - 14), 0, 1);
        c.Index = (int)Math.Round(f * (c.Frames.Length - 1));
        c.Render();
    }

    protected override void Press(MainViewModel vm, string id, int arg, Point p)
    {
        var items = vm.Exam.Items;
        switch (id)
        {
            case "back": vm.CloseReview(); break;
            case "tab": SetTab(vm, arg); break;
            case "tile-size": _tile = Ui.SliderValue(_tileTrack, p); break;
            case "zoom": SetZoom(1 + Ui.SliderValue(_zoomTrack, p) * 3); break;
            case "inc": items[arg].Include = !items[arg].Include; break;
            case "inc-all": foreach (var c in items) c.Include = arg == 1; break;
            case "nav": SelectCapture(vm, _sel + arg); break;
            case "play": _play = !_play; _playAcc = 0; break;
            case "clip-scrub": ScrubClip(vm, p); break;
            case "cmp":
            {
                int n = items.Count, d = arg % 2 == 0 ? -1 : 1;
                if (arg < 2) _a = ((_a + d) % n + n) % n; else _b = ((_b + d) % n + n) % n;
                break;
            }
            case "act":
                if (Sel(vm) is not { } sc) break;
                switch (arg)
                {
                    case 0: SetTab(vm, 1); break;
                    case 1: _a = _sel; break;
                    case 2: _b = _sel; break;
                    case 3: sc.Include = !sc.Include; break;
                    case 4:
                        items.RemoveAt(_sel);
                        _a = _b = -1; _sel = Math.Min(_sel, items.Count - 1);
                        Fix(vm);
                        break;
                }
                break;
            case "tool":
                if (arg < 6) _tool = Tools[arg].Id;
                else if (Sel(vm) is { } tc && tc.Measures.Count > 0)
                {
                    var m = _selM != null && tc.Measures.Contains(_selM) ? _selM : tc.Measures[^1];
                    tc.Measures.Remove(m); _selM = null;
                }
                break;
            case "ipane":
                if (Sel(vm) is { } ic) _editor.Press(ic.Measures, ref _selM, _tool, p, _ig);
                break;
        }
    }

    protected override void Drag(MainViewModel vm, string id, int arg, Point p, Vector delta)
    {
        switch (id)
        {
            case "tile-size": _tile = Ui.SliderValue(_tileTrack, p); break;
            case "zoom": SetZoom(1 + Ui.SliderValue(_zoomTrack, p) * 3); break;
            case "clip-scrub": ScrubClip(vm, p); break;
            case "tile":
            case "inc":
            case "bg":
                if (_tab == 0 && Moved) _scroll = Math.Clamp(_scroll - delta.Y, 0, _scrollMax);
                else if (_tab == 3) _sumScroll = Math.Clamp(_sumScroll - delta.Y, 0, _sumMax);
                break;
            case "ipane":
                if (_editor.Active) _editor.Drag(p, _ig);
                else if (_zoom > 1.001) _pan += delta;
                break;
            case "cpane":
                if (_zoom > 1.001) _pan += delta;
                break;
        }
    }

    protected override void Release(MainViewModel vm, string id, int arg, Point p, bool click)
    {
        if (id == "tile" && click)
        {
            if (_sel == arg) SetTab(vm, 1);
            else _sel = arg;
        }
        else if (id == "ipane" && _editor.Active && Sel(vm) is { } c)
        {
            var m = _editor.Release(_ig);
            if (m != null) vm.BeginText(m, c.Measures);
        }
    }

    protected override bool Wheel(MainViewModel vm, string id, int arg, double delta)
    {
        if (_tab == 0) { _scroll = Math.Clamp(_scroll - delta * 48, 0, _scrollMax); return true; }
        if (_tab == 3) { _sumScroll = Math.Clamp(_sumScroll - delta * 48, 0, _sumMax); return true; }
        if (id is "ipane" or "cpane") { SetZoom(_zoom + delta * 0.25); return true; }
        return false;
    }
}
