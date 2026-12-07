using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using GlassCockpit.Drawing;
using GlassCockpit.Sim;

namespace GlassCockpit.Controls;

/// <summary>
/// The multifunction display: navigation map, flight plan and systems pages.
/// Soft keys are painted on the glass and hit-tested against the rectangles recorded while drawing.
/// </summary>
public sealed class MfdDisplay : Control
{
    public static readonly StyledProperty<Deck?> DeckProperty =
        AvaloniaProperty.Register<MfdDisplay, Deck?>(nameof(Deck));

    public Deck? Deck
    {
        get => GetValue(DeckProperty);
        set => SetValue(DeckProperty, value);
    }

    readonly MapPainter _map = new(), _planMap = new();
    readonly SystemsPainter _sys = new();
    readonly List<(Rect r, int id, Action a)> _keys = new();
    int _pressedId = -1;
    double _pressedAt = -9;

    double _rot, _range = 40, _own = 0.5, _lastT;
    bool _init;
    Rect _mapRect, _planMapRect;

    static readonly ImmutablePen Ring = Gfx.P(Gfx.B(0xFFFFFF, 120), 1);
    static readonly ImmutablePen RingBack = Gfx.P(Gfx.B(0x000000, 110), 3);
    static readonly ImmutableSolidColorBrush Bar = Gfx.B(0x05080B);
    static readonly ImmutableSolidColorBrush RowSel = Gfx.B(0x31E6FF, 40);
    static readonly ImmutableSolidColorBrush Veil = Gfx.B(0x000000, 70);

    public MfdDisplay()
    {
        ClipToBounds = true;
        Focusable = false;
    }

    // ------------------------------------------------------------------ input

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var deck = Deck;
        if (deck == null) return;
        var p = e.GetPosition(this);
        for (int i = _keys.Count - 1; i >= 0; i--)
        {
            if (!_keys[i].r.Contains(p)) continue;
            _pressedId = _keys[i].id;
            _pressedAt = deck.Ui.UiTime;
            _keys[i].a();
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        var ui = deck.Ui;
        if (ui.MfdPage == 0 && _mapRect.Contains(p))
        {
            ui.Selected = Nearest(_map, p, 24);
            e.Handled = true;
        }
        else if (ui.MfdPage == 1 && _planMapRect.Contains(p))
        {
            var w = Nearest(_planMap, p, 22);
            if (w != null) Insert(deck, w);
            e.Handled = true;
        }
        InvalidateVisual();
    }

    static Waypoint? Nearest(MapPainter map, Point p, double within)
    {
        Waypoint? best = null;
        double bd = within * within;
        foreach (var (w, q) in map.Hits)
        {
            double d = (q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y);
            if (d < bd) { bd = d; best = w; }
        }
        return best;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var deck = Deck;
        if (deck == null || deck.Ui.MfdPage != 0) return;
        StepRange(deck.Ui, e.Delta.Y > 0 ? -1 : 1);
        e.Handled = true;
    }

    public static void StepRange(DisplayState ui, int d)
        => ui.RangeIndex = Math.Clamp(ui.RangeIndex + d, 0, DisplayState.Ranges.Length - 1);

    static void Insert(Deck deck, Waypoint w)
    {
        var plan = deck.Sim.Plan;
        var ui = deck.Ui;
        int after = ui.PlanRow >= 0 && ui.PlanRow < plan.Count ? ui.PlanRow : plan.Count - 1;
        if (plan.Count >= FlightPlan.Max) { deck.Sim.Say("FLIGHT PLAN FULL"); return; }
        if (plan.Add(w, after)) ui.PlanRow = Math.Min(after + 1, plan.Count - 1);
        else deck.Sim.Say(w.Id + " ALREADY ADJACENT");
    }

    static void CycleAirport(Deck deck, bool origin)
    {
        var s = deck.Sim;
        var plan = s.Plan;
        if (plan.Count == 0) return;
        int at = origin ? 0 : plan.Count - 1;
        var airports = s.Nav.Airports;
        var other = origin ? plan.Wpts[^1] : plan.Wpts[0];
        int i = airports.IndexOf(plan.Wpts[at]);
        Waypoint next;
        int guard = 0;
        do
        {
            i = (i + 1) % airports.Count;
            next = airports[i];
        } while ((next == other || plan.Contains(next)) && ++guard < airports.Count);

        if (plan.Wpts[at].IsAirport) plan.Wpts[at] = next;
        else if (plan.Count < FlightPlan.Max)
        {
            if (origin) { plan.Wpts.Insert(0, next); plan.Active++; }
            else plan.Wpts.Add(next);
        }
        else { s.Say("FLIGHT PLAN FULL"); return; }
        plan.HasDirect = false;
        plan.Version++;
        s.Say((origin ? "ORIGIN " : "DESTINATION ") + next.Id);
    }

