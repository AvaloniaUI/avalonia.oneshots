using System;

namespace GlassCockpit.Sim;

public enum LatMode { Roll, Hdg, Nav, Loc }

public enum VertMode { Pitch, Alt, AltCap, Vs, Flc, Gp }

public enum TimeOfDay { Day, Dusk, Night }

public sealed class Engine
{
    public double N1 = 22, N2 = 55, Itt = 420, Ff = 300;
}

/// <summary>Simplified electrical, hydraulic and fuel-feed state shown on the systems page.</summary>
public sealed class AircraftSystems
{
    public bool GenL = true, GenR = true, Apu, XFeed, PumpA = true, PumpB = true;

    public bool GenLOnline, GenROnline, ApuOnline, TieClosed, BusL, BusR, BusEss, OnBattery;
    public double ApuRpm, VoltsL, VoltsR, VoltsEss, AmpsL, AmpsR, AmpsApu, BattVolts = 25.4, BattAmps;
    public double PressA = 3000, PressB = 3000, QtyA = 82, QtyB = 79;

    public void Step(double dt, FlightSim s)
    {
        ApuRpm += Math.Clamp((Apu ? 100 : 0) - ApuRpm, -14 * dt, 17 * dt);
        GenLOnline = GenL && s.Eng[0].N2 > 48;
        GenROnline = GenR && s.Eng[1].N2 > 48;
        ApuOnline = ApuRpm > 95;

        TieClosed = !(GenLOnline && GenROnline) && (GenLOnline || GenROnline || ApuOnline);
        BusL = GenLOnline || (TieClosed && (GenROnline || ApuOnline));
        BusR = GenROnline || (TieClosed && (GenLOnline || ApuOnline));
        OnBattery = !BusL && !BusR;
        BusEss = true;

        double ripple = Math.Sin(s.Time * 1.7) * 0.06;
        double load = 88 + 9 * Math.Sin(s.Time * 0.23) + (s.Lights ? 14 : 0);
        VoltsL = Approach(VoltsL, BusL ? 28.1 + ripple : 0, 30 * dt);
        VoltsR = Approach(VoltsR, BusR ? 28.0 - ripple : 0, 30 * dt);
        VoltsEss = Approach(VoltsEss, OnBattery ? BattVolts - 1.1 : 27.8, 20 * dt);

        int sources = (GenLOnline ? 1 : 0) + (GenROnline ? 1 : 0) + (ApuOnline ? 1 : 0);
        double total = (BusL ? load : 0) + (BusR ? load * 0.94 : 0) + 22;
        double each = sources > 0 ? total / sources : 0;
        AmpsL = Approach(AmpsL, GenLOnline ? each : 0, 160 * dt);
        AmpsR = Approach(AmpsR, GenROnline ? each * 0.98 : 0, 160 * dt);
        AmpsApu = Approach(AmpsApu, ApuOnline ? each * 0.96 : 0, 160 * dt);
        BattAmps = Approach(BattAmps, OnBattery ? -46 : (BattVolts < 25.3 ? 18 : 3), 40 * dt);
        BattVolts = Math.Clamp(BattVolts + (OnBattery ? -0.004 : 0.01) * dt, 21.5, 25.4);

        bool a = PumpA && s.Eng[0].N2 > 40, b = PumpB && s.Eng[1].N2 > 40;
        PressA = Approach(PressA, a ? 3010 + 14 * Math.Sin(s.Time * 2.1) : 0, (a ? 900 : 190) * dt);
        PressB = Approach(PressB, b ? 2990 + 14 * Math.Sin(s.Time * 1.9 + 1) : 0, (b ? 900 : 190) * dt);

        if (XFeed)
        {
            double diff = s.FuelL - s.FuelR;
            double move = Math.Clamp(diff * 0.05, -1.6, 1.6) * dt;
            s.FuelL -= move;
            s.FuelR += move;
        }
    }

    static double Approach(double v, double target, double maxStep)
        => v + Math.Clamp(target - v, -maxStep, maxStep);
}

/// <summary>
/// The whole synthetic flight: a point-mass aircraft, twin engines, wind and turbulence,
/// a flight director, an autopilot that follows it and an autothrottle.
/// It is an illustration of how the instruments relate, not a certified flight model.
/// </summary>
public sealed class FlightSim
{
    public readonly NavData Nav = new();
    public readonly Terrain Terrain;
    public readonly FlightPlan Plan = new();
    public readonly AircraftSystems Sys = new();
    public readonly Engine[] Eng = { new(), new() };

