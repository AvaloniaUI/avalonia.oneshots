using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using RefineryConsole.Models;

namespace RefineryConsole.Simulation;

/// <summary>
/// Builds the fictional "Tessel Point" refinery: areas, equipment, measurement tags and pipe routes.
/// Every number here is illustrative and invented for the demonstration.
/// </summary>
public sealed class PlantBuilder
{
    private readonly Plant _p = new();

    public static Plant Build() => new PlantBuilder().Run();

    // ---------------------------------------------------------------- helpers

    private Area A(string id, string name, string rio, double x, double y, double w, double h)
    {
        var a = new Area { Id = id, Name = name, Rio = rio, Bounds = new Rect(x, y, w, h) };
        _p.Areas.Add(a);
        return a;
    }

    private Equipment E(Area a, string id, EqType type, string name, double x, double y, double w, double h,
        char side = 'R', bool major = false)
    {
        var e = new Equipment
        {
            Id = id, Name = name, Type = type, Area = a, Bounds = new Rect(x, y, w, h), LabelSide = side, Major = major
        };
        a.Equipment.Add(e);
        _p.Equipment.Add(e);
        _p.Eq[id] = e;
        return e;
    }

    private Tag T(Equipment e, string id, TagKind kind, string desc, string unit, double @base, double noise,
        string fmt = "0.0", double gain = double.NaN, double off = double.NaN, double? hi = null, double? hihi = null,
        double? lo = null, bool derived = false, bool hidden = false, double lag = 0.18)
    {
        if (double.IsNaN(gain))
            gain = kind switch
            {
                TagKind.Flow => 1.0, TagKind.Temperature => 0.04, TagKind.Pressure => 0.12, TagKind.Speed => 0.1,
                TagKind.Vibration => 0.15, TagKind.Current => 0.6, _ => 0
            };
        if (double.IsNaN(off))
            off = kind switch
            {
                TagKind.Flow => 0, TagKind.Speed => 0, TagKind.Current => 0, TagKind.Vibration => 0.1,
                TagKind.Pressure => @base * 0.15, TagKind.Temperature => 30, _ => @base
            };
        var t = new Tag
        {
            Id = id, Description = desc, Unit = unit, Kind = kind, Eq = e, Format = fmt, Base = @base, Noise = noise,
            Gain = gain, Off = off, Hi = hi, HiHi = hihi, Lo = lo, Derived = derived, Hidden = hidden, Lag = lag
        };
        t.Value = t.Smooth = @base;
        e.Tags.Add(t);
        _p.Tags.Add(t);
        _p.Tag[id] = t;
        return t;
    }

    private sealed class Route
    {
        private readonly List<Point> _pts = new();
        public Route(Point start) => _pts.Add(start);
        private Point Last => _pts[^1];
        public Route H(double x) { _pts.Add(new Point(x, Last.Y)); return this; }
        public Route V(double y) { _pts.Add(new Point(Last.X, y)); return this; }
        /// <summary>Arrive horizontally: move vertically to the target row, then across.</summary>
        public Route ToH(Point q)
        {
            if (Math.Abs(Last.Y - q.Y) > 0.01) _pts.Add(new Point(Last.X, q.Y));
            _pts.Add(q);
            return this;
        }
        /// <summary>Arrive vertically: move across to the target column, then up or down.</summary>
        public Route ToV(Point q)
        {
            if (Math.Abs(Last.X - q.X) > 0.01) _pts.Add(new Point(q.X, Last.Y));
            _pts.Add(q);
            return this;
        }
        public Point[] Done() => _pts.ToArray();
    }

    private static Route From(Point p) => new(p);
    private static Route From(double x, double y) => new(new Point(x, y));

    private int _pipeNo;

    private void P(Fluid fluid, Tag? flow, double nominal, Equipment? from, Equipment? to, Route r, bool minor = false)
    {
        var pts = r.Done();
        var pipe = new Pipe
        {
            Id = $"L-{++_pipeNo:000}", Fluid = fluid, Points = pts, FlowTag = flow, Nominal = nominal, From = from, To = to,
            Minor = minor
        };
        var cum = new double[pts.Length];
        double minX = pts[0].X, maxX = pts[0].X, minY = pts[0].Y, maxY = pts[0].Y;
        for (int i = 1; i < pts.Length; i++)
        {
            cum[i] = cum[i - 1] + Math.Abs(pts[i].X - pts[i - 1].X) + Math.Abs(pts[i].Y - pts[i - 1].Y);
            minX = Math.Min(minX, pts[i].X); maxX = Math.Max(maxX, pts[i].X);
            minY = Math.Min(minY, pts[i].Y); maxY = Math.Max(maxY, pts[i].Y);
        }
        pipe.Cum = cum;
        pipe.Length = cum[^1];
        pipe.Bounds = new Rect(minX, minY, maxX - minX, maxY - minY);
        _p.Pipes.Add(pipe);
    }

    private void Off(double x, double y, string text, bool right = true) =>
        _p.Connectors.Add(new OffPage { At = new Point(x, y), Text = text, PointsRight = right });

    // ---------------------------------------------------------------- plant