    // ------------------------------------------------------------------ drawing

    void Key(DrawingContext c, Rect r, string label, bool lit, int id, Action a, double size)
    {
        var deck = Deck!;
        bool pressed = _pressedId == id && deck.Ui.UiTime - _pressedAt < 0.16;
        Gfx.SoftKey(c, r, label, lit, pressed, size);
        _keys.Add((r, id, a));
    }

    /// <summary>Lays a row of soft keys across a strip.</summary>
    void KeyRow(DrawingContext c, Rect strip, double size, params (string label, bool lit, int id, Action a)[] keys)
    {
        double gap = 4, w = (strip.Width - gap * (keys.Length - 1)) / keys.Length;
        for (int i = 0; i < keys.Length; i++)
            Key(c, new Rect(strip.X + i * (w + gap), strip.Y, w, strip.Height), keys[i].label, keys[i].lit, keys[i].id, keys[i].a, size);
    }

    void Header(DrawingContext c, Rect h, string title, string right, double k)
    {
        c.DrawRectangle(Bar, null, h);
        Gfx.Line(c, Gfx.FaintThin, h.X, h.Bottom - 0.5, h.Right, h.Bottom - 0.5);
        Gfx.Text(c, title, h.X + 8, h.Center.Y, 11.5 * k, Gfx.White, -1, true);
        Gfx.Text(c, right, h.Right - 8, h.Center.Y, 11.5 * k, Gfx.Cyan, 1, true);
    }

    public override void Render(DrawingContext c)
    {
        var r = new Rect(Bounds.Size);
        c.DrawRectangle(Gfx.Black, null, r);
        var deck = Deck;
        if (deck == null || r.Width < 120 || r.Height < 120) return;
        var s = deck.Sim;
        var ui = deck.Ui;
        _keys.Clear();
        _mapRect = default;
        _planMapRect = default;
        double dt = Math.Clamp(ui.UiTime - _lastT, 0, 0.1);
        _lastT = ui.UiTime;

        if (ui.Reversion)
        {
            // Reversionary mode: this display is given up and its data moves to the PFD.
            double k = Math.Clamp(r.Width / 470, 0.8, 1.2);
            Gfx.Text(c, "DISPLAY STANDBY", r.Center.X, r.Center.Y - 12 * k, 13 * k, Gfx.Dim, 0, true);
            Gfx.Text(c, "REVERSIONARY MODE", r.Center.X, r.Center.Y + 6 * k, 10.5 * k, Gfx.Amber, 0, true);
            Gfx.Text(c, "ENGINE AND MAP DATA ON PFD", r.Center.X, r.Center.Y + 22 * k, 9.5 * k, Gfx.Faint, 0, true);
            if (ui.MfdFade > 0.01)
                c.DrawRectangle(new ImmutableSolidColorBrush(Colors.Black, Math.Min(1, ui.MfdFade)), null, r);
            return;
        }

        switch (ui.MfdPage)
        {
            case 0: MapPage(c, r, deck, dt); break;
            case 1: PlanPage(c, r, deck); break;
            default: SysPage(c, r, deck); break;
        }

        if (ui.MfdFade > 0.01)
            c.DrawRectangle(new ImmutableSolidColorBrush(Colors.Black, Math.Min(1, ui.MfdFade)), null, r);
    }

    // ------------------------------------------------------------------ MAP