    // Aircraft state
    public double X, Y, Alt, Ias, Heading, Pitch, Roll, Vs;
    public double Tas, Gs, Track, Mach, Fpa, Aoa, IasAccel, TurnRate, RadarAlt, GroundElev, Oat, Slip;
    double _pitch, _roll;

    // Flight guidance
    public bool ApOn, FdOn, AtOn, AprArmed;
    public LatMode Lat;
    public VertMode Vert;
    public double SelHdg, SelAlt, SelIas, SelVs;
    public double FdPitch, FdRoll, ManPitch, ManRoll, Throttle;
    public double LatChangedT = -99, VertChangedT = -99, AtChangedT = -99, ApChangedT = -99, ApDisconnectT = -99;
    double _holdAlt, _selAltChangedT = -99;
    public bool AtThrustMode;

    // Navigation solution
    public double Xte, Course, DistToGo, EteSec;
    public bool HasNav, LocValid;
    public double LocDev, GpDev, LocCourse, ThrDist;
    bool _boundaryTurn;

    // Environment and simulation control
    public double FuelL, FuelR, WindDir, WindSpd, Turb, VisNm = 40;
    public TimeOfDay Tod;
    public bool Lights;
    public bool Paused;
    public double Rate = 1, Time;
    public int Scenario;
    public string Message = "";
    public double MessageUntil;
    public bool TerrainWarn;

    public const double Vmo = 335, Vmin = 112;

    public static readonly string[] ScenarioNames =
    {
        "MOUNTAIN CRUISE", "DEPARTURE CLIMB", "COASTAL DESCENT", "TURBULENCE", "DUSK APPROACH",
    };

    public FlightSim()
    {
        Terrain = new Terrain(Nav);
        LoadScenario(0);
    }

    public double BasePitch => _pitch;
    public double BaseRoll => _roll;

    // ------------------------------------------------------------------ scenarios