    private Plant Run()
    {
        var a1 = A("A100", "CRUDE PREHEAT & DESALTING", "RIO-1", 80, 110, 800, 1000);
        var a2 = A("A200", "ATMOSPHERIC DISTILLATION", "RIO-2", 940, 110, 1000, 1000);
        var a3 = A("A300", "VACUUM DISTILLATION", "RIO-3", 2000, 110, 700, 1000);
        var a4 = A("A400", "CATALYTIC CRACKING", "RIO-4", 2760, 110, 800, 1000);
        var a5 = A("A500", "NAPHTHA HYDROTREATING", "RIO-5", 3620, 110, 700, 1000);
        var a6 = A("A600", "UTILITIES & FLARE", "RIO-6", 3140, 1330, 1180, 800);
        var a7 = A("A700", "TANK FARM & DISPATCH", "RIO-7", 80, 1330, 3000, 800);

        // ---- A100 crude preheat
        var p101a = E(a1, "P-101A", EqType.Pump, "Crude charge pump A", 140, 880, 64, 64, 'T');
        var p101b = E(a1, "P-101B", EqType.Pump, "Crude charge pump B", 140, 1010, 64, 64, 'T');
        var e101 = E(a1, "E-101", EqType.Exchanger, "Crude / kerosene exchanger", 300, 884, 160, 56, 'B');
        var e102 = E(a1, "E-102", EqType.Exchanger, "Crude / diesel exchanger", 300, 740, 160, 56, 'B');
        var d101 = E(a1, "D-101", EqType.Desalter, "Electrostatic desalter", 270, 570, 250, 84, 'B', true);
        var e103 = E(a1, "E-103", EqType.Exchanger, "Crude / residue exchanger", 300, 420, 160, 56, 'T');
        var h101 = E(a1, "H-101", EqType.Heater, "Crude charge heater", 600, 330, 200, 360, 'B', true);
        p101b.State = p101b.DefaultState = EqState.Standby;
        p101b.RunFactor = 0;

        var fi101 = T(p101a, "FI-101", TagKind.Flow, "Crude charge flow", "m³/h", 620, 3.5, "0", hi: 690, lo: 440);
        fi101.Gate = () => Math.Max(p101a.RunFactor, p101b.RunFactor);
        T(p101a, "PI-101", TagKind.Pressure, "Pump A discharge pressure", "bar", 18.5, 0.08, "0.0");
        T(p101a, "II-101", TagKind.Current, "Pump A motor current", "A", 212, 1.4, "0");
        var fx101a = T(p101a, "FX-101A", TagKind.Flow, "Pump A flow", "m³/h", 620, 2, "0", hidden: true);
        T(p101b, "PI-102", TagKind.Pressure, "Pump B discharge pressure", "bar", 18.4, 0.08, "0.0");
        T(p101b, "II-102", TagKind.Current, "Pump B motor current", "A", 214, 1.4, "0");
        var fx101b = T(p101b, "FX-101B", TagKind.Flow, "Pump B flow", "m³/h", 620, 2, "0", hidden: true);
        T(e101, "TI-101", TagKind.Temperature, "Crude outlet temperature", "°C", 96, 0.4);
        T(e102, "TI-102", TagKind.Temperature, "Crude outlet temperature", "°C", 148, 0.5);
        T(d101, "TI-103", TagKind.Temperature, "Desalter temperature", "°C", 132, 0.4);
        T(d101, "PI-103", TagKind.Pressure, "Desalter pressure", "bar", 11.2, 0.05);
        T(d101, "LI-103", TagKind.Level, "Interface level", "%", 46, 0.6, hi: 70, lo: 25);
        T(e103, "TI-104", TagKind.Temperature, "Crude outlet temperature", "°C", 228, 0.6);
        T(h101, "TI-105", TagKind.Temperature, "Coil outlet temperature", "°C", 358, 0.7, hi: 366, hihi: 374);
        T(h101, "FI-105", TagKind.Flow, "Fuel gas flow", "Nm³/h", 3900, 22, "0");
        T(h101, "TI-106", TagKind.Temperature, "Stack temperature", "°C", 412, 1.2, "0");
        T(h101, "AI-105", TagKind.Analysis, "Excess oxygen", "%", 3.1, 0.06);

        // ---- A200 atmospheric distillation
        var c201 = E(a2, "C-201", EqType.Tower, "Atmospheric column", 1040, 250, 130, 790, 'L', true);
        var ac201 = E(a2, "AC-201", EqType.AirCooler, "Overhead air condenser", 1260, 190, 240, 70, 'B');
        var v201 = E(a2, "V-201", EqType.Drum, "Overhead reflux drum", 1580, 330, 210, 80, 'B');
        var p201 = E(a2, "P-201", EqType.Pump, "Reflux pump", 1420, 450, 60, 60, 'T');
        var c202 = E(a2, "C-202", EqType.Stripper, "Kerosene stripper", 1400, 560, 70, 230, 'R');
        var c203 = E(a2, "C-203", EqType.Stripper, "Diesel stripper", 1260, 720, 70, 230, 'R');
        var e201 = E(a2, "E-201", EqType.Exchanger, "Kerosene rundown cooler", 1560, 560, 150, 54, 'T');
        var e202 = E(a2, "E-202", EqType.Exchanger, "Diesel rundown cooler", 1720, 700, 150, 54, 'B');
        var p203 = E(a2, "P-203", EqType.Pump, "Atmospheric residue pump", 1200, 1045, 60, 60, 'T');

        T(c201, "TI-201", TagKind.Temperature, "Overhead temperature", "°C", 118, 0.5, hi: 128, hihi: 136);
        T(c201, "PI-201", TagKind.Pressure, "Overhead pressure", "bar", 1.62, 0.012, "0.00", hi: 1.95, hihi: 2.2);
        var ti202 = T(c201, "TI-202", TagKind.Temperature, "Flash zone temperature", "°C", 352, 0.6);
        T(c201, "TI-203", TagKind.Temperature, "Bottoms temperature", "°C", 344, 0.6);
        T(c201, "LI-201", TagKind.Level, "Bottoms level", "%", 52, 0.7, hi: 78, lo: 22);
        T(ac201, "TI-204", TagKind.Temperature, "Condenser outlet temperature", "°C", 46, 0.4);
        T(ac201, "SI-204", TagKind.Speed, "Fan speed", "%", 72, 0.5, "0");
        T(v201, "LI-202", TagKind.Level, "Drum level", "%", 48, 0.8, hi: 80, lo: 18);
        T(v201, "PI-202", TagKind.Pressure, "Drum pressure", "bar", 1.31, 0.01, "0.00");
        var fi202 = T(v201, "FI-202", TagKind.Flow, "Naphtha product flow", "m³/h", 112, 0.9);
        var fi201 = T(p201, "FI-201", TagKind.Flow, "Reflux flow", "m³/h", 210, 1.6, "0");
        T(p201, "PI-204", TagKind.Pressure, "Reflux pump discharge", "bar", 6.4, 0.04);
        T(c202, "TI-205", TagKind.Temperature, "Stripper bottoms temperature", "°C", 196, 0.5);
        T(c203, "TI-208", TagKind.Temperature, "Stripper bottoms temperature", "°C", 268, 0.6);
        T(e201, "TI-206", TagKind.Temperature, "Kerosene rundown temperature", "°C", 42, 0.3, hi: 55);
        var fi203 = T(e201, "FI-203", TagKind.Flow, "Kerosene rundown flow", "m³/h", 74, 0.6);
        T(e202, "TI-207", TagKind.Temperature, "Diesel rundown temperature", "°C", 48, 0.3, hi: 60, hihi: 72);
        var fi204 = T(e202, "FI-204", TagKind.Flow, "Diesel rundown flow", "m³/h", 136, 1.0);
        var fi205 = T(p203, "FI-205", TagKind.Flow, "Atmospheric residue flow", "m³/h", 279, 1.8, "0");
        T(p203, "PI-205", TagKind.Pressure, "Residue pump discharge", "bar", 9.4, 0.05);

        // ---- A300 vacuum distillation
        var h301 = E(a3, "H-301", EqType.Heater, "Vacuum charge heater", 2050, 620, 180, 330, 'B', true);
        var c301 = E(a3, "C-301", EqType.Tower, "Vacuum column", 2330, 250, 180, 700, 'L', true);
        var j301 = E(a3, "J-301", EqType.Ejector, "Vacuum ejector set", 2540, 175, 130, 60, 'B');
        var p301 = E(a3, "P-301", EqType.Pump, "Vacuum gas oil pump", 2590, 560, 60, 60, 'T');
        var p302 = E(a3, "P-302", EqType.Pump, "Vacuum residue pump", 2590, 980, 60, 60, 'T');

        T(h301, "TI-301", TagKind.Temperature, "Coil outlet temperature", "°C", 398, 0.7, hi: 408, hihi: 416);
        T(h301, "FI-301", TagKind.Flow, "Fuel gas flow", "Nm³/h", 2100, 14, "0");
        T(c301, "PI-301", TagKind.Pressure, "Top pressure (absolute)", "mbar", 42, 0.5, "0", gain: 0.05, off: 42, hi: 60, hihi: 80);
        T(c301, "TI-302", TagKind.Temperature, "Top temperature", "°C", 82, 0.4);
        T(c301, "TI-303", TagKind.Temperature, "Flash zone temperature", "°C", 388, 0.6);
        T(c301, "LI-301", TagKind.Level, "Bottoms level", "%", 52, 0.7, hi: 78, lo: 22);
        T(j301, "PI-302", TagKind.Pressure, "Motive steam pressure", "bar", 10.5, 0.05, off: 10.5);
        var fi302 = T(p301, "FI-302", TagKind.Flow, "Vacuum gas oil flow", "m³/h", 164, 1.2, "0");
        T(p301, "PI-303", TagKind.Pressure, "VGO pump discharge", "bar", 12.8, 0.06);
        var fi303 = T(p302, "FI-303", TagKind.Flow, "Vacuum residue flow", "m³/h", 108, 0.9, "0");
        T(p302, "TI-304", TagKind.Temperature, "Residue rundown temperature", "°C", 172, 0.6);

        // ---- A400 catalytic cracking
        var r401 = E(a4, "R-401", EqType.Reactor, "Riser reactor", 2830, 260, 120, 520, 'L', true);
        var r402 = E(a4, "R-402", EqType.Regenerator, "Catalyst regenerator", 3010, 470, 170, 330, 'T', true);
        var k402 = E(a4, "K-402", EqType.Compressor, "Main air blower", 3020, 920, 130, 84, 'B');
        var c401 = E(a4, "C-401", EqType.Tower, "Main fractionator", 3230, 250, 120, 720, 'R', true);
        var ac401 = E(a4, "AC-401", EqType.AirCooler, "Fractionator overhead condenser", 3350, 180, 170, 60, 'R');
        var v401 = E(a4, "V-401", EqType.Drum, "Overhead receiver", 3360, 330, 150, 70, 'B');
        var k401 = E(a4, "K-401", EqType.Compressor, "Wet gas compressor", 3400, 470, 130, 84, 'B', true);

        var ti401 = T(r401, "TI-401", TagKind.Temperature, "Riser outlet temperature", "°C", 521, 0.8, hi: 532, hihi: 540);
        T(r401, "PI-401", TagKind.Pressure, "Reactor pressure", "bar", 2.10, 0.012, "0.00");
        T(r402, "TI-402", TagKind.Temperature, "Dense bed temperature", "°C", 698, 1.0, "0", hi: 715, hihi: 730);
        T(r402, "PI-402", TagKind.Pressure, "Regenerator pressure", "bar", 2.42, 0.012, "0.00");
        var fi402 = T(k402, "FI-402", TagKind.Flow, "Combustion air flow", "kNm³/h", 41.2, 0.25);
        T(k402, "SI-402", TagKind.Speed, "Blower speed", "rpm", 5420, 9, "0");
        T(c401, "TI-403", TagKind.Temperature, "Overhead temperature", "°C", 132, 0.5);
        T(c401, "LI-403", TagKind.Level, "Bottoms level", "%", 48, 0.7, hi: 78, lo: 22);
        var fi403 = T(c401, "FI-403", TagKind.Flow, "Cracked gasoline flow", "m³/h", 82, 0.7);
        var fi405 = T(c401, "FI-405", TagKind.Flow, "Slurry oil flow", "m³/h", 18, 0.25);
        T(ac401, "TI-404", TagKind.Temperature, "Condenser outlet temperature", "°C", 44, 0.4);
        T(v401, "PI-403", TagKind.Pressure, "Receiver pressure", "bar", 1.20, 0.012, "0.00", off: 1.2, hi: 1.8, hihi: 2.4);
        T(v401, "LI-404", TagKind.Level, "Receiver level", "%", 50, 0.8);
        T(k401, "VI-401", TagKind.Vibration, "Shaft vibration", "mm/s", 2.1, 0.06, "0.0", hi: 4.5, hihi: 7.1);
        T(k401, "TI-405", TagKind.Temperature, "Thrust bearing temperature", "°C", 68, 0.3, hi: 85, hihi: 98);
        T(k401, "PI-404", TagKind.Pressure, "Discharge pressure", "bar", 14.6, 0.06);
        T(k401, "SI-401", TagKind.Speed, "Compressor speed", "rpm", 9850, 12, "0");
        var fi404 = T(k401, "FI-404", TagKind.Flow, "LPG to storage", "m³/h", 31, 0.3);

        // ---- A500 naphtha hydrotreating
        var e501 = E(a5, "E-501", EqType.Exchanger, "Feed / effluent exchanger", 3680, 860, 150, 54, 'B');
        var h501 = E(a5, "H-501", EqType.Heater, "Hydrotreater charge heater", 3680, 480, 170, 300, 'T', true);
        var r501 = E(a5, "R-501", EqType.Reactor, "Hydrotreating reactor", 3930, 280, 100, 480, 'R', true);
        var v501 = E(a5, "V-501", EqType.Drum, "High pressure separator", 4070, 500, 160, 70, 'T');
        var k501 = E(a5, "K-501", EqType.Compressor, "Recycle gas compressor", 4085, 300, 130, 84, 'R');
        var c501 = E(a5, "C-501", EqType.Stripper, "Stabiliser column", 4230, 640, 70, 400, 'L');

        var fi207 = T(e501, "FI-207", TagKind.Flow, "Naphtha feed flow", "m³/h", 100, 0.8);
        T(e501, "TI-504", TagKind.Temperature, "Preheat outlet temperature", "°C", 246, 0.6);
        T(h501, "TI-501", TagKind.Temperature, "Coil outlet temperature", "°C", 338, 0.6, hi: 348);
        T(h501, "FI-503", TagKind.Flow, "Fuel gas flow", "Nm³/h", 860, 8, "0");
        var ti502 = T(r501, "TI-502", TagKind.Temperature, "Catalyst bed temperature", "°C", 352, 0.6, hi: 364, hihi: 372);
        T(r501, "PI-501", TagKind.Pressure, "Reactor inlet pressure", "bar", 31.5, 0.08);
        T(r501, "PDI-501", TagKind.Pressure, "Bed differential pressure", "bar", 1.8, 0.02, "0.00", hi: 2.6);
        T(v501, "PI-502", TagKind.Pressure, "Separator pressure", "bar", 28.4, 0.07);
        T(v501, "LI-501", TagKind.Level, "Separator level", "%", 50, 0.8, hi: 82, lo: 16);
        var fi501 = T(k501, "FI-501", TagKind.Flow, "Recycle gas flow", "kNm³/h", 24.6, 0.18);
        T(k501, "PI-503", TagKind.Pressure, "Recycle discharge pressure", "bar", 34.0, 0.08);
        T(k501, "VI-501", TagKind.Vibration, "Shaft vibration", "mm/s", 1.8, 0.05, "0.0", hi: 4.5, hihi: 7.1);
        T(c501, "TI-503", TagKind.Temperature, "Stabiliser top temperature", "°C", 78, 0.4);
        T(c501, "PI-504", TagKind.Pressure, "Stabiliser pressure", "bar", 8.2, 0.04);
        var fi502 = T(c501, "FI-502", TagKind.Flow, "Treated gasoline flow", "m³/h", 96, 0.8);

        // ---- A600 utilities and flare
        var ct601 = E(a6, "CT-601", EqType.CoolingTower, "Cooling tower", 3200, 1450, 400, 220, 'B', true);
        var p601a = E(a6, "P-601A", EqType.Pump, "Cooling water pump A", 3260, 1760, 60, 60, 'B');
        var p601b = E(a6, "P-601B", EqType.Pump, "Cooling water pump B", 3380, 1760, 60, 60, 'B');
        var b601 = E(a6, "B-601", EqType.Boiler, "Steam boiler", 3700, 1440, 220, 210, 'R', true);
        var v601 = E(a6, "V-601", EqType.Drum, "Deaerator", 3700, 1740, 190, 70, 'B');
        var k601 = E(a6, "K-601", EqType.Compressor, "Instrument air compressor", 3720, 1930, 130, 84, 'B');
        var v602 = E(a6, "V-602", EqType.Drum, "Flare knock-out drum", 3990, 1520, 170, 70, 'T');
        var fl601 = E(a6, "FL-601", EqType.Flare, "Elevated flare", 4200, 1640, 70, 440, 'R', true);
        p601b.State = p601b.DefaultState = EqState.Standby;
        p601b.RunFactor = 0;

        T(ct601, "TI-601", TagKind.Temperature, "Cooling water supply", "°C", 27.5, 0.15, gain: 0.02, off: 24, hi: 31);
        T(ct601, "TI-602", TagKind.Temperature, "Cooling water return", "°C", 38.2, 0.2, gain: 0.08, off: 26);
        T(ct601, "LI-601", TagKind.Level, "Basin level", "%", 71, 0.4, lo: 40);
        var fi601 = T(p601a, "FI-601", TagKind.Flow, "Cooling water flow", "m³/h", 5400, 18, "0", gain: 0.1);
        fi601.Gate = () => Math.Max(p601a.RunFactor, p601b.RunFactor);
        T(p601a, "PI-605", TagKind.Pressure, "Pump A discharge", "bar", 4.8, 0.03);
        var fx601a = T(p601a, "FX-601A", TagKind.Flow, "Pump A flow", "m³/h", 5400, 10, "0", gain: 0.1, hidden: true);
        T(p601b, "PI-606", TagKind.Pressure, "Pump B discharge", "bar", 4.8, 0.03);
        var fx601b = T(p601b, "FX-601B", TagKind.Flow, "Pump B flow", "m³/h", 5400, 10, "0", gain: 0.1, hidden: true);
        var pi601 = T(b601, "PI-601", TagKind.Pressure, "Steam header pressure", "bar", 42.0, 0.1, off: 42, lo: 38);
        var fi602 = T(b601, "FI-602", TagKind.Flow, "Steam production", "t/h", 58, 0.5, gain: 0.5);
        T(b601, "TI-603", TagKind.Temperature, "Stack temperature", "°C", 182, 0.8, "0");
        T(b601, "LI-602", TagKind.Level, "Steam drum level", "%", 50, 0.9, hi: 75, lo: 25);
        T(v601, "TI-604", TagKind.Temperature, "Feed water temperature", "°C", 105, 0.3, off: 105);
        T(v601, "LI-604", TagKind.Level, "Deaerator level", "%", 62, 0.6);
        var fi605 = T(k601, "FI-605", TagKind.Flow, "Instrument air flow", "Nm³/h", 1450, 9, "0", gain: 0.05);
        T(k601, "PI-603", TagKind.Pressure, "Instrument air header", "bar", 7.4, 0.03, lo: 6.2);
        T(v602, "LI-603", TagKind.Level, "Knock-out drum level", "%", 12, 0.3, hi: 50);
        var fi604 = T(fl601, "FI-604", TagKind.Flow, "Flare gas flow", "kNm³/h", 0.4, 0.03, "0.0", gain: 0, off: 0.4, hi: 4.0);
        T(fl601, "TI-605", TagKind.Temperature, "Pilot flame temperature", "°C", 640, 4, "0", gain: 0, off: 640, lo: 300);

        // ---- A700 tank farm
        var tk701 = Tank(a7, "TK-701", "Crude tank A", "CRUDE OIL", Fluid.Crude, 150, 1440, 9000, 0.62, 38, false);
        var tk702 = Tank(a7, "TK-702", "Crude tank B", "CRUDE OIL", Fluid.Crude, 150, 1790, 9000, 0.41, 36, false);
        var tk703 = Tank(a7, "TK-703", "Naphtha tank", "NAPHTHA", Fluid.Naphtha, 630, 1440, 1500, 0.55, 29, false);
        var tk704 = Tank(a7, "TK-704", "Treated gasoline tank", "GASOLINE 95", Fluid.Gasoline, 630, 1790, 3000, 0.47, 30, false);
        var tk705 = Tank(a7, "TK-705", "Cracked gasoline tank", "GASOLINE BLENDSTOCK", Fluid.Gasoline, 1110, 1440, 2800, 0.58, 33, false);
        var tk709 = Tank(a7, "TK-709", "Fuel oil tank", "FUEL OIL", Fluid.Residue, 1110, 1790, 3800, 0.52, 74, false);
        var tk706 = Tank(a7, "TK-706", "Kerosene tank", "JET KEROSENE", Fluid.Kerosene, 1590, 1440, 2400, 0.44, 34, false);
        var tk712 = Tank(a7, "TK-712", "Slop tank", "SLOP OIL", Fluid.Slop, 1590, 1790, 1200, 0.23, 31, false);
        var tk707 = Tank(a7, "TK-707", "Diesel tank A", "DIESEL", Fluid.Diesel, 2070, 1440, 3600, 0.36, 37, false);
        var tk708 = Tank(a7, "TK-708", "Diesel tank B", "DIESEL", Fluid.Diesel, 2070, 1790, 3600, 0.71, 35, false);
        var tk710 = Tank(a7, "TK-710", "LPG sphere A", "LPG", Fluid.Lpg, 2550, 1440, 1200, 0.39, 21, true);
        var tk711 = Tank(a7, "TK-711", "LPG sphere B", "LPG", Fluid.Lpg, 2550, 1790, 1200, 0.66, 21, true);
        tk702.Tank!.Filling = false; tk708.Tank!.Filling = false; tk711.Tank!.Filling = false;
        var p701 = E(a7, "P-701", EqType.Pump, "Road and rail loading pump", 2860, 1620, 60, 60, 'T');
        var p702 = E(a7, "P-702", EqType.Pump, "Marine loading pump", 2860, 1900, 60, 60, 'T');
        var fi701 = T(p701, "FI-701", TagKind.Flow, "Road and rail loading flow", "m³/h", 0, 0, "0", derived: true);
        T(p701, "PI-701", TagKind.Pressure, "Loading pump discharge", "bar", 6.2, 0.04);
        var fi702 = T(p702, "FI-702", TagKind.Flow, "Marine loading flow", "m³/h", 0, 0, "0", derived: true);
        T(p702, "PI-702", TagKind.Pressure, "Marine pump discharge", "bar", 8.6, 0.05);

        a1.KeyTag = fi101; a2.KeyTag = ti202; a3.KeyTag = _p.Tag["PI-301"]; a4.KeyTag = ti401; a5.KeyTag = ti502;
        a6.KeyTag = pi601;

        // ---------------------------------------------------------------- pipes

        // crude from storage to the charge pumps
        P(Fluid.Crude, tk701.Tank!.OutTag, 620, tk701, null, From(tk701.R(0.9)).H(400));
        P(Fluid.Crude, tk702.Tank!.OutTag, 620, tk702, null, From(tk702.R(0.9)).H(400).V(tk701.R(0.9).Y));
        P(Fluid.Crude, fi101, 620, null, p101a, From(400, tk701.R(0.9).Y).V(1290).H(110).V(1042));
        P(Fluid.Crude, fx101a, 620, null, p101a, From(110, 1042).ToH(p101a.L()));
        P(Fluid.Crude, fx101b, 620, null, p101b, From(110, 1042).ToH(p101b.L()));
        P(Fluid.Crude, fx101a, 620, p101a, e101, From(p101a.R()).H(240));
        P(Fluid.Crude, fx101b, 620, p101b, e101, From(p101b.R()).H(240).V(p101a.R().Y));
        P(Fluid.Crude, fi101, 620, null, e101, From(240, p101a.R().Y).ToH(e101.L()));
        P(Fluid.Crude, fi101, 620, e101, e102, From(e101.R()).H(500).ToH(e102.R()));
        P(Fluid.Crude, fi101, 620, e102, d101, From(e102.L()).H(250).ToH(d101.L()));
        P(Fluid.Crude, fi101, 620, d101, e103, From(d101.R()).H(560).ToH(e103.R()));
        P(Fluid.Crude, fi101, 620, e103, h101, From(e103.L()).H(250).V(260).H(575).ToH(h101.L(0.25)));
        P(Fluid.Crude, fi101, 620, h101, c201, From(h101.R(0.7)).H(900).ToH(c201.L(0.72)));

        // atmospheric column overhead and reflux
        P(Fluid.Gas, fi201, 210, c201, ac201, From(c201.T()).V(225).ToH(ac201.L()));
        P(Fluid.Naphtha, fi201, 210, ac201, v201, From(ac201.R()).ToV(v201.T()));
        P(Fluid.Naphtha, fi201, 210, v201, p201, From(v201.B(0.3)).V(480).ToH(p201.R()));
        P(Fluid.Naphtha, fi201, 210, p201, c201, From(p201.L()).H(1220).ToH(c201.R(0.06)));
        P(Fluid.Gas, fi604, 0.4, v201, null, From(v201.T(0.8)).V(70), true);
        P(Fluid.Naphtha, fi202, 112, v201, null, From(v201.R()).H(1880).V(1150));
        P(Fluid.Naphtha, fi207, 100, v201, e501, From(1880, 1150).H(3650).ToH(e501.L()));
        P(Fluid.Naphtha, tk703.Tank!.InTag, 12, null, tk703, From(1880, 1150).ToV(tk703.T(0.25)));

        // side draws
        P(Fluid.Kerosene, fi203, 74, c201, c202, From(c201.R(0.36)).ToV(c202.T()));
        P(Fluid.Kerosene, fi203, 74, c202, e201, From(c202.B()).V(815).H(1530).ToH(e201.L()));
        P(Fluid.Kerosene, fi203, 74, e201, tk706, From(e201.R()).H(1900).V(1190).ToV(tk706.T(0.25)));
        P(Fluid.Diesel, fi204, 136, c201, c203, From(c201.R(0.52)).ToV(c203.T()));
        P(Fluid.Diesel, fi204, 136, c203, e202, From(c203.B()).V(985).H(1690).ToH(e202.L()));
        P(Fluid.Diesel, fi204, 136, e202, null, From(e202.R()).H(1920).V(1230).H(2030));
        P(Fluid.Diesel, tk707.Tank!.InTag, 136, null, tk707, From(2030, 1230).ToV(tk707.T(0.25)));
        P(Fluid.Diesel, tk708.Tank!.InTag, 136, null, tk708, From(2030, 1230).V(1740).ToV(tk708.T(0.25)));

        // atmospheric residue to the vacuum unit
        P(Fluid.Residue, fi205, 279, c201, p203, From(c201.B()).ToH(p203.L()));
        P(Fluid.Residue, fi205, 279, p203, h301, From(p203.R()).H(2020).ToH(h301.L()));
        P(Fluid.Residue, fi205, 279, h301, c301, From(h301.R(0.47)).ToH(c301.L(0.75)));
        P(Fluid.Gas, fi604, 0.4, c301, j301, From(c301.T()).V(205).ToH(j301.L()), true);
        P(Fluid.Gas, fi604, 0.4, j301, null, From(j301.R()).H(2685).V(70), true);
        P(Fluid.Vgo, fi302, 164, c301, p301, From(c301.R(0.486)).ToH(p301.L()));
        P(Fluid.Vgo, fi302, 164, p301, r401, From(p301.R()).H(2730).V(830).ToV(r401.B()));
        P(Fluid.Residue, fi303, 108, c301, p302, From(c301.B()).ToH(p302.L()));
        P(Fluid.Residue, fi303, 108, p302, tk709, From(p302.R()).H(2680).V(1270).H(1070).V(1740).ToV(tk709.T(0.25)));

        // catalytic cracker
        P(Fluid.Gas, fi302, 164, r401, c401, From(r401.T()).V(215).H(3200).ToH(c401.L(0.83)));
        P(Fluid.Catalyst, fi302, 164, r401, r402, From(r401.R(0.6)).ToH(r402.L(0.309)), true);
        P(Fluid.Catalyst, fi302, 164, r402, r401, From(r402.L(0.8)).ToH(r401.R(0.9115)), true);
        P(Fluid.Air, fi402, 41.2, k402, r402, From(k402.T()).ToV(r402.B(0.44)));
        P(Fluid.Gas, fi404, 31, c401, ac401, From(c401.T()).V(210).ToH(ac401.L()));
        P(Fluid.Gas, fi404, 31, ac401, v401, From(ac401.B()).ToV(v401.T()));
        P(Fluid.Gas, fi404, 31, v401, k401, From(v401.R()).H(3540).ToH(k401.R()));
        P(Fluid.Lpg, fi404, 31, k401, null, From(k401.L()).H(3375).V(1210).H(2635));
        P(Fluid.Lpg, tk710.Tank!.InTag, 31, null, tk710, From(2635, 1210).ToV(tk710.T()));
        P(Fluid.Lpg, tk711.Tank!.InTag, 31, null, tk711, From(2635, 1210).H(2510).V(1740).ToV(tk711.T()));
        P(Fluid.Gasoline, fi403, 82, c401, tk705, From(c401.R(0.54)).H(3545).V(1170).ToV(tk705.T(0.25)));
        P(Fluid.Residue, fi405, 18, c401, tk709, From(c401.B()).V(1270).H(2680));

        // hydrotreater
        P(Fluid.Naphtha, fi207, 100, e501, h501, From(e501.R()).H(3880).ToH(h501.R(0.5)));
        P(Fluid.Naphtha, fi207, 100, h501, r501, From(h501.R(0.2)).H(3905).V(250).ToV(r501.T()));
        P(Fluid.Naphtha, fi207, 100, r501, v501, From(r501.B()).V(800).H(4050).ToH(v501.L()));
        P(Fluid.Hydrogen, fi501, 24.6, v501, k501, From(v501.T()).ToV(k501.B()));
        P(Fluid.Hydrogen, fi501, 24.6, k501, e501, From(k501.T()).V(205).H(3650).V(e501.L().Y));
        P(Fluid.Gasoline, fi502, 96, v501, c501, From(v501.B()).ToH(c501.L(0.4)));
        P(Fluid.Gas, fi604, 0.4, c501, null, From(c501.T()).V(70), true);
        P(Fluid.Gasoline, fi502, 96, c501, tk704, From(c501.B()).V(1130).H(590).V(1740).ToV(tk704.T(0.25)));

        // flare header
        P(Fluid.Gas, fi604, 0.4, null, v602, From(1748, 70).H(4360).ToH(v602.R()));
        P(Fluid.Gas, fi604, 0.4, v602, fl601, From(v602.B()).ToH(fl601.L(0.9)));

        // utilities
        P(Fluid.Water, fx601a, 5400, ct601, p601a, From(ct601.B(0.225)).ToV(p601a.T()));
        P(Fluid.Water, fx601b, 5400, ct601, p601b, From(ct601.B(0.525)).ToV(p601b.T()));
        P(Fluid.Water, fx601b, 5400, p601b, null, From(p601b.B()).V(1880).H(p601a.B().X));
        P(Fluid.Water, fx601a, 5400, p601a, null, From(p601a.B()).V(1880));
        P(Fluid.Water, fi601, 5400, null, null, From(p601a.B().X, 1880).H(3165));
        P(Fluid.Water, fi601, 5400, null, ct601, From(3165, ct601.L(0.227).Y).ToH(ct601.L(0.227)));
        P(Fluid.Steam, fi602, 58, b601, null, From(b601.T()).V(1395).H(3950));
        P(Fluid.Water, fi602, 58, v601, b601, From(v601.T()).ToV(b601.B(0.432)));
        P(Fluid.Air, fi605, 1450, k601, null, From(k601.R()).H(3940));

        // tank farm receipts
        var imp1 = tk701.Tank!.InTag; var imp2 = tk702.Tank!.InTag;
        P(Fluid.Crude, imp1, 600, null, tk701, From(144, 1412).ToV(tk701.T(0.25)));
        P(Fluid.Crude, imp2, 600, null, tk702, From(120, 1412).V(1740).ToV(tk702.T(0.25)));
        P(Fluid.Slop, tk712.Tank!.InTag, 30, null, tk712, From(1545, 1740).ToV(tk712.T(0.25)));

        // dispatch headers
        foreach (var t in new[] { tk703, tk705, tk706, tk707 })
            P(Fluid.Naphtha, t.Tank!.OutTag, 300, t, p701, From(t.R(0.9)).H(t.Bounds.Right + 30).V(1720));
        P(Fluid.Lpg, tk710.Tank!.OutTag, 90, tk710, p701, From(tk710.B()).V(1720));
        P(Fluid.Naphtha, fi701, 400, null, p701, From(860, 1720).H(2820).ToH(p701.L()));
        P(Fluid.Naphtha, fi701, 400, p701, null, From(p701.R()).H(3030));
        foreach (var t in new[] { tk704, tk709, tk712, tk708 })
            P(Fluid.Naphtha, t.Tank!.OutTag, 300, t, p702, From(t.R(0.9)).H(t.Bounds.Right + 30).V(2070));
        P(Fluid.Lpg, tk711.Tank!.OutTag, 90, tk711, p702, From(tk711.B()).V(2070));
        P(Fluid.Naphtha, fi702, 400, null, p702, From(860, 2070).H(2820).ToH(p702.L()));
        P(Fluid.Naphtha, fi702, 400, p702, null, From(p702.R()).H(3030));

        Off(144, 1412, "CRUDE IMPORT", false);
        Off(1545, 1740, "SLOP HEADER", false);
        Off(3030, 1650, "ROAD / RAIL LOADING");
        Off(3030, 1930, "MARINE JETTY");
        Off(3165, 1880, "CWS TO UNITS", false);
        Off(3165, ct601.L(0.227).Y, "CWR", false);
        Off(3950, 1395, "HP STEAM TO UNITS");
        Off(3940, k601.R().Y, "INSTRUMENT AIR");

        foreach (var e in _p.Equipment) Describe(e);
        return _p;
    }

