using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using GlassCockpit.Sim;

namespace GlassCockpit.Drawing;

/// <summary>Electrical, hydraulic and fuel synoptics with animated flow.</summary>
public sealed class SystemsPainter
{
    static readonly ImmutablePen Idle = Gfx.P(Gfx.Faint, 2);
    static readonly ImmutablePen BarOn = Gfx.P(Gfx.Green, 5);
    static readonly ImmutablePen BarOff = Gfx.P(Gfx.Amber, 5);
    static readonly ImmutableSolidColorBrush FuelFill = Gfx.B(0x1F7A45);
    static readonly ImmutableSolidColorBrush HydFill = Gfx.B(0x2C6FA0);

    ImmutablePen _flow = Gfx.Dash(Gfx.Green, 2, 3, 3);
    ImmutablePen _flowSlow = Gfx.Dash(Gfx.Green, 2, 3, 3);
    Rect _b;
    double _fs;

    double X(double u) => _b.X + u * _b.Width;
    double Y(double v) => _b.Y + v * _b.Height;

    void Begin(Rect b, DisplayState ui, string title)
    {
        _b = b;
        _fs = Math.Clamp(Math.Min(b.Width / 200, b.Height / 250), 0.78, 1.25) * 10;
        _flow = Gfx.Dash(Gfx.Green, 2, 3, 3, 6 - ui.UiTime * 16 % 6);
        _flowSlow = Gfx.Dash(Gfx.Green, 2, 3, 3, 6 - ui.UiTime * 7 % 6);
    }

    void Title(DrawingContext c, string title)
        => Gfx.Text(c, title, _b.X + 6, _b.Y + 9, _fs * 0.95, Gfx.Dim, -1, true);

    /// <summary>A pipe or wire from (u1,v1) to (u2,v2); dashes travel in that direction when active.</summary>
    void Flow(DrawingContext c, bool on, double u1, double v1, double u2, double v2, bool slow = false)
    {
        var a = new Point(X(u1), Y(v1));
        var b = new Point(X(u2), Y(v2));
        c.DrawLine(Idle, a, b);
        if (on) c.DrawLine(slow ? _flowSlow : _flow, a, b);
    }

    void Source(DrawingContext c, double u, double v, string label, string value, bool on, bool selected)
    {
        double r = _fs * 1.55;
        var p = new Point(X(u), Y(v));
        c.DrawEllipse(Gfx.Black, on ? Gfx.Green15 : selected ? Gfx.Amber15 : Gfx.DimThin, p, r, r);
        Gfx.Text(c, value, p.X, p.Y, _fs * 0.95, on ? Gfx.Green : selected ? Gfx.Amber : Gfx.Dim, 0, true);
        Gfx.Text(c, label, p.X, p.Y - r - _fs * 0.8, _fs * 0.9, Gfx.White, 0, true);
    }

    /// <summary>A contactor or valve: the bar lies along the line when closed/open to flow.</summary>
    void Switch(DrawingContext c, double u, double v, bool conducting, bool vertical)
    {
        double r = _fs * 0.62;
        var p = new Point(X(u), Y(v));
        c.DrawEllipse(Gfx.Black, conducting ? Gfx.Green15 : Gfx.DimThin, p, r, r);
        bool along = conducting == vertical;
        var pen = conducting ? Gfx.Green15 : Gfx.DimThin;
        if (along) Gfx.Line(c, pen, p.X, p.Y - r, p.X, p.Y + r);
        else Gfx.Line(c, pen, p.X - r, p.Y, p.X + r, p.Y);
    }

    void Bus(DrawingContext c, double u1, double u2, double v, string label, double volts, bool on)
    {
        Gfx.Line(c, on ? BarOn : BarOff, X(u1), Y(v), X(u2), Y(v));
        Gfx.Text(c, label, X((u1 + u2) / 2), Y(v) + _fs * 1.1, _fs * 0.85, Gfx.White, 0, true);
        Gfx.Text(c, Gfx.F1(volts) + " V", X((u1 + u2) / 2), Y(v) + _fs * 2.3, _fs * 0.95, on ? Gfx.Green : Gfx.Amber, 0, true);
    }

    // ------------------------------------------------------------------ electrical