    void MapPage(DrawingContext c, Rect r, Deck deck, double dt)
    {
        var s = deck.Sim;
        var ui = deck.Ui;
        double k = Math.Clamp(Math.Min(r.Width / 470, r.Height / 430), 0.82, 1.2);
        double hh = Math.Round(22 * k), kh = Math.Round(28 * k);
        var m = new Rect(r.X, r.Y + hh, r.Width, r.Height - hh);
        _mapRect = new Rect(m.X, m.Y, m.Width, m.Height - kh - 8);

        double targetRot = ui.HdgUp ? s.Heading : 0;
        double targetOwn = ui.HdgUp ? 0.66 : 0.5;
        if (!_init)
        {
            _init = true;
            _rot = targetRot;
            _range = ui.RangeNm;
            _own = targetOwn;
        }
        _rot = Geo.Wrap360(_rot + Geo.Wrap180(targetRot - _rot) * Math.Min(1, dt * 7));
        _range *= Math.Exp(Math.Log(ui.RangeNm / _range) * Math.Min(1, dt * 7));
        _own += (targetOwn - _own) * Math.Min(1, dt * 6);

        double ox = m.Center.X, oy = m.Y + (m.Height - kh) * _own;
        double R = Math.Min(m.Width * 0.47, (m.Height - kh) * Math.Max(_own, 1 - _own) * 0.93);
        double ppn = R / _range;

        using (c.PushClip(m))
        {
            _map.SetView(ox, oy, ppn, _rot, s.X, s.Y);
            _map.DrawTerrain(c, s, m);

            // Range rings with a compass scale on the outer one.
            var o = new Point(ox, oy);
            c.DrawEllipse(null, RingBack, o, R, R);
            c.DrawEllipse(null, Ring, o, R, R);
            c.DrawEllipse(null, Ring, o, R / 2, R / 2);
            for (int a = 0; a < 360; a += 10)
            {
                double ang = (a - _rot) * Geo.D2R, sa = Math.Sin(ang), ca = Math.Cos(ang);
                double len = a % 30 == 0 ? 9 * k : 5 * k;
                Gfx.Line(c, Gfx.WhiteThin, ox + sa * R, oy - ca * R, ox + sa * (R - len), oy - ca * (R - len));
                if (a % 30 == 0)
                {
                    string t = a == 0 ? "N" : a == 90 ? "E" : a == 180 ? "S" : a == 270 ? "W" : Gfx.I(a / 10);
                    var ft = Gfx.T(t, 10.5 * k, Gfx.White, true);
                    var tp = new Point(ox + sa * (R - 18 * k) - ft.Width / 2, oy - ca * (R - 18 * k) - ft.Height / 2);
                    c.DrawRectangle(Veil, null, new Rect(tp.X - 2, tp.Y, ft.Width + 4, ft.Height), 2, 2);
                    c.DrawText(ft, tp);
                }
            }
            Label(c, Gfx.F1(_range / 2).Replace(".0", ""), ox - R / 2 * 0.707, oy + R / 2 * 0.707, 9.5 * k, Gfx.Cyan);
            Label(c, Gfx.I(Math.Round(_range)), ox - R * 0.707, oy + R * 0.707, 9.5 * k, Gfx.Cyan);

            // Selected heading bug on the ring.
            using (c.PushTransform(Gfx.Rot(s.SelHdg - _rot) * Matrix.CreateTranslation(ox, oy)))
                Gfx.Fill(c, Gfx.Cyan, Gfx.Black1, -6 * k, -R - 1, -6 * k, -R - 7 * k, -2.5 * k, -R - 7 * k, 0, -R - 3 * k,
                    2.5 * k, -R - 7 * k, 6 * k, -R - 7 * k, 6 * k, -R - 1);

            _map.DrawRoute(c, s);
            _map.DrawTrackVector(c, s);
            _map.DrawSymbols(c, s, ui, m, 10 * k, _range <= 45);
            _map.DrawOwnship(c, s, ui.UiTime, k);

            // North pointer.
            double nx = m.Right - 20 * k, ny = m.Y + 62 * k;
            using (c.PushTransform(Gfx.Rot(-_rot) * Matrix.CreateTranslation(nx, ny)))
            {
                Gfx.Fill(c, Gfx.White, Gfx.Black1, 0, -11 * k, 5 * k, 6 * k, 0, 2 * k, -5 * k, 6 * k);
            }
            Label(c, "N", nx, ny + 15 * k, 9 * k, Gfx.White);

            // Data blocks.
            var to = s.Plan.To;
            double bx = m.X + 6, by = m.Y + 6, lh = 15 * k;
            c.DrawRectangle(Veil, null, new Rect(bx - 3, by - 2, 96 * k, lh * 4 + 4), 3, 3);
            Gfx.Text(c, to?.Id ?? "-----", bx, by + lh * 0.5, 13 * k, Gfx.Magenta, -1, true);
            Gfx.Text(c, "DTK " + (s.HasNav ? Gfx.Hdg(s.Course) + "°" : "---"), bx, by + lh * 1.5, 10.5 * k, Gfx.White, -1, true);
            Gfx.Text(c, "DIS " + (to != null ? Gfx.F1(s.DistToGo) + " NM" : "---"), bx, by + lh * 2.5, 10.5 * k, Gfx.White, -1, true);
            Gfx.Text(c, "ETE " + (to != null ? PfdPainter.Clock(s.EteSec) : "--:--"), bx, by + lh * 3.5, 10.5 * k, Gfx.White, -1, true);

            double rx = m.Right - 6;
            c.DrawRectangle(Veil, null, new Rect(rx - 78 * k, by - 2, 81 * k, lh * 2 + 4), 3, 3);
            Gfx.Text(c, "GS " + Gfx.I(s.Gs) + " KT", rx, by + lh * 0.5, 10.5 * k, Gfx.White, 1, true);
            Gfx.Text(c, "TRK " + Gfx.Hdg(s.Track) + "°", rx, by + lh * 1.5, 10.5 * k, Gfx.White, 1, true);

            // Selected waypoint panel.
            var sel = ui.Selected;
            double ky = m.Bottom - kh - 4;
            if (sel != null)
            {
                double ph = 64 * k, pw = Math.Min(m.Width - 12, 300 * k);
                var panel = new Rect(m.X + 6, ky - ph - 6, pw, ph);
                c.DrawRectangle(Gfx.Black, Gfx.CyanThin, panel, 3, 3);
                Gfx.Text(c, sel.Id, panel.X + 7, panel.Y + 11 * k, 12.5 * k, Gfx.Cyan, -1, true);
                Gfx.Text(c, sel.Name, panel.X + 60 * k, panel.Y + 11 * k, 10 * k, Gfx.White, -1, true);
                string info = "BRG " + Gfx.Hdg(Geo.Bearing(s.X, s.Y, sel.X, sel.Y)) + "°  " + Gfx.F1(Geo.Dist(s.X, s.Y, sel.X, sel.Y)) + " NM";
                if (sel.IsAirport) info += "  ELEV " + Gfx.I(sel.Elev);
                Gfx.Text(c, info, panel.X + 7, panel.Y + 26 * k, 9.5 * k, Gfx.Dim, -1, true);
                double kw = (pw - 20) / 3;
                bool inPlan = s.Plan.Contains(sel);
                Key(c, new Rect(panel.Right - kw * 3 - 10, panel.Y + 37 * k, kw, 22 * k), "DIRECT", false, 20, () => deck.Sim.DirectTo(sel), 9 * k);
                Key(c, new Rect(panel.Right - kw * 2 - 7, panel.Y + 37 * k, kw, 22 * k), inPlan ? "IN FPL" : "ADD FPL", inPlan, 21,
                    () => { if (!deck.Sim.Plan.Contains(sel)) Insert(deck, sel); }, 9 * k);
                Key(c, new Rect(panel.Right - kw - 4, panel.Y + 37 * k, kw, 22 * k), "CLEAR", false, 22, () => deck.Ui.Selected = null, 9 * k);
            }

            KeyRow(c, new Rect(m.X + 6, ky, m.Width - 12, kh), 10.5 * k,
                ("RNG -", false, 1, () => StepRange(deck.Ui, -1)),
                ("RNG +", false, 2, () => StepRange(deck.Ui, 1)),
                ("HDG UP", ui.HdgUp, 3, () => deck.Ui.HdgUp = true),
                ("NORTH UP", !ui.HdgUp, 4, () => deck.Ui.HdgUp = false));
        }

        Header(c, new Rect(r.X, r.Y, r.Width, hh), "NAV MAP  " + (ui.HdgUp ? "HDG UP" : "NORTH UP"), Gfx.I(ui.RangeNm) + " NM", k);
    }