    private Equipment Tank(Area a, string id, string name, string product, Fluid fluid, double x, double y,
        double capacity, double level, double temp, bool sphere)
    {
        var e = sphere
            ? E(a, id, EqType.Sphere, name, x, y, 170, 190, 'B', true)
            : E(a, id, EqType.Tank, name, x, y, 200, 230, 'B', true);
        var n = id[3..];
        var info = new TankInfo { Product = product, Fluid = fluid, Capacity = capacity, Level = level };
        info.LevelTag = T(e, $"LI-{n}", TagKind.Level, "Tank level", "%", level * 100, 0, "0.0", derived: true, hi: 90, hihi: 96, lo: 8);
        info.TempTag = T(e, $"TI-{n}", TagKind.Temperature, "Bulk temperature", "°C", temp, 0.08, gain: 0, off: temp);
        info.InTag = T(e, $"FI-{n}A", TagKind.Flow, "Receipt flow", "m³/h", 0, 0, "0", derived: true);
        info.OutTag = T(e, $"FI-{n}B", TagKind.Flow, "Dispatch flow", "m³/h", 0, 0, "0", derived: true);
        e.Tank = info;
        return e;
    }

    // ---------------------------------------------------------------- fictional data sheets

    private static readonly string[] Works =
    {
        "Preventive inspection", "Vibration survey", "Lubrication service", "Instrument loop calibration",
        "Thickness survey", "Relief valve bench test", "Thermographic survey", "Gasket replacement",
        "Coupling alignment check", "Insulation repair"
    };