    public void LoadScenario(int n)
    {
        Scenario = n;
        Time = 0;
        Paused = false;
        Message = "";
        TerrainWarn = false;
        _boundaryTurn = false;
        ApOn = FdOn = AtOn = true;
        AprArmed = false;
        AtThrustMode = false;
        Turb = 0.04;
        VisNm = 45;
        Tod = TimeOfDay.Day;
        FuelL = 2650;
        FuelR = 2610;
        SelVs = 0;
        Sys.GenL = Sys.GenR = Sys.PumpA = Sys.PumpB = true;
        Sys.Apu = Sys.XFeed = false;

        Waypoint W(string id) => Nav.Get(id);

        switch (n)
        {
            default:
            {
                // Cruise eastbound across the main range.
                Plan.Set(new[] { W("XHAL"), W("ABENO"), W("CORVA"), W("DELMA"), W("ORLIK"), W("XEST") }, 3);
                var c = W("CORVA");
                var d = W("DELMA");
                double crs = Geo.Bearing(c.X, c.Y, d.X, d.Y);
                Place(c.X + Math.Sin(crs * Geo.D2R) * 3, c.Y + Math.Cos(crs * Geo.D2R) * 3, 26000, 272, crs);
                SelAlt = 26000;
                SelIas = 272;
                Lat = LatMode.Nav;
                Vert = VertMode.Alt;
                WindDir = 255;
                WindSpd = 46;
                break;
            }
            case 1:
            {
                // Airborne off Halcyon Bay, climbing out towards the mountains.
                var a = W("XHAL");
                Plan.Set(new[] { a, W("BRILL"), W("KELPA"), W("LUMEN"), W("XEST") }, 1);
                var (ex, ey) = a.FarEnd;
                double h = a.RwyHdg * Geo.D2R;
                Place(ex + Math.Sin(h) * 2.4, ey + Math.Cos(h) * 2.4, a.Elev + 1700, 188, a.RwyHdg);
                SelAlt = 17000;
                SelIas = 250;
                Lat = LatMode.Nav;
                Vert = VertMode.Flc;
                WindDir = 240;
                WindSpd = 18;
                FuelL = 2880;
                FuelR = 2880;
                break;
            }
            case 2:
            {
                // Descending out of the high country for the south coast.
                var e = W("ELTON");
                var k = W("KELPA");
                Plan.Set(new[] { W("XALP"), e, k, W("MIRRA"), W("XMRL") }, 2);
                double crs = Geo.Bearing(e.X, e.Y, k.X, k.Y);
                Place(e.X + Math.Sin(crs * Geo.D2R) * 6, e.Y + Math.Cos(crs * Geo.D2R) * 6, 19000, 262, crs);
                SelAlt = 4000;
                SelIas = 250;
                SelVs = -1800;
                Lat = LatMode.Nav;
                Vert = VertMode.Vs;
                AprArmed = true;
                WindDir = 200;
                WindSpd = 22;
                FuelL = 1480;
                FuelR = 1440;
                break;
            }
            case 3:
            {
                // Mechanical turbulence in the lee of the hills.
                var hme = W("HOLME");
                var g = W("GALEN");
                Plan.Set(new[] { W("XCRW"), hme, g, W("XSTM"), W("NAVON") }, 2);
                double crs = Geo.Bearing(hme.X, hme.Y, g.X, g.Y);
                Place(hme.X + Math.Sin(crs * Geo.D2R) * 4, hme.Y + Math.Cos(crs * Geo.D2R) * 4, 14000, 240, crs);
                SelAlt = 14000;
                SelIas = 240;
                Lat = LatMode.Nav;
                Vert = VertMode.Alt;
                WindDir = 290;
                WindSpd = 58;
                Turb = 0.75;
                VisNm = 14;
                FuelL = 2100;
                FuelR = 2060;
                break;
            }
            case 4:
            {
                // Established on final for Crown Point as the light goes.
                var a = W("XCRW");
                Plan.Set(new[] { W("JUNOT"), W("IBREX"), a }, 2);
                var (tx, ty) = a.Threshold;
                double back = (a.RwyHdg + 180) * Geo.D2R;
                Place(tx + Math.Sin(back) * 15, ty + Math.Cos(back) * 15, a.Elev + 3900, 172, a.RwyHdg);
                SelAlt = Math.Round((a.Elev + 3900) / 100) * 100;
                Alt = SelAlt;
                SelIas = 142;
                Lat = LatMode.Loc;
                Vert = VertMode.Alt;
                AprArmed = true;
                WindDir = 230;
                WindSpd = 12;
                Tod = TimeOfDay.Dusk;
                VisNm = 28;
                FuelL = 980;
                FuelR = 1010;
                break;
            }
        }

        SelHdg = Math.Round(Heading);
        _holdAlt = Vert == VertMode.Alt ? Alt : SelAlt;
        _roll = Roll = ManRoll = FdRoll = 0;
        Lights = Tod != TimeOfDay.Day;
        UpdateAir();
        // Start each scenario in trim: flight path first, then the pitch that produces it.
        Fpa = Vert == VertMode.Vs ? Math.Asin(SelVs / (Tas * 101.27)) * Geo.R2D : Vert == VertMode.Flc ? 6.5 : 0;
        _pitch = Pitch = ManPitch = FdPitch = Fpa + Aoa;
        Throttle = Vert == VertMode.Flc ? 0.94 : TrimThrottle(0);
        foreach (var e in Eng) e.N1 = 22 + 78 * Throttle;
        LatChangedT = VertChangedT = AtChangedT = ApChangedT = ApDisconnectT = -99;
        _selAltChangedT = -99;
        Vs = 0;
        for (int i = 0; i < 12; i++) StepOnce(0.02);
    }

    void Place(double x, double y, double alt, double ias, double hdg)
    {
        X = x;
        Y = y;
        Alt = alt;
        Ias = ias;
        Heading = Geo.Wrap360(hdg);
    }

    // ------------------------------------------------------------------ crew inputs

    public void Say(string msg)
    {
        Message = msg;
        MessageUntil = Time + 7;
    }

    void SetLat(LatMode m)
    {
        if (Lat == m) return;
        Lat = m;
        LatChangedT = Time;
    }

    void SetVert(VertMode m)
    {
        if (Vert == m) return;
        Vert = m;
        VertChangedT = Time;
    }

