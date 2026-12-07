using System;
using System.Collections.Generic;

namespace GlassCockpit.Sim;

/// <summary>Flat-earth helpers. World units are nautical miles: X east, Y north.</summary>
public static class Geo
{
    public const double D2R = Math.PI / 180.0;
    public const double R2D = 180.0 / Math.PI;
    public const double FtPerNm = 6076.12;

    public static double Wrap360(double a)
    {
        a %= 360.0;
        return a < 0 ? a + 360.0 : a;
    }

    public static double Wrap180(double a)
    {
        a = Wrap360(a);
        return a > 180.0 ? a - 360.0 : a;
    }

    public static double Bearing(double x1, double y1, double x2, double y2)
        => Wrap360(Math.Atan2(x2 - x1, y2 - y1) * R2D);

    public static double Dist(double x1, double y1, double x2, double y2)
    {
        double dx = x2 - x1, dy = y2 - y1;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}

public sealed class Waypoint
{
    public string Id = "";
    public string Name = "";
    public double X, Y;
    public bool IsAirport;
    public double Elev;
    public double RwyHdg;
    public double RwyLen = 1.3;

    /// <summary>'W' or 'S' when the airport should be snapped to that coast once terrain exists.</summary>
    public char Coast;

    /// <summary>Approach end of the landing runway.</summary>
    public (double x, double y) Threshold => (
        X - Math.Sin(RwyHdg * Geo.D2R) * RwyLen / 2,
        Y - Math.Cos(RwyHdg * Geo.D2R) * RwyLen / 2);

    public (double x, double y) FarEnd => (
        X + Math.Sin(RwyHdg * Geo.D2R) * RwyLen / 2,
        Y + Math.Cos(RwyHdg * Geo.D2R) * RwyLen / 2);
}

/// <summary>The fictional navigation database: every airport and fix is invented.</summary>
public sealed class NavData
{
    public readonly List<Waypoint> Airports = new();
    public readonly List<Waypoint> Fixes = new();
    public readonly List<Waypoint> All = new();

    public NavData()
    {
        Apt("XHAL", "HALCYON BAY", 52, 96, 45, 80, 'W');
        Apt("XMRL", "MERLE HARBOUR", 104, 24, 30, 240, 'S');
        Apt("XCRW", "CROWN POINT", 72, 176, 80, 250, 'W');
        Apt("XVRD", "VERDANT FIELD", 112, 118, 640, 40);
        Apt("XSTM", "STORMGATE", 146, 164, 2850, 10);
        Apt("XALP", "ALPENROSE", 180, 112, 5300, 150);
        Apt("XEST", "EASTMARK", 220, 66, 1450, 90);
        Apt("XNOR", "NORTHFIELD", 168, 214, 1900, 300);

        Fix("ABENO", 80, 104);
        Fix("BRILL", 96, 76);
        Fix("CORVA", 128, 96);
        Fix("DELMA", 152, 104);
        Fix("ELTON", 168, 84);
        Fix("FAROS", 198, 84);
        Fix("GALEN", 130, 140);
        Fix("HOLME", 96, 150);
        Fix("IBREX", 84, 180);
        Fix("JUNOT", 120, 190);
        Fix("KELPA", 140, 58);
        Fix("LUMEN", 176, 44);
        Fix("MIRRA", 121, 34);
        Fix("NAVON", 190, 150);
        Fix("ORLIK", 204, 112);
        Fix("PAXIM", 82, 56);

        All.AddRange(Airports);
        All.AddRange(Fixes);
    }

    /// <summary>
    /// IBREX and MIRRA are final approach fixes: once the coastal airports have been snapped
    /// to the generated shoreline they are placed on the extended runway centrelines.
    /// </summary>
    public void PlaceCentrelineFixes()
    {
        OnCentreline(Get("IBREX"), Get("XCRW"), 12);
        OnCentreline(Get("MIRRA"), Get("XMRL"), 20);
    }