    static void Label(DrawingContext c, string t, double x, double y, double size, IBrush brush)
    {
        var ft = Gfx.T(t, size, brush, true);
        c.DrawRectangle(Veil, null, new Rect(x - ft.Width / 2 - 2, y - ft.Height / 2, ft.Width + 4, ft.Height), 2, 2);
        c.DrawText(ft, new Point(x - ft.Width / 2, y - ft.Height / 2));
    }

    // ------------------------------------------------------------------ PLAN

    void PlanPage(DrawingContext c, Rect r, Deck deck)
    {
        var s = deck.Sim;
        var ui = deck.Ui;
        var plan = s.Plan;
        double k = Math.Clamp(Math.Min(r.Width / 520, r.Height / 380), 0.8, 1.12);
        double hh = Math.Round(22 * k);
        double remain = Math.Max(0, plan.TotalNm - s.AlongRouteNm);
        Header(c, new Rect(r.X, r.Y, r.Width, hh), "FLIGHT PLAN",
            Gfx.I(plan.TotalNm) + " NM   REM " + Gfx.I(remain), k);

        var body = new Rect(r.X + 6, r.Y + hh + 4, r.Width - 12, r.Height - hh - 8);
        bool wide = r.Width >= 520;
        double rh = Math.Round(20 * k), kh = Math.Round(22 * k), gh = Math.Round(20 * k);
        int cols = wide ? 6 : Math.Max(5, (int)(body.Width / 54));
        int gridRows = (int)Math.Ceiling(s.Nav.All.Count / (double)cols);
        double tableH = rh * (FlightPlan.Max + 1) + 4 + kh + 6 + 12 * k + gridRows * (gh + 3);

        Rect table, map;
        if (wide)
        {
            double tw = Math.Clamp(body.Width * 0.5, 280, 380);
            table = new Rect(body.X, body.Y, tw, body.Height);
            map = new Rect(body.X + tw + 8, body.Y, body.Width - tw - 8, body.Height);
        }
        else
        {
            table = new Rect(body.X, body.Y, body.Width, Math.Min(body.Height, tableH));
            double left = body.Height - tableH - 6;
            map = left >= 80 ? new Rect(body.X, body.Y + tableH + 6, body.Width, left) : default;
        }

        // Table.
        double x = table.X, y = table.Y, w = table.Width;
        double c1 = x + 20 * k, c2 = x + w * 0.44, c3 = x + w * 0.63, c4 = x + w * 0.82, c5 = x + w - 4;
        double hs = 9 * k;
        Gfx.Text(c, "IDENT", c1, y + rh / 2, hs, Gfx.Dim, -1, true);
        Gfx.Text(c, "DTK", c3, y + rh / 2, hs, Gfx.Dim, 1, true);
        Gfx.Text(c, "LEG", c4, y + rh / 2, hs, Gfx.Dim, 1, true);
        Gfx.Text(c, "TOTAL", c5, y + rh / 2, hs, Gfx.Dim, 1, true);
        Gfx.Line(c, Gfx.FaintThin, x, y + rh - 0.5, x + w, y + rh - 0.5);
        y += rh;
        for (int i = 0; i < FlightPlan.Max; i++)
        {
            var row = new Rect(x, y + i * rh, w, rh);
            if (i < plan.Count)
            {
                var wp = plan.Wpts[i];
                bool active = i == plan.Active, flown = i < plan.Active;
                var brush = active ? Gfx.Magenta : flown ? Gfx.Dim : Gfx.White;
                if (i == ui.PlanRow)
                {
                    c.DrawRectangle(RowSel, Gfx.CyanThin, row.Deflate(new Thickness(0, 1)), 2, 2);
                }
                int index = i;
                _keys.Add((row, 100 + i, () => deck.Ui.PlanRow = deck.Ui.PlanRow == index ? -1 : index));
                double my = row.Center.Y;
                Gfx.Text(c, Gfx.I(i + 1), x + 5 * k, my, 9 * k, Gfx.Dim, -1, true);
                if (active) Gfx.Fill(c, Gfx.Magenta, null, c1 - 8 * k, my - 3.5 * k, c1 - 2 * k, my, c1 - 8 * k, my + 3.5 * k);
                double tw2 = Gfx.Text(c, wp.Id, c1, my, 11.5 * k, wp.IsAirport && !active && !flown ? Gfx.Cyan : brush, -1, true);
                if (wide || w > 330) Gfx.Text(c, wp.IsAirport ? "APT" : "FIX", c1 + tw2 + 5 * k, my, 7.5 * k, Gfx.Faint, -1, true);
                if (i > 0)
                {
                    Gfx.Text(c, Gfx.Hdg(plan.LegCourse(i)) + "°", c3, my, 10.5 * k, brush, 1);
                    Gfx.Text(c, Gfx.F1(plan.LegNm(i)), c4, my, 10.5 * k, brush, 1);
                }
                Gfx.Text(c, Gfx.F1(plan.CumNm(i)), c5, my, 10.5 * k, brush, 1);
            }
            else
            {
                Gfx.Text(c, "- - - - -", c1, row.Center.Y, 9 * k, Gfx.Faint, -1);
            }
            Gfx.Line(c, Gfx.FaintThin, x, row.Bottom - 0.5, x + w, row.Bottom - 0.5);
        }
        y += rh * FlightPlan.Max + 4;

        int sel = ui.PlanRow;
        bool has = sel >= 0 && sel < plan.Count;
        KeyRow(c, new Rect(x, y, w, kh), 9 * k,
            ("UP", false, 30, () => { if (Has(deck)) { deck.Sim.Plan.Move(deck.Ui.PlanRow, -1); deck.Ui.PlanRow = Math.Max(0, deck.Ui.PlanRow - 1); } }),
            ("DOWN", false, 31, () => { if (Has(deck) && deck.Ui.PlanRow < deck.Sim.Plan.Count - 1) { deck.Sim.Plan.Move(deck.Ui.PlanRow, 1); deck.Ui.PlanRow++; } }),
            ("DELETE", false, 32, () =>
            {
                if (!Has(deck)) return;
                if (deck.Sim.Plan.Count <= 2) { deck.Sim.Say("MINIMUM TWO WAYPOINTS"); return; }
                deck.Sim.Plan.RemoveAt(deck.Ui.PlanRow);
                deck.Ui.PlanRow = Math.Min(deck.Ui.PlanRow, deck.Sim.Plan.Count - 1);
            }),
            ("DIRECT", false, 33, () => { if (Has(deck)) deck.Sim.DirectTo(deck.Sim.Plan.Wpts[deck.Ui.PlanRow]); }),
            ("ORIGIN", false, 34, () => CycleAirport(deck, true)),
            ("DEST", false, 35, () => CycleAirport(deck, false)));
        y += kh + 6;

        Gfx.Text(c, has ? "INSERT AFTER " + plan.Wpts[sel].Id : "APPEND WAYPOINT", x, y + 5 * k, 8.5 * k, Gfx.Dim, -1, true);
        y += 12 * k;
        double gw = (w - (cols - 1) * 3) / cols;
        for (int i = 0; i < s.Nav.All.Count; i++)
        {
            var wp = s.Nav.All[i];
            var kr = new Rect(x + i % cols * (gw + 3), y + i / cols * (gh + 3), gw, gh);
            if (kr.Bottom > table.Bottom + 1) break;
            Key(c, kr, wp.Id, wp.IsAirport, 200 + i, () => Insert(deck, wp), 8.8 * k);
        }

        // Route preview, north up, fitted to the plan.
        if (map.Width > 60 && map.Height > 60)
        {
            _planMapRect = map;
            double minX = s.X, maxX = s.X, minY = s.Y, maxY = s.Y;
            foreach (var wp in plan.Wpts)
            {
                minX = Math.Min(minX, wp.X); maxX = Math.Max(maxX, wp.X);
                minY = Math.Min(minY, wp.Y); maxY = Math.Max(maxY, wp.Y);
            }
            // Labels are a fixed pixel size, so the padding that keeps them inside is in pixels too.
            // They sit to the right of their symbol, so the right edge needs the most room.
            double padL = 16 * k, padR = Math.Min(62 * k, map.Width * 0.3), padY = Math.Min(28 * k, map.Height * 0.2);
            double ppn = Math.Min((map.Width - padL - padR) / Math.Max(4, maxX - minX),
                                  (map.Height - 2 * padY) / Math.Max(4, maxY - minY));
            double midX = map.X + padL + (map.Width - padL - padR) / 2;
            using (c.PushClip(map))
            {
                _planMap.SetView(midX, map.Center.Y, ppn, 0, (minX + maxX) / 2, (minY + maxY) / 2);
                _planMap.DrawTerrain(c, s, map);
                c.DrawRectangle(Veil, null, map);
                _planMap.DrawRoute(c, s);
                _planMap.DrawSymbols(c, s, ui, map, 9 * k, false);
                _planMap.DrawOwnship(c, s, ui.UiTime, 0.8);
                Label(c, "TAP A FIX TO INSERT", map.Center.X, map.Bottom - 9 * k, 8.5 * k, Gfx.Dim);
            }
            c.DrawRectangle(null, Gfx.FaintThin, map);
        }
    }