    public void ToggleAp()
    {
        ApOn = !ApOn;
        ApChangedT = Time;
        if (ApOn) FdOn = true;
        else ApDisconnectT = Time;
        ManPitch = _pitch;
        ManRoll = Math.Abs(_roll) < 4 ? 0 : _roll;
    }

    public void DisconnectAp()
    {
        if (ApOn) ToggleAp();
    }

    public void ToggleFd()
    {
        if (ApOn) return;
        FdOn = !FdOn;
    }

    public void ToggleAt()
    {
        AtOn = !AtOn;
        AtChangedT = Time;
    }

    public void PressHdg()
    {
        if (Lat == LatMode.Hdg)
        {
            ManRoll = Math.Abs(_roll) < 4 ? 0 : _roll;
            SetLat(LatMode.Roll);
        }
        else SetLat(LatMode.Hdg);
    }

    public void PressNav()
    {
        if (Lat == LatMode.Nav)
        {
            SelHdg = Math.Round(Heading);
            SetLat(LatMode.Hdg);
        }
        else if (Plan.To != null) SetLat(LatMode.Nav);
        else Say("NO ACTIVE WAYPOINT");
    }

    public void PressApr()
    {
        if (AprArmed)
        {
            AprArmed = false;
            if (Lat == LatMode.Loc) SetLat(LatMode.Hdg);
            if (Vert == VertMode.Gp) HoldPresentAltitude();
            return;
        }
        if (Plan.Count == 0 || !Plan.Wpts[^1].IsAirport)
        {
            Say("NO DESTINATION AIRPORT IN PLAN");
            return;
        }
        AprArmed = true;
    }

    void HoldPresentAltitude()
    {
        _holdAlt = Alt + Vs / 60 * 2.5;
        SetVert(VertMode.Alt);
        VertChangedT = Time;
    }

    public void PressAlt()
    {
        if (Vert == VertMode.Alt)
        {
            ManPitch = _pitch;
            SetVert(VertMode.Pitch);
        }
        else HoldPresentAltitude();
    }

    public void PressVs()
    {
        if (Vert == VertMode.Vs)
        {
            ManPitch = _pitch;
            SetVert(VertMode.Pitch);
        }
        else
        {
            SelVs = Math.Round(Vs / 100) * 100;
            SetVert(VertMode.Vs);
        }
    }

    public void PressFlc()
    {
        if (Vert == VertMode.Flc)
        {
            ManPitch = _pitch;
            SetVert(VertMode.Pitch);
        }
        else SetVert(VertMode.Flc);
    }

    public void StepSelHdg(int steps)
    {
        SelHdg = Geo.Wrap360(Math.Round(SelHdg) + steps);
        // Simplified: moving the bug away from a tracked route hands lateral control to heading select.
        if (Lat == LatMode.Nav || Lat == LatMode.Roll) SetLat(LatMode.Hdg);
    }

    public void SyncHdg()
    {
        SelHdg = Math.Round(Heading) % 360;
    }

    public void StepSelAlt(int steps)
    {
        SelAlt = Math.Clamp(Math.Round(SelAlt / 100) * 100 + steps * 100, 0, 45000);
        _selAltChangedT = Time;
    }

    public void StepSelIas(int steps)
    {
        SelIas = Math.Clamp(Math.Round(SelIas) + steps, 120, 330);
    }

    public void StepSelVs(int steps)
    {
        if (Vert != VertMode.Vs)
        {
            SelVs = Math.Round(Vs / 100) * 100;
            SetVert(VertMode.Vs);
        }
        SelVs = Math.Clamp(SelVs + steps * 100, -6000, 6000);
    }

    public void SetManualAttitude(double pitch, double roll)
    {
        DisconnectAp();
        ManPitch = pitch;
        ManRoll = roll;
    }

    public void SetManualThrottle(double t)
    {
        Throttle = Math.Clamp(t, 0, 1);
        if (AtOn) ToggleAt();
    }

    public void DirectTo(Waypoint w)
    {
        int i = Plan.Wpts.IndexOf(w);
        if (i < 0)
        {
            if (!Plan.Add(w, Math.Max(0, Plan.Active - 1)))
            {
                Say("FLIGHT PLAN FULL");
                return;
            }
            i = Plan.Wpts.IndexOf(w);
        }
        Plan.DirectTo(i, X, Y);
        SetLat(LatMode.Nav);
        Say("DIRECT TO " + w.Id);
    }