    public void Electrical(DrawingContext c, Rect b, FlightSim s, DisplayState ui)
    {
        Begin(b, ui, "ELEC");
        var e = s.Sys;
        Title(c, "ELECTRICAL");

        const double vSrc = 0.21, vBus = 0.47, vEss = 0.70, vBat = 0.90;

        Flow(c, e.GenLOnline, 0.20, vSrc, 0.20, vBus);
        Flow(c, e.GenROnline, 0.80, vSrc, 0.80, vBus);
        Flow(c, e.ApuOnline && e.TieClosed, 0.50, vSrc, 0.50, vBus);

        // Bus tie: power crosses toward whichever side has lost its generator.
        if (e.TieClosed && e.GenLOnline && !e.ApuOnline) { Flow(c, true, 0.40, vBus, 0.60, vBus); }
        else if (e.TieClosed && e.GenROnline && !e.ApuOnline) { Flow(c, true, 0.60, vBus, 0.40, vBus); }
        else
        {
            Flow(c, e.TieClosed && !e.GenLOnline, 0.50, vBus, 0.40, vBus);
            Flow(c, e.TieClosed && !e.GenROnline, 0.50, vBus, 0.60, vBus);
        }
        Switch(c, 0.50, vBus, e.TieClosed, false);
        Gfx.Text(c, "TIE", X(0.50), Y(vBus) - _fs * 1.5, _fs * 0.8, Gfx.Dim, 0, true);

        Switch(c, 0.20, (vSrc + vBus) / 2 + 0.03, e.GenLOnline, true);
        Switch(c, 0.80, (vSrc + vBus) / 2 + 0.03, e.GenROnline, true);
        Switch(c, 0.50, (vSrc + vBus) / 2 + 0.03, e.ApuOnline && e.TieClosed, true);

        Source(c, 0.20, vSrc, "L GEN", Gfx.I(e.AmpsL) + "A", e.GenLOnline, e.GenL);
        Source(c, 0.80, vSrc, "R GEN", Gfx.I(e.AmpsR) + "A", e.GenROnline, e.GenR);
        Source(c, 0.50, vSrc, "APU", e.ApuOnline ? Gfx.I(e.AmpsApu) + "A" : Gfx.I(e.ApuRpm) + "%", e.ApuOnline, e.Apu);

        Flow(c, e.BusL, 0.30, vBus, 0.30, vEss, true);
        Flow(c, e.BusR, 0.70, vBus, 0.70, vEss, true);
        bool charging = !e.OnBattery && e.BattAmps > 8;
        if (e.OnBattery) Flow(c, true, 0.50, vBat - 0.07, 0.50, vEss, true);
        else Flow(c, charging, 0.50, vEss, 0.50, vBat - 0.07, true);

        Bus(c, 0.06, 0.40, vBus, "L MAIN", e.VoltsL, e.BusL);
        Bus(c, 0.60, 0.94, vBus, "R MAIN", e.VoltsR, e.BusR);
        Gfx.Line(c, e.OnBattery ? BarOff : BarOn, X(0.24), Y(vEss), X(0.76), Y(vEss));
        Gfx.Text(c, "ESS", X(0.14), Y(vEss), _fs * 0.85, Gfx.White, 0, true);
        Gfx.Text(c, Gfx.F1(e.VoltsEss) + " V", X(0.88), Y(vEss), _fs * 0.95, e.OnBattery ? Gfx.Amber : Gfx.Green, 0, true);

        var bat = new Rect(X(0.50) - _fs * 3.4, Y(vBat) - _fs * 1.25, _fs * 6.8, _fs * 2.5);
        c.DrawRectangle(Gfx.Black, e.OnBattery ? Gfx.Amber15 : Gfx.DimThin, bat, 2, 2);
        Gfx.Text(c, "BATT " + Gfx.F1(e.BattVolts) + "V", bat.Center.X, bat.Center.Y, _fs * 0.9, e.OnBattery ? Gfx.Amber : Gfx.White, 0, true);
        Gfx.Text(c, (e.BattAmps > 0 ? "+" : "") + Gfx.I(e.BattAmps) + " A", X(0.86), Y(vBat), _fs * 0.9, e.OnBattery ? Gfx.Amber : Gfx.Dim, 0, true);
        if (e.OnBattery && ((int)(ui.UiTime * 2) & 1) == 0)
            Gfx.Text(c, "ON BATTERY", X(0.5), Y(0.80), _fs, Gfx.Amber, 0, true);
    }