    static bool Has(Deck d) => d.Ui.PlanRow >= 0 && d.Ui.PlanRow < d.Sim.Plan.Count;

    // ------------------------------------------------------------------ SYS

    void SysPage(DrawingContext c, Rect r, Deck deck)
    {
        var s = deck.Sim;
        var ui = deck.Ui;
        var e = s.Sys;
        double k = Math.Clamp(Math.Min(r.Width / 520, r.Height / 380), 0.82, 1.15);
        double hh = Math.Round(22 * k), kh = Math.Round(28 * k);
        Header(c, new Rect(r.X, r.Y, r.Width, hh), "SYSTEMS", s.Sys.OnBattery ? "ELEC" : "NORMAL", k);

        bool wide = r.Width >= 560;
        double keysH = wide ? kh + 6 : kh * 2 + 12;
        var body = new Rect(r.X + 4, r.Y + hh + 4, r.Width - 8, r.Height - hh - keysH - 8);
        var keys = new Rect(r.X + 6, r.Bottom - kh - 6, r.Width - 12, kh);

        (string, bool, int, Action) lg = ("L GEN", e.GenL, 40, () => deck.Sim.Sys.GenL = !deck.Sim.Sys.GenL);
        (string, bool, int, Action) rg = ("R GEN", e.GenR, 41, () => deck.Sim.Sys.GenR = !deck.Sim.Sys.GenR);
        (string, bool, int, Action) apu = ("APU", e.Apu, 42, () => deck.Sim.Sys.Apu = !deck.Sim.Sys.Apu);
        (string, bool, int, Action) ha = ("HYD A", e.PumpA, 43, () => deck.Sim.Sys.PumpA = !deck.Sim.Sys.PumpA);
        (string, bool, int, Action) hb = ("HYD B", e.PumpB, 44, () => deck.Sim.Sys.PumpB = !deck.Sim.Sys.PumpB);
        (string, bool, int, Action) xf = ("XFEED", e.XFeed, 45, () => deck.Sim.Sys.XFeed = !deck.Sim.Sys.XFeed);

        if (wide)
        {
            double bw = (body.Width - 8) / 3;
            for (int i = 0; i < 3; i++)
            {
                var box = new Rect(body.X + i * (bw + 4), body.Y, bw, body.Height);
                c.DrawRectangle(null, Gfx.FaintThin, box, 3, 3);
                Diagram(c, i, box, s, ui);
            }
            KeyRow(c, keys, 10 * k, lg, rg, apu, ha, hb, xf);
        }
        else
        {
            c.DrawRectangle(null, Gfx.FaintThin, body, 3, 3);
            Diagram(c, ui.SysTab, body, s, ui);
            KeyRow(c, new Rect(keys.X, keys.Y - kh - 6, keys.Width, kh), 10 * k,
                ("ELEC", ui.SysTab == 0, 50, () => deck.Ui.SysTab = 0),
                ("HYD", ui.SysTab == 1, 51, () => deck.Ui.SysTab = 1),
                ("FUEL", ui.SysTab == 2, 52, () => deck.Ui.SysTab = 2));
            if (ui.SysTab == 0) KeyRow(c, keys, 10 * k, lg, rg, apu);
            else if (ui.SysTab == 1) KeyRow(c, keys, 10 * k, ha, hb);
            else KeyRow(c, keys, 10 * k, xf);
        }
    }

    void Diagram(DrawingContext c, int which, Rect box, FlightSim s, DisplayState ui)
    {
        using (c.PushClip(box))
        {
            if (which == 0) _sys.Electrical(c, box, s, ui);
            else if (which == 1) _sys.Hydraulic(c, box, s, ui);
            else _sys.Fuel(c, box, s, ui);
        }
    }
}