    // ------------------------------------------------------------------ integration

    public void Step(double realDt)
    {
        if (Paused) return;
        double dt = Math.Min(realDt, 0.1) * Rate;
        int n = Math.Max(1, (int)Math.Ceiling(dt / 0.04));
        double h = dt / n;
        for (int i = 0; i < n; i++) StepOnce(h);
    }

    static double Wave(double t, double a, double b, double c)
        => (Math.Sin(t * a) + Math.Sin(t * b + 1.3) + Math.Sin(t * c + 2.1)) / 3.0;

    double ThrustLapse => Math.Clamp(1 - Alt / 62000, 0.25, 1);

    double DragOverWeight()
    {
        double q = Ias / 250;
        q *= q;
        double flaps = Math.Clamp((185 - Ias) / 45, 0, 1);
        return 0.030 + 0.050 * q + 0.012 / Math.Max(q, 0.12) + 0.03 * flaps;
    }

    /// <summary>Lever position that holds speed at the given flight path angle.</summary>
    double TrimThrottle(double accelKtS)
    {
        double need = DragOverWeight() + Math.Sin(Fpa * Geo.D2R) + accelKtS / 19.05;
        double frac = Math.Clamp(need / (0.30 * ThrustLapse), 0, 1);
        return Math.Pow(frac, 1 / 1.25);
    }

    void UpdateAir()
    {
        Oat = Math.Max(-56.5, 15 - 1.98 * Alt / 1000);
        Tas = Ias * (1 + Alt / 1000 * 0.0168);
        Mach = Tas / (661.5 * Math.Sqrt((273.15 + Oat) / 288.15));
        double flaps = Math.Clamp((185 - Ias) / 45, 0, 1);
        Aoa = Math.Clamp(0.6 + 2.2 * (250 / Ias) * (250 / Ias) - 3 * flaps, -1, 14);
    }