    // ------------------------------------------------------------------ hydraulic

    public void Hydraulic(DrawingContext c, Rect b, FlightSim s, DisplayState ui)
    {
        Begin(b, ui, "HYD");
        var e = s.Sys;
        Title(c, "HYDRAULIC");
        Column(c, 0.27, "SYS A", "L ENG", e.PressA, e.QtyA, e.PumpA, new[] { "FLAPS", "GEAR", "L SPLR" });
        Column(c, 0.73, "SYS B", "R ENG", e.PressB, e.QtyB, e.PumpB, new[] { "BRAKES", "RUDDER", "R SPLR" });
    }

    void Column(DrawingContext c, double u, string name, string drive, double press, double qty, bool selected, string[] users)
    {
        bool on = press > 1800;
        bool moving = press > 400 && selected;

        var res = new Rect(X(u) - _fs * 2.3, Y(0.15), _fs * 4.6, _b.Height * 0.16);
        c.DrawRectangle(Gfx.Black, Gfx.DimThin, res);
        double fill = res.Height * Math.Clamp(qty / 100, 0, 1);
        c.DrawRectangle(HydFill, null, new Rect(res.X + 1, res.Bottom - fill, res.Width - 2, fill - 1));
        Gfx.Text(c, Gfx.I(qty) + "%", res.Center.X, res.Center.Y, _fs, Gfx.White, 0, true);
        Gfx.Text(c, name, res.Center.X, res.Y - _fs * 0.75, _fs * 0.9, Gfx.White, 0, true);

        Flow(c, moving, u, 0.31, u, 0.45);
        Flow(c, moving, u, 0.45, u, 0.74);
        double r = _fs * 1.35;
        var p = new Point(X(u), Y(0.45));
        c.DrawEllipse(Gfx.Black, moving ? Gfx.Green15 : selected ? Gfx.Amber15 : Gfx.DimThin, p, r, r);
        Gfx.Text(c, selected ? "ON" : "OFF", p.X, p.Y, _fs * 0.85, moving ? Gfx.Green : selected ? Gfx.Amber : Gfx.Dim, 0, true);
        Gfx.Text(c, drive, p.X + r + _fs * 2.0, p.Y, _fs * 0.75, Gfx.Dim, 0, true);

        var box = new Rect(X(u) - _fs * 3.3, Y(0.60) - _fs * 1.15, _fs * 6.6, _fs * 2.3);
        c.DrawRectangle(Gfx.Black, on ? Gfx.Green15 : Gfx.Amber15, box, 2, 2);
        Gfx.Text(c, Gfx.I(Math.Round(press / 10) * 10) + " PSI", box.Center.X, box.Center.Y, _fs * 0.95, on ? Gfx.Green : Gfx.Amber, 0, true);

        for (int i = 0; i < users.Length; i++)
        {
            double v = 0.74 + i * 0.085;
            if (i < users.Length - 1) Flow(c, moving, u, v, u, v + 0.085);
            Flow(c, moving, u, v, u - 0.07, v);
            Gfx.Text(c, users[i], X(u) + _fs * 0.8, Y(v), _fs * 0.85, on ? Gfx.Green : Gfx.Amber, -1, true);
        }
    }

    // ------------------------------------------------------------------ fuel