    private void Describe(Equipment e)
    {
        int seed = 17;
        foreach (char ch in e.Id) seed = seed * 31 + ch;
        var rng = new Random(seed);
        double D(double a, double b, int dec = 1) => Math.Round(a + rng.NextDouble() * (b - a), dec);
        void S(string k, string v) => e.Specs.Add(new SpecItem { Key = k, Value = v });
        string F(double v, string fmt = "0.0") => v.ToString(fmt, System.Globalization.CultureInfo.InvariantCulture);

        S("Service", e.Name);
        switch (e.Type)
        {
            case EqType.Tower:
            case EqType.Stripper:
                S("Shell diameter", F(D(1.6, 5.2)) + " m");
                S("Tangent height", F(D(14, 48), "0") + " m");
                S("Internals", rng.Next(18, 46) + " valve trays");
                S("Design pressure", F(D(3, 6)) + " bar");
                break;
            case EqType.Heater:
                S("Configuration", "Vertical cylindrical, 4 pass");
                S("Fired duty", F(D(18, 64), "0") + " MW");
                S("Burners", rng.Next(8, 20) + " low-NOx");
                S("Coil material", "9Cr-1Mo");
                break;
            case EqType.Exchanger:
                S("Type", "Shell and tube, floating head");
                S("Surface area", F(D(180, 620), "0") + " m²");
                S("Tubes", rng.Next(420, 980) + " × 6.1 m");
                S("Duty", F(D(4, 19)) + " MW");
                break;
            case EqType.Drum:
            case EqType.Desalter:
                S("Orientation", "Horizontal");
                S("Diameter × length", F(D(2.2, 3.8)) + " × " + F(D(7, 16)) + " m");
                S("Design pressure", F(D(6, 38), "0") + " bar");
                if (e.Type == EqType.Desalter) S("Grids", "2 × 16 kV electrostatic");
                break;
            case EqType.Reactor:
            case EqType.Regenerator:
                S("Shell diameter", F(D(2.4, 7.5)) + " m");
                S("Lining", "Refractory, 125 mm");
                S("Catalyst inventory", F(D(40, 260), "0") + " t");
                S("Design temperature", F(D(420, 760), "0") + " °C");
                break;
            case EqType.Pump:
                S("Type", "Centrifugal, between bearings");
                S("Rated flow", F(D(120, 900), "0") + " m³/h");
                S("Differential head", F(D(90, 260), "0") + " m");
                S("Driver", F(D(110, 650), "0") + " kW motor");
                break;
            case EqType.Compressor:
                S("Type", "Centrifugal, barrel casing");
                S("Stages", rng.Next(3, 8).ToString());
                S("Driver", F(D(1.2, 8.5)) + " MW steam turbine");
                S("Seal system", "Dry gas, tandem");
                break;
            case EqType.AirCooler:
                S("Bays × fans", rng.Next(2, 5) + " × 2");
                S("Bundle", "Finned tube, 4 row");
                S("Duty", F(D(8, 26)) + " MW");
                break;
            case EqType.CoolingTower:
                S("Cells", "3, induced draft");
                S("Circulation", "5 400 m³/h");
                S("Approach", "4.5 K");
                break;
            case EqType.Tank:
                S("Roof", e.Tank!.Fluid is Fluid.Residue or Fluid.Slop ? "Fixed cone" : "External floating");
                S("Working capacity", F(e.Tank.Capacity, "0") + " m³");
                S("Diameter × height", F(D(18, 34), "0") + " × " + F(D(12, 18), "0") + " m");
                S("Product", e.Tank.Product);
                break;
            case EqType.Sphere:
                S("Working capacity", F(e.Tank!.Capacity, "0") + " m³");
                S("Diameter", F(D(12, 15)) + " m");
                S("Design pressure", "17.5 bar");
                S("Product", e.Tank.Product);
                break;
            case EqType.Flare:
                S("Stack height", "92 m");
                S("Tip", "Steam assisted, smokeless");
                S("Pilots", "3, continuous");
                break;
            case EqType.Boiler:
                S("Type", "Water tube, D-pattern");
                S("Capacity", "80 t/h at 42 bar");
                S("Fuel", "Refinery fuel gas");
                break;
            case EqType.Ejector:
                S("Stages", "3, with inter-condensers");
                S("Motive fluid", "MP steam");
                break;
        }
        S("Material", e.Type is EqType.Pump or EqType.Compressor ? "Cast steel, 12Cr trim" : "Carbon steel, clad where noted");
        S("Commissioned", (2006 + rng.Next(0, 14)).ToString());
        S("Asset class", rng.Next(0, 3) switch { 0 => "A – critical", 1 => "B – essential", _ => "C – general" });

        e.HealthBase = e.Health = D(78, 97, 0);
        e.RunHours = D(2200, 41000, 0);

        int n = rng.Next(3, 6);
        int day = rng.Next(4, 30);
        for (int i = 0; i < n; i++)
        {
            day += rng.Next(18, 95);
            var date = new DateTime(2031, 3, 14).AddDays(-day);
            e.Maintenance.Add(new MaintenanceRecord
            {
                Date = date.ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture).ToUpperInvariant(),
                Order = "WO-" + rng.Next(41000, 48900),
                Work = Works[rng.Next(Works.Length)],
                Status = i == 0 && rng.Next(3) == 0 ? "FOLLOW-UP" : "CLOSED"
            });
        }
    }
}