    void StepOnce(double dt)
    {
        Time += dt;
        UpdateAir();
        UpdateNavSolution();
        Guidance(dt);

        // Attitude: the autopilot flies the flight director; otherwise the pilot's targets apply.
        double tgtRoll = ApOn ? FdRoll : ManRoll;
        double tgtPitch = ApOn ? FdPitch : ManPitch;
        _roll += Math.Clamp((tgtRoll - _roll) * 2.2, -9, 9) * dt;
        _pitch += Math.Clamp((tgtPitch - _pitch) * 1.7, -3.2, 3.2) * dt;
        _roll = Math.Clamp(_roll, -45, 45);
        _pitch = Math.Clamp(_pitch, -15, 20);
        if (ApOn)
        {
            ManPitch = _pitch;
            ManRoll = _roll;
        }

        double t = Time;
        Roll = _roll + Turb * 5.5 * Wave(t, 1.9, 3.1, 0.83);
        Pitch = _pitch + Turb * 1.5 * Wave(t, 2.3, 1.1, 3.7);
        Slip = Turb * 0.8 * Wave(t, 2.9, 1.7, 0.6) + Math.Clamp((tgtRoll - _roll) * 0.02, -0.4, 0.4);

        Fpa = Math.Clamp(Pitch - Aoa, -14, 16);
        Vs = Tas * 101.27 * Math.Sin(Fpa * Geo.D2R) + Turb * 320 * Wave(t, 1.4, 2.6, 0.5);

        // Engines follow the lever with spool lag; thrust follows N1.
        bool fuel = FuelL + FuelR > 1;
        for (int i = 0; i < 2; i++)
        {
            var e = Eng[i];
            double target = fuel ? 22 + 78 * Throttle - (i == 1 ? 0.35 : 0) : 6;
            double tau = target > e.N1 ? 1.7 + i * 0.12 : 2.3;
            e.N1 += (target - e.N1) * Math.Min(1, dt / tau);
            double f = Math.Clamp((e.N1 - 22) / 78, 0, 1);
            e.N2 = 52 + 47.5 * Math.Pow(f, 0.55) + i * 0.3;
            double ittTarget = 392 + 448 * Math.Pow(f, 1.2) - Alt * 0.0011 + (target - e.N1) * 2.4 + i * 6;
            e.Itt += (ittTarget - e.Itt) * Math.Min(1, dt / 1.2);
            e.Ff = (230 + 1720 * Math.Pow(f, 1.4)) * (0.45 + 0.55 * ThrustLapse) * (i == 1 ? 0.99 : 1);
            double burn = e.Ff * dt / 3600;
            if (i == 0) FuelL = Math.Max(0, FuelL - burn);
            else FuelR = Math.Max(0, FuelR - burn);
        }
        double n1 = (Eng[0].N1 + Eng[1].N1) / 2;
        double thrustFrac = Math.Pow(Math.Clamp((n1 - 22) / 78, 0, 1), 1.25);
        double tw = 0.30 * thrustFrac * ThrustLapse;

        IasAccel = 19.05 * (tw - DragOverWeight() - Math.Sin(Fpa * Geo.D2R));
        Ias = Math.Clamp(Ias + IasAccel * dt + Turb * 2.2 * Wave(t, 3.3, 1.9, 0.7) * dt * 3, 95, 365);

        TurnRate = 1091 * Math.Tan(Roll * Geo.D2R) / Math.Max(Tas, 90);
        Heading = Geo.Wrap360(Heading + TurnRate * dt);

        double wd = WindDir * Geo.D2R, hd = Heading * Geo.D2R;
        double ve = Tas * Math.Sin(hd) - WindSpd * Math.Sin(wd);
        double vn = Tas * Math.Cos(hd) - WindSpd * Math.Cos(wd);
        Gs = Math.Sqrt(ve * ve + vn * vn);
        Track = Geo.Wrap360(Math.Atan2(ve, vn) * Geo.R2D);
        X += ve * dt / 3600;
        Y += vn * dt / 3600;
        Alt += Vs * dt / 60;

        GroundElev = Terrain.Ground(X, Y);
        RadarAlt = Alt - GroundElev;
        if (RadarAlt < 35)
        {
            Alt = GroundElev + 35;
            RadarAlt = 35;
            _pitch = Math.Max(_pitch, Aoa + 1.5);
        }
        bool onApproach = Vert == VertMode.Gp || (Lat == LatMode.Loc && ThrDist < 6);
        double ahead = Terrain.Ground(X + ve / 3600 * 45, Y + vn / 3600 * 45);
        TerrainWarn = !onApproach && (RadarAlt < 700 && Vs < -400 || Alt + Vs * 0.75 < ahead + 300);

        Sys.Step(dt, this);
        Boundary();
    }

    void Boundary()
    {
        const double edge = 14;
        bool outside = X < edge || Y < edge || X > Terrain.World - edge || Y > Terrain.World - edge;
        if (outside && !_boundaryTurn)
        {
            _boundaryTurn = true;
            SelHdg = Math.Round(Geo.Bearing(X, Y, Terrain.World / 2, Terrain.World / 2));
            SetLat(LatMode.Hdg);
            Say("SIM AREA BOUNDARY - TURNING BACK");
        }
        else if (!outside && X > 30 && Y > 30 && X < Terrain.World - 30 && Y < Terrain.World - 30)
        {
            _boundaryTurn = false;
        }
    }

    // ------------------------------------------------------------------ navigation