    public void Fuel(DrawingContext c, Rect b, FlightSim s, DisplayState ui)
    {
        Begin(b, ui, "FUEL");
        var e = s.Sys;
        Title(c, "FUEL");

        const double vTankTop = 0.16, vTankBot = 0.42, vPump = 0.54, vX = 0.67, vEng = 0.88;
        bool runL = s.Eng[0].Ff > 60 && s.FuelL > 1, runR = s.Eng[1].Ff > 60 && s.FuelR > 1;

        Tank(c, 0.07, 0.39, vTankTop, vTankBot, "L TANK", s.FuelL);
        Tank(c, 0.61, 0.93, vTankTop, vTankBot, "R TANK", s.FuelR);
        Gfx.Text(c, "TOTAL", X(0.5), Y(0.22), _fs * 0.8, Gfx.Dim, 0, true);
        double total = s.FuelL + s.FuelR;
        Gfx.Text(c, Gfx.I(Math.Round(total / 10) * 10), X(0.5), Y(0.22) + _fs * 1.3, _fs * 1.1, total < 900 ? Gfx.Amber : Gfx.White, 0, true);

        Flow(c, runL, 0.23, vTankBot, 0.23, vEng - 0.07);
        Flow(c, runR, 0.77, vTankBot, 0.77, vEng - 0.07);

        // Crossfeed moves fuel from the fuller side.
        bool leftFuller = s.FuelL >= s.FuelR;
        bool xMoving = e.XFeed && Math.Abs(s.FuelL - s.FuelR) > 4;
        if (leftFuller) Flow(c, xMoving, 0.23, vX, 0.77, vX, true);
        else Flow(c, xMoving, 0.77, vX, 0.23, vX, true);
        Switch(c, 0.5, vX, e.XFeed, false);
        Gfx.Text(c, "XFEED", X(0.5), Y(vX) - _fs * 1.5, _fs * 0.8, e.XFeed ? Gfx.Green : Gfx.Dim, 0, true);

        Pump(c, 0.23, vPump, runL);
        Pump(c, 0.77, vPump, runR);
        Engine(c, 0.23, vEng, "L", s.Eng[0].Ff, runL);
        Engine(c, 0.77, vEng, "R", s.Eng[1].Ff, runR);

        double diff = Math.Abs(s.FuelL - s.FuelR);
        if (diff > 250) Gfx.Text(c, "IMBALANCE", X(0.5), Y(0.80), _fs * 0.9, Gfx.Amber, 0, true);
    }

    void Tank(DrawingContext c, double u1, double u2, double v1, double v2, string name, double lb)
    {
        var r = new Rect(X(u1), Y(v1), X(u2) - X(u1), Y(v2) - Y(v1));
        c.DrawRectangle(Gfx.Black, Gfx.DimThin, r, 2, 2);
        double fill = (r.Height - 2) * Math.Clamp(lb / 3600, 0, 1);
        c.DrawRectangle(lb < 450 ? Gfx.Amber : FuelFill, null, new Rect(r.X + 1, r.Bottom - 1 - fill, r.Width - 2, fill));
        Gfx.Text(c, name, r.Center.X, r.Y - _fs * 0.75, _fs * 0.85, Gfx.White, 0, true);
        Gfx.Text(c, Gfx.I(Math.Round(lb / 10) * 10), r.Center.X, r.Center.Y - _fs * 0.5, _fs * 1.15, Gfx.White, 0, true);
        Gfx.Text(c, "LB", r.Center.X, r.Center.Y + _fs * 0.8, _fs * 0.75, Gfx.Dim, 0, true);
    }

    void Pump(DrawingContext c, double u, double v, bool on)
    {
        double r = _fs * 0.95;
        var p = new Point(X(u), Y(v));
        c.DrawEllipse(Gfx.Black, on ? Gfx.Green15 : Gfx.DimThin, p, r, r);
        Gfx.Fill(c, on ? Gfx.Green : Gfx.Faint, null, p.X, p.Y + r * 0.6, p.X - r * 0.55, p.Y - r * 0.4, p.X + r * 0.55, p.Y - r * 0.4);
    }

    void Engine(DrawingContext c, double u, double v, string side, double ff, bool on)
    {
        double r = _fs * 1.5;
        var p = new Point(X(u), Y(v));
        c.DrawEllipse(Gfx.Black, on ? Gfx.Green15 : Gfx.Amber15, p, r, r);
        Gfx.Text(c, "ENG " + side, p.X, p.Y - _fs * 0.35, _fs * 0.7, Gfx.White, 0, true);
        Gfx.Text(c, Gfx.I(Math.Round(ff / 10) * 10), p.X, p.Y + _fs * 0.6, _fs * 0.8, on ? Gfx.Green : Gfx.Amber, 0, true);
    }
}
