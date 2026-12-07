using System;
using System.Collections.Generic;

namespace AtcSimulator.Simulation;

public enum FlightKind { Arrival, Departure, Transit }
public enum FlightPhase { Departure, Climb, Cruise, Descent, Approach, Holding, Landed, Transferred }
public enum AlertLevel { None = 0, Amber = 1, Red = 2 }
public enum EventKind { System, Info, Departure, Arrival, Level, Handoff, Weather, Hold, AlertAmber, AlertRed }

public sealed record RoutePoint(string Name, Vec2 Pos, bool IsFix);
public readonly record struct HistSample(double Time, double AltFt, double Gs, double Dist);
public sealed record SimEvent(double Time, TimeSpan Clock, EventKind Kind, string Text, int FlightId);

public sealed class Conflict
{
    public int A, B;
    public AlertLevel Level;
    public double Since, LastSeen, Lateral, Vertical, TimeToGo;
    public bool ActionIssued;
}

public sealed class Flight
{
    public const double ClimbGradient = 380;   // ft per nm
    public const double DescentGradient = 300; // ft per nm, close to a three degree path

    public int Id;
    public string Callsign = "";
    public Airline Airline = null!;
    public AircraftType Type = null!;
    public FlightKind Kind;
    public string DepCode = "", DepName = "", ArrCode = "", ArrName = "";
    public Airport? DepAirport, ArrAirport;
    public string Squawk = "";
    public string Runway = "";

    public List<RoutePoint> Route = new();
    public double[] CumDist = Array.Empty<double>();
    public double RouteLength;
    public int Leg;
    public int GateLeg = -1;

    public Vec2 Pos;
    public double Hdg, Tas, Gs, AltFt, Vs, CruiseAlt, WantAlt, StopAlt, StopUntil;
    public FlightPhase Phase = FlightPhase.Cruise;
    public double SpawnTime, NextLevelChange;

    public double HoldUntil;
    public double HoldAlt;
    public string HoldFix = "";
    public bool Deviating;
    public double DeviateSide;

    public Sector? Sector;
    public AlertLevel Alert;
    public int AlertWith = -1;

    public readonly Vec2[] Trail = new Vec2[24];
    public int TrailCount, TrailHead;
    public readonly List<HistSample> History = new();

    public bool IsHolding(double time) => HoldUntil > time;

    public void BuildDistances()
    {
        CumDist = new double[Route.Count];
        for (var i = 1; i < Route.Count; i++)
            CumDist[i] = CumDist[i - 1] + Vec2.Dist(Route[i - 1].Pos, Route[i].Pos);
        RouteLength = CumDist.Length > 0 ? CumDist[^1] : 0;
    }

    /// <summary>Track miles still to run along the planned route.</summary>
    public double Remaining
    {
        get
        {
            if (Leg >= Route.Count) return 0;
            return Vec2.Dist(Pos, Route[Leg].Pos) + (RouteLength - CumDist[Leg]);
        }
    }

    public double Flown => Math.Max(0, RouteLength - Remaining);
    public double Progress => RouteLength <= 0 ? 0 : Geo.Clamp(Flown / RouteLength, 0, 1);

    public double PlannedAlt(double dist)
    {
        var alt = CruiseAlt;
        if (DepAirport != null) alt = Math.Min(alt, DepAirport.ElevFt + dist * ClimbGradient);
        if (ArrAirport != null) alt = Math.Min(alt, ArrAirport.ElevFt + (RouteLength - dist) * DescentGradient);
        return Math.Max(0, alt);
    }

    public Vec2 PointAt(double dist)
    {
        if (Route.Count == 0) return Pos;
        if (dist <= 0) return Route[0].Pos;
        for (var i = 1; i < Route.Count; i++)
        {
            if (dist > CumDist[i]) continue;
            var seg = CumDist[i] - CumDist[i - 1];
            var t = seg <= 0 ? 0 : (dist - CumDist[i - 1]) / seg;
            return Route[i - 1].Pos + (Route[i].Pos - Route[i - 1].Pos) * t;
        }
        return Route[^1].Pos;
    }