    void UpdateNavSolution()
    {
        // Active flight-plan leg.
        var to = Plan.To;
        HasNav = to != null;
        if (to != null)
        {
            var from = Plan.LegFrom();
            if (from == null)
            {
                Plan.DirectTo(Plan.Active, X, Y);
                from = (X, Y);
            }
            double fx = from.Value.x, fy = from.Value.y;
            double legLen = Geo.Dist(fx, fy, to.X, to.Y);
            Course = legLen > 0.2 ? Geo.Bearing(fx, fy, to.X, to.Y) : Geo.Bearing(X, Y, to.X, to.Y);
            double c = Course * Geo.D2R;
            double vx = X - fx, vy = Y - fy;
            Xte = vx * Math.Cos(c) - vy * Math.Sin(c);
            double along = vx * Math.Sin(c) + vy * Math.Cos(c);
            DistToGo = Geo.Dist(X, Y, to.X, to.Y);
            EteSec = Gs > 40 ? DistToGo / Gs * 3600 : 0;

            bool last = Plan.Active >= Plan.Count - 1;
            double anticipate = last ? 0.4 : 0.7 + Gs / 520;
            if (Lat == LatMode.Nav && (legLen - along < anticipate || DistToGo < 0.5))
            {
                Plan.Active++;
                Plan.HasDirect = false;
                Plan.Version++;
                if (Plan.To == null)
                {
                    SelHdg = Math.Round(Heading);
                    SetLat(LatMode.Hdg);
                    Say("END OF ROUTE - HEADING HOLD");
                }
            }
        }

        // Approach guidance to the destination runway.
        LocValid = false;
        if (Plan.Count > 0 && Plan.Wpts[^1].IsAirport)
        {
            var a = Plan.Wpts[^1];
            var (tx, ty) = a.Threshold;
            double c = a.RwyHdg * Geo.D2R;
            double vx = X - tx, vy = Y - ty;
            LocDev = vx * Math.Cos(c) - vy * Math.Sin(c);
            ThrDist = -(vx * Math.Sin(c) + vy * Math.Cos(c));
            LocCourse = a.RwyHdg;
            GpDev = Alt - (a.Elev + 50 + ThrDist * 318.4);
            LocValid = ThrDist > 0 && ThrDist < 32 && Math.Abs(LocDev) < ThrDist * 0.45 + 1;

            if (AprArmed && LocValid)
            {
                if (Lat != LatMode.Loc && Math.Abs(LocDev) < 2.2 && Math.Abs(Geo.Wrap180(Track - a.RwyHdg)) < 100)
                    SetLat(LatMode.Loc);
                if (Lat == LatMode.Loc && Vert != VertMode.Gp && ThrDist < 17 && GpDev > -130)
                    SetVert(VertMode.Gp);
                if (Vert == VertMode.Gp && (ThrDist < 0.3 || RadarAlt < 70))
                    GoAround(a);
            }
        }
    }

    void GoAround(Waypoint a)
    {
        AprArmed = false;
        SelHdg = a.RwyHdg;
        SetLat(LatMode.Hdg);
        SelAlt = Math.Ceiling((a.Elev + 4000) / 500) * 500;
        SelIas = 200;
        _holdAlt = SelAlt;
        SetVert(VertMode.Flc);
        Say("MINIMUMS - GO AROUND");
    }

    double RollForCourse(double course, double xte, double interceptPerNm)
    {
        double desired = course - Math.Clamp(xte * interceptPerNm, -42, 42);
        return Math.Clamp(Geo.Wrap180(desired - Track) * 1.5, -27, 27);
    }