    static void OnCentreline(Waypoint fix, Waypoint apt, double nm)
    {
        var (tx, ty) = apt.Threshold;
        fix.X = tx - Math.Sin(apt.RwyHdg * Geo.D2R) * nm;
        fix.Y = ty - Math.Cos(apt.RwyHdg * Geo.D2R) * nm;
    }

    void Apt(string id, string name, double x, double y, double elev, double rwy, char coast = '\0')
        => Airports.Add(new Waypoint { Id = id, Name = name, X = x, Y = y, Elev = elev, RwyHdg = rwy, IsAirport = true, Coast = coast });

    void Fix(string id, double x, double y)
        => Fixes.Add(new Waypoint { Id = id, Name = id, X = x, Y = y });

    public Waypoint Get(string id)
    {
        foreach (var w in All)
            if (w.Id == id) return w;
        throw new ArgumentException(id);
    }
}

public sealed class FlightPlan
{
    public const int Max = 8;
    public readonly List<Waypoint> Wpts = new();

    /// <summary>Index of the waypoint the aircraft is flying to.</summary>
    public int Active = 1;

    public bool HasDirect;
    public double DirX, DirY;

    /// <summary>Bumped on every edit so views can refresh derived data.</summary>
    public int Version;

    public int Count => Wpts.Count;
    public Waypoint? To => Active >= 0 && Active < Wpts.Count ? Wpts[Active] : null;

    public void Set(IEnumerable<Waypoint> w, int active)
    {
        Wpts.Clear();
        Wpts.AddRange(w);
        Active = active;
        HasDirect = false;
        Version++;
    }

    public double LegNm(int i)
        => i <= 0 || i >= Wpts.Count ? 0 : Geo.Dist(Wpts[i - 1].X, Wpts[i - 1].Y, Wpts[i].X, Wpts[i].Y);

    public double LegCourse(int i)
        => i <= 0 || i >= Wpts.Count ? 0 : Geo.Bearing(Wpts[i - 1].X, Wpts[i - 1].Y, Wpts[i].X, Wpts[i].Y);

    public double CumNm(int i)
    {
        double s = 0;
        for (int k = 1; k <= i && k < Wpts.Count; k++) s += LegNm(k);
        return s;
    }

    public double TotalNm => CumNm(Wpts.Count - 1);

    public bool Contains(Waypoint w) => Wpts.Contains(w);

    public bool Add(Waypoint w, int after)
    {
        if (Wpts.Count >= Max) return false;
        int at = Math.Clamp(after + 1, 0, Wpts.Count);
        if (at > 0 && Wpts[at - 1] == w) return false;
        if (at < Wpts.Count && Wpts[at] == w) return false;
        Wpts.Insert(at, w);
        if (at <= Active && Wpts.Count > 1) Active++;
        Version++;
        return true;
    }

    public void RemoveAt(int i)
    {
        if (i < 0 || i >= Wpts.Count) return;
        Wpts.RemoveAt(i);
        if (i < Active) Active--;
        if (i == Active) HasDirect = false;
        Active = Math.Clamp(Active, 0, Math.Max(0, Wpts.Count));
        Version++;
    }

    public void Move(int i, int dir)
    {
        int j = i + dir;
        if (i < 0 || j < 0 || i >= Wpts.Count || j >= Wpts.Count) return;
        (Wpts[i], Wpts[j]) = (Wpts[j], Wpts[i]);
        HasDirect = false;
        Version++;
    }

    public void DirectTo(int i, double fromX, double fromY)
    {
        if (i < 0 || i >= Wpts.Count) return;
        Active = i;
        HasDirect = true;
        DirX = fromX;
        DirY = fromY;
        Version++;
    }

    /// <summary>Start point of the active leg, or null when the leg starts at present position.</summary>
    public (double x, double y)? LegFrom()
    {
        if (HasDirect) return (DirX, DirY);
        if (Active > 0 && Active <= Wpts.Count) return (Wpts[Active - 1].X, Wpts[Active - 1].Y);
        return null;
    }
}