    /// <summary>Distance along the planned route of the point on it nearest to <paramref name="pos"/>.</summary>
    public double AlongOf(Vec2 pos)
    {
        var best = double.MaxValue;
        double along = 0;
        for (var i = 1; i < Route.Count; i++)
        {
            var a = Route[i - 1].Pos;
            var d = Route[i].Pos - a;
            var len2 = Vec2.Dot(d, d);
            var u = len2 <= 0 ? 0 : Geo.Clamp(Vec2.Dot(pos - a, d) / len2, 0, 1);
            var dist = Vec2.Dist(pos, a + d * u);
            if (dist < best) { best = dist; along = CumDist[i - 1] + Math.Sqrt(len2) * u; }
        }
        return along;
    }

    public string NextFix => Leg < Route.Count ? Route[Leg].Name : "-";

    /// <summary>The level the flight is working towards, as it would be written on a strip.</summary>
    public double ClearedAlt(double time)
    {
        if (IsHolding(time)) return HoldAlt;
        if (ArrAirport != null && Phase is FlightPhase.Descent or FlightPhase.Approach)
            return Remaining < 32 ? 3000 : 10000;
        return CruiseAlt;
    }

    public void PushTrail()
    {
        Trail[TrailHead] = Pos;
        TrailHead = (TrailHead + 1) % Trail.Length;
        if (TrailCount < Trail.Length) TrailCount++;
    }

    /// <summary>Trail point n steps back (0 is the most recent).</summary>
    public Vec2 TrailAt(int n) => Trail[((TrailHead - 1 - n) % Trail.Length + Trail.Length) % Trail.Length];
}

/// <summary>One recorded radar picture, used for the playback timeline.</summary>
public sealed class Snapshot
{
    public double Time;
    public int[] Ids = Array.Empty<int>();
    public float[] X = Array.Empty<float>(), Y = Array.Empty<float>(), Alt = Array.Empty<float>(),
        Gs = Array.Empty<float>(), Hdg = Array.Empty<float>(), Vs = Array.Empty<float>();
    public byte[] Alert = Array.Empty<byte>();
    public Dictionary<int, int> Index = new();
}

public sealed record ScenarioDef(
    string Key, string Name, string Blurb, TimeSpan StartClock, int Seed, int InitialFlights,
    double ArrPerHr, double DepPerHr, double TransitPerHr, double HubDepPerHr, double MetroBias,
    int RainCells, int StormCells, bool Front, double WindFrom, double WindKt, double SlotSec,
    int ParkedAtStart, double SeedConflictEverySec)
{
    public static readonly ScenarioDef[] All =
    {
        new("NIGHT", "QUIET OVERNIGHT SECTOR", "Sparse long-haul transits and freighters. Light westerly flow.",
            new TimeSpan(2, 40, 0), 11, 10, 6, 3, 12, 4, 0.2, 2, 0, false, 285, 18, 120, 5, 1500),
        new("WAVE", "MORNING ARRIVAL WAVE", "Inbound bank converging on Valmere. Stacks build at the arrival gates.",
            new TimeSpan(6, 30, 0), 23, 34, 46, 10, 22, 14, 0.35, 3, 0, false, 265, 22, 105, 9, 520),
        new("METRO", "CONGESTED METROPOLITAN", "Three airports working at capacity inside the Valmere TMA.",
            new TimeSpan(17, 10, 0), 37, 50, 44, 34, 30, 30, 0.8, 2, 0, false, 250, 15, 92, 14, 330),
        new("STORM", "WEATHER DISRUPTION", "A squall line crosses the airspace. Deviations, holding and reduced arrival rate.",
            new TimeSpan(14, 20, 0), 53, 38, 32, 20, 26, 14, 0.4, 7, 4, true, 238, 42, 250, 10, 600),
    };
}

/// <summary>One aircraft as currently shown on the radar: live, or rebuilt from a recorded snapshot.</summary>
public struct Track
{
    public int Id;
    public Flight Info;
    public Vec2 Pos;
    public double Alt, Gs, Hdg, Vs;
    public AlertLevel Alert;
    public bool Live;
}