    void Guidance(double dt)
    {
        // Lateral
        double roll;
        switch (Lat)
        {
            case LatMode.Hdg:
                roll = Math.Clamp(Geo.Wrap180(SelHdg - Heading) * 1.4, -27, 27);
                break;
            case LatMode.Nav when HasNav:
                roll = RollForCourse(Course, Xte, 26);
                break;
            case LatMode.Loc:
                roll = RollForCourse(LocCourse, LocDev, 55);
                break;
            default:
                roll = Math.Clamp(ManRoll, -35, 35);
                break;
        }
        FdRoll += Math.Clamp(roll - FdRoll, -14 * dt, 14 * dt);

        // Vertical: each mode yields a flight path angle, converted to pitch through angle of attack.
        double n1 = (Eng[0].N1 + Eng[1].N1) / 2;
        double tw = 0.30 * Math.Pow(Math.Clamp((n1 - 22) / 78, 0, 1), 1.25) * ThrustLapse;
        double dw = DragOverWeight();
        double v = Math.Max(Tas, 100) * 101.27;
        double fpa;

        if ((Vert == VertMode.Alt || Vert == VertMode.AltCap) && Math.Abs(SelAlt - _holdAlt) >= 100
            && _selAltChangedT > VertChangedT && Time - _selAltChangedT > 1.1)
        {
            // Simplified: a new selected altitude starts a level change on its own.
            SetVert(VertMode.Flc);
        }
        if (Vert is VertMode.Vs or VertMode.Flc)
        {
            double err = SelAlt - Alt;
            bool towards = err * Vs > 0 || (Vert == VertMode.Flc && Math.Abs(err) < 60);
            if (towards && Math.Abs(err) < Math.Max(220, Math.Abs(Vs) * 0.17))
            {
                _holdAlt = SelAlt;
                SetVert(VertMode.AltCap);
            }
        }

        switch (Vert)
        {
            case VertMode.Alt:
            case VertMode.AltCap:
            {
                double err = _holdAlt - Alt;
                double vs = Math.Clamp(err * 7.5, -1500, 1500);
                fpa = Math.Asin(Math.Clamp(vs / v, -0.25, 0.25)) * Geo.R2D;
                if (Vert == VertMode.AltCap && Math.Abs(err) < 30 && Math.Abs(Vs) < 220) SetVert(VertMode.Alt);
                break;
            }
            case VertMode.Vs:
                fpa = Math.Asin(Math.Clamp(SelVs / v, -0.3, 0.3)) * Geo.R2D;
                break;
            case VertMode.Flc:
            {
                double accel = Math.Clamp((SelIas - Ias) * 0.12, -1.3, 1.3);
                fpa = Math.Asin(Math.Clamp(tw - dw - accel / 19.05, -0.2, 0.26)) * Geo.R2D;
                fpa = SelAlt >= Alt ? Math.Max(fpa, 0.3) : Math.Min(fpa, -0.3);
                break;
            }
            case VertMode.Gp:
            {
                double vs = -Gs * 5.31 + Math.Clamp(-GpDev * 8, -900, 700);
                fpa = Math.Asin(Math.Clamp(vs / v, -0.2, 0.1)) * Geo.R2D;
                break;
            }
            default:
                fpa = ManPitch - Aoa;
                break;
        }
        // Low-speed protection: never command a climb the engines cannot sustain.
        if (Vert != VertMode.Pitch && Ias < 128)
            fpa = Math.Min(fpa, Math.Asin(Math.Clamp(tw - dw, -0.2, 0.2)) * Geo.R2D - 1);

        double pitch = Math.Clamp(fpa + Aoa, -12, 18);
        FdPitch += Math.Clamp(pitch - FdPitch, -4 * dt, 4 * dt);

        // Autothrottle
        if (AtOn)
        {
            double target;
            AtThrustMode = Vert == VertMode.Flc;
            if (AtThrustMode) target = SelAlt >= Alt ? 0.94 : 0.03;
            else
            {
                double accel = Math.Clamp((SelIas - Ias) * 0.17, -1.6, 1.6);
                double need = dw + Math.Sin((_pitch - Aoa) * Geo.D2R) + accel / 19.05;
                target = Math.Pow(Math.Clamp(need / (0.30 * ThrustLapse), 0, 1), 1 / 1.25);
            }
            Throttle += Math.Clamp(target - Throttle, -0.24 * dt, 0.24 * dt);
        }
        else AtThrustMode = false;
    }

    // ------------------------------------------------------------------ annunciations

    public string LatLabel => Lat switch
    {
        LatMode.Hdg => "HDG",
        LatMode.Nav => "NAV",
        LatMode.Loc => "LOC",
        _ => "ROL",
    };

    public string VertLabel => Vert switch
    {
        VertMode.Alt => "ALT",
        VertMode.AltCap => "ALTS",
        VertMode.Vs => "VS",
        VertMode.Flc => "FLC",
        VertMode.Gp => "GP",
        _ => "PIT",
    };

    public string AtLabel => !AtOn ? "" : AtThrustMode ? "THR" : "SPD";

    public string ArmedLabel
    {
        get
        {
            string s = "";
            if (AprArmed && Lat != LatMode.Loc) s = "LOC";
            if (AprArmed && Vert != VertMode.Gp) s += (s.Length > 0 ? " " : "") + "GP";
            else if (Vert is VertMode.Vs or VertMode.Flc) s += (s.Length > 0 ? " " : "") + "ALTS";
            return s;
        }
    }

    /// <summary>Distance flown along the planned route, for the vertical profile.</summary>
    public double AlongRouteNm
    {
        get
        {
            if (Plan.Count < 2) return 0;
            int i = Math.Clamp(Plan.Active, 0, Plan.Count - 1);
            var w = Plan.Wpts[i];
            double d = Plan.CumNm(i) - Geo.Dist(X, Y, w.X, w.Y);
            if (Plan.Active >= Plan.Count) d = Plan.TotalNm;
            return Math.Clamp(d, 0, Plan.TotalNm);
        }
    }
}
