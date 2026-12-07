using System;
using System.Collections.Generic;
using System.Linq;

namespace AtcSimulator.Simulation;

/// <summary>
/// The traffic simulation: generates flights, flies them along airway routes, sequences arrivals,
/// detects illustrative proximity alerts and records the radar picture for playback.
/// </summary>
public sealed class SimEngine
{
    private const double TurnRate = 2.6;
    private const int MaxFlights = 92;
    private const int MaxSnapshots = 480;
    public const double SnapshotStep = 5;

    public World World { get; } = World.Instance;
    public WeatherModel Weather { get; } = new();
    public List<Flight> Flights { get; } = new();
    public List<Conflict> Conflicts { get; } = new();
    public List<Snapshot> Snapshots { get; } = new();
    public Dictionary<int, Flight> Archive { get; } = new();
    public ScenarioDef Scenario { get; private set; } = ScenarioDef.All[1];
    public double Time { get; private set; }
    public int HandledCount { get; private set; }

    public event Action<SimEvent>? EventRaised;
    public event Action<Flight>? FlightAdded;
    public event Action<Flight>? FlightRemoved;
    public event Action<Flight>? HubLanding;

    private Random _rng = new(1);
    private int _nextId = 1;
    private readonly HashSet<string> _callsigns = new();
    private readonly Dictionary<int, Flight> _live = new();
    private readonly List<Flight> _done = new();
    private double _tSector, _tConflict, _tSnapshot, _tTrail, _tHist, _tSeed, _tRateNote;

    public TimeSpan Clock => ClockAt(Time);

    public TimeSpan ClockAt(double t)
    {
        var s = (Scenario.StartClock.TotalSeconds + t) % 86400;
        if (s < 0) s += 86400;
        return TimeSpan.FromSeconds(Math.Floor(s));
    }

    public static string Hm(TimeSpan c) => $"{c.Hours:00}:{c.Minutes:00}";
    public static string Hms(TimeSpan c) => $"{c.Hours:00}:{c.Minutes:00}:{c.Seconds:00}";

    public Flight? Find(int id) => _live.TryGetValue(id, out var f) ? f : null;

    // ───────────────────────────── lifecycle ─────────────────────────────

    public void Reset(ScenarioDef def)
    {
        Scenario = def;
        _rng = new Random(def.Seed);
        Time = 0;
        HandledCount = 0;
        _nextId = 1;
        Flights.Clear();
        Conflicts.Clear();
        Snapshots.Clear();
        Archive.Clear();
        _live.Clear();
        _callsigns.Clear();
        foreach (var a in World.Airports) a.NextSlot = 0;
        foreach (var s in World.Sectors) s.Count = 0;
        _tSector = _tConflict = _tSnapshot = _tTrail = _tHist = _tRateNote = 0;
        _tSeed = def.SeedConflictEverySec * 0.35;

        Weather.Configure(def.WindFrom, def.WindKt, def.RainCells, def.StormCells, def.Front, _rng);
        Raise(EventKind.System, $"SCENARIO LOADED · {def.Name}");
        Raise(EventKind.System, $"SURFACE WIND {def.WindFrom:000}/{def.WindKt:00} · QVAL LANDING RWY {World.Hub.LandingRunway(def.WindFrom).Name}");

        var tries = 0;
        while (Flights.Count < def.InitialFlights && tries++ < def.InitialFlights * 10)
            SpawnRandom(true);

        UpdateSectors(false);
        RecordSnapshot();
    }

    public void Step(double dt)
    {
        while (dt > 1e-6)
        {
            var h = Math.Min(dt, 2.0);
            StepCore(h);
            dt -= h;
        }
    }

    private void StepCore(double h)
    {
        Time += h;
        Spawn(h);

        foreach (var f in Flights) UpdateFlight(f, h);

        if (_done.Count > 0)
        {
            foreach (var f in _done)
            {
                Flights.Remove(f);
                _live.Remove(f.Id);
                Conflicts.RemoveAll(c => c.A == f.Id || c.B == f.Id);
                HandledCount++;
                FlightRemoved?.Invoke(f);
            }
            _done.Clear();
        }

        if (Time - _tSector >= 1) { _tSector = Time; UpdateSectors(true); }
        if (Time - _tConflict >= 2) { _tConflict = Time; UpdateConflicts(); }
        if (Time - _tTrail >= 20) { _tTrail = Time; foreach (var f in Flights) f.PushTrail(); }
        if (Time - _tHist >= 30)
        {
            _tHist = Time;
            foreach (var f in Flights)
            {
                f.History.Add(new HistSample(Time, f.AltFt, f.Gs, f.Flown));
                if (f.History.Count > 40) f.History.RemoveAt(0);
            }
        }
        if (Time - _tSnapshot >= SnapshotStep) { _tSnapshot = Time; RecordSnapshot(); }
        if (Time >= _tSeed) SeedConflict();
        LevelChanges();
    }

    private void Raise(EventKind kind, string text, int id = -1) =>
        EventRaised?.Invoke(new SimEvent(Time, Clock, kind, text, id));

    // ───────────────────────────── traffic generation ─────────────────────────────

    private void Spawn(double h)
    {
        if (Flights.Count >= MaxFlights) return;
        var s = Scenario;
        if (_rng.NextDouble() < s.ArrPerHr / 3600.0 * h) SpawnKind(FlightKind.Arrival, false);
        if (_rng.NextDouble() < s.DepPerHr / 3600.0 * h) SpawnKind(FlightKind.Departure, false);
        if (_rng.NextDouble() < s.TransitPerHr / 3600.0 * h) SpawnKind(FlightKind.Transit, false);
    }

    private void SpawnRandom(bool initial)
    {
        var s = Scenario;
        var total = s.ArrPerHr + s.DepPerHr + s.HubDepPerHr + s.TransitPerHr;
        var r = _rng.NextDouble() * total;
        if (r < s.ArrPerHr) SpawnKind(FlightKind.Arrival, initial);
        else if (r < s.ArrPerHr + s.DepPerHr + s.HubDepPerHr) SpawnKind(FlightKind.Departure, initial);
        else SpawnKind(FlightKind.Transit, initial);
    }

    private Airport PickAirport(bool allowHub, Airport? not = null)
    {
        var total = 0.0;
        var weights = new double[World.Airports.Count];
        for (var i = 0; i < weights.Length; i++)
        {
            var a = World.Airports[i];
            var w = a.Code switch
            {
                "QVAL" => allowHub ? 0.5 : 0,
                "QVLC" or "QARN" => 0.05 + Scenario.MetroBias * 0.25,
                "QTOR" => 0.14,
                "QBRN" => 0.12,
                _ => 0.05,
            };
            if (a == not) w = 0;
            weights[i] = w;
            total += w;
        }
        var r = _rng.NextDouble() * total;
        for (var i = 0; i < weights.Length; i++)
        {
            r -= weights[i];
            if (r <= 0) return World.Airports[i];
        }
        return World.Airports[^1];
    }

    private Fix PickBoundary(Vec2 awayFrom, double minDist)
    {
        var list = World.BoundaryFixes.Where(f => Vec2.Dist(f.Pos, awayFrom) >= minDist).ToList();
        if (list.Count == 0) list = World.BoundaryFixes.ToList();
        return list[_rng.Next(list.Count)];
    }

    private void SpawnKind(FlightKind kind, bool initial)
    {
        Fix from, to;
        switch (kind)
        {
            case FlightKind.Transit:
                from = PickBoundary(new Vec2(0, 0), 0);
                to = PickBoundary(from.Pos, 300);
                break;
            case FlightKind.Arrival:
            {
                var dest = PickAirport(true);
                to = dest.Node;
                if (_rng.NextDouble() < 0.74) from = PickBoundary(dest.Pos, 150);
                else
                {
                    var org = PickAirport(true, dest);
                    if (Vec2.Dist(org.Pos, dest.Pos) < 95) from = PickBoundary(dest.Pos, 150);
                    else from = org.Node;
                }
                // Hub departures only ever come off the surface movement model.
                if (!initial && from.Airport == World.Hub) from = PickBoundary(dest.Pos, 150);
                break;
            }
            default:
            {
                var org = PickAirport(initial);
                from = org.Node;
                to = PickBoundary(org.Pos, 150);
                break;
            }
        }
        var f = Build(kind, from, to, null, null);
        if (f == null) return;
        if (initial) PlaceEnRoute(f);
        else if (!PlaceAtStart(f)) return;
        if (TooClose(f)) return;
        Add(f);
        if (!initial) Announce(f);
    }

    /// <summary>A departure handed over by the surface movement model when it lifts off at the hub.</summary>
    public void SpawnHubDeparture(string callsign, string typeCode)
    {
        if (Flights.Count >= MaxFlights || _callsigns.Contains(callsign)) return;
        var hub = World.Hub;
        Fix to = _rng.NextDouble() < 0.8 ? PickBoundary(hub.Pos, 150) : PickAirport(false, hub).Node;
        if (to.Airport != null && Vec2.Dist(to.Pos, hub.Pos) < 95) to = PickBoundary(hub.Pos, 150);
        var f = Build(to.Airport != null ? FlightKind.Arrival : FlightKind.Departure, hub.Node, to, callsign, typeCode);
        if (f == null) return;
        f.Kind = FlightKind.Departure;
        PlaceAtStart(f);
        Add(f);
        Announce(f);
    }

    private void Announce(Flight f)
    {
        if (f.DepAirport != null)
            Raise(EventKind.Departure, $"{f.Callsign} AIRBORNE {f.DepCode} RWY {f.Runway} · {f.Type.Code} TO {f.ArrCode}", f.Id);
        else
            Raise(f.Kind == FlightKind.Arrival ? EventKind.Arrival : EventKind.Info,
                $"{f.Callsign} ENTERED AT {f.Route[0].Name} {Geo.Fl(f.AltFt)} · {f.DepCode} TO {f.ArrCode}", f.Id);
    }

    private void Add(Flight f)
    {
        Flights.Add(f);
        _live[f.Id] = f;
        Archive[f.Id] = f;
        _callsigns.Add(f.Callsign);
        f.Sector = World.SectorAt(f.Pos);
        FlightAdded?.Invoke(f);
    }

    private bool TooClose(Flight f)
    {
        foreach (var o in Flights)
            if (Vec2.Dist(o.Pos, f.Pos) < 9 && Math.Abs(o.AltFt - f.AltFt) < 1900) return true;
        return false;
    }

    private string NewCallsign(Airline al)
    {
        for (var i = 0; i < 50; i++)
        {
            var n = _rng.Next(3) switch { 0 => _rng.Next(10, 99), 1 => _rng.Next(100, 999), _ => _rng.Next(1000, 9999) };
            var cs = al.Code + n;
            if (n < 1000 && _rng.NextDouble() < 0.18) cs += (char)('A' + _rng.Next(0, 25));
            if (!_callsigns.Contains(cs)) return cs;
        }
        return al.Code + (_nextId + 4000);
    }

    private Flight? Build(FlightKind kind, Fix from, Fix to, string? callsign, string? typeCode)
    {
        var path = World.FindRoute(from, to);
        if (path == null || path.Count < 2) return null;

        var airline = World.Airlines[_rng.Next(World.Airlines.Length)];
        if (callsign != null) airline = World.Airlines.FirstOrDefault(a => callsign.StartsWith(a.Code)) ?? airline;

        var f = new Flight { Id = _nextId++, Kind = kind, Airline = airline, SpawnTime = Time };
        f.DepAirport = from.Airport;
        f.ArrAirport = to.Airport;

        (string, string) RemoteFor() => World.Remote[_rng.Next(World.Remote.Length)];
        if (f.DepAirport != null) { f.DepCode = f.DepAirport.Code; f.DepName = f.DepAirport.Name; }
        else (f.DepCode, f.DepName) = RemoteFor();
        if (f.ArrAirport != null) { f.ArrCode = f.ArrAirport.Code; f.ArrName = f.ArrAirport.Name; }
        else
        {
            do (f.ArrCode, f.ArrName) = RemoteFor();
            while (f.ArrCode == f.DepCode);
        }

        // Route: departure stub, en-route fixes, then base / final for arrivals.
        if (f.DepAirport != null)
        {
            var (hdg, name) = f.DepAirport.LandingRunway(Weather.WindFrom);
            f.Runway = name;
            f.Route.Add(new RoutePoint(f.DepAirport.Code, f.DepAirport.Pos, false));
            f.Route.Add(new RoutePoint("D" + name, f.DepAirport.Pos + Vec2.FromBearing(hdg, 5), false));
        }
        for (var i = 0; i < path.Count; i++)
        {
            var p = path[i];
            if (p.Kind == FixKind.Airport) continue;
            f.Route.Add(new RoutePoint(p.Name, p.Pos, true));
        }
        if (f.ArrAirport != null)
        {
            var ap = f.ArrAirport;
            var (hdg, name) = ap.LandingRunway(Weather.WindFrom);
            f.Runway = name;
            f.GateLeg = f.Route.Count - 1;
            var gate = f.Route[^1].Pos;
            var back = Vec2.FromBearing(hdg + 180);
            var right = Vec2.FromBearing(hdg + 90);
            var faf = ap.Pos + back * 11;
            var turn = Math.Abs(Geo.AngleDiff(Geo.Bearing(gate, faf), hdg));
            var side = Vec2.Dot(gate - ap.Pos, right) >= 0 ? 1.0 : -1.0;
            if (turn > 140) f.Route.Add(new RoutePoint("W" + name, ap.Pos + back * 1 + right * (side * 7), false));
            if (turn > 70) f.Route.Add(new RoutePoint("B" + name, ap.Pos + back * 14.5 + right * (side * 7), false));
            f.Route.Add(new RoutePoint("F" + name, faf, false));
            f.Route.Add(new RoutePoint(ap.Code, ap.Pos, false));
        }
        f.BuildDistances();

        // Type and level.
        var len = f.RouteLength;
        AircraftType type;
        if (typeCode != null) type = World.Types.First(t => t.Code == typeCode);
        else if (airline.Code == "QNT") type = World.Types.First(t => t.Code == "H400");
        else if (airline.Code is "AUK" or "HLX" || len < 170)
            type = World.Types.Where(t => t.Code is "C210" or "NR70" or "NR90").ElementAt(_rng.Next(3));
        else
        {
            var pool = World.Types.Where(t => t.Code is not ("C210" or "H400")).ToArray();
            type = pool[_rng.Next(pool.Length)];
            if (kind == FlightKind.Transit && _rng.NextDouble() < 0.45)
            {
                var heavy = _rng.Next(2) == 0 ? "AL35" : "T780";
                type = World.Types.FirstOrDefault(t => t.Code == heavy) ?? type;
            }
        }
        f.Type = type;
        f.Callsign = callsign ?? NewCallsign(airline);
        f.Squawk = $"{_rng.Next(1, 8)}{_rng.Next(0, 8)}{_rng.Next(0, 8)}{_rng.Next(0, 8)}";

        var east = Geo.Bearing(f.Route[0].Pos, f.Route[^1].Pos) < 180;
        int[] levels = len < 150
            ? (east ? new[] { 170, 190, 210 } : new[] { 160, 180, 200, 220 })
            : len < 270
                ? (east ? new[] { 250, 270, 290 } : new[] { 240, 260, 280 })
                : (east ? new[] { 310, 330, 350, 370, 390, 410 } : new[] { 300, 320, 340, 360, 380, 400 });
        var ok = levels.Where(l => l <= type.CeilingFl).ToArray();
        if (ok.Length == 0) ok = new[] { east ? 230 : 240 };
        f.CruiseAlt = ok[_rng.Next(ok.Length)] * 100;
        f.NextLevelChange = Time + 240 + _rng.NextDouble() * 700;
        return f;
    }

    private bool PlaceAtStart(Flight f)
    {
        f.Pos = f.Route[0].Pos;
        f.Leg = 1;
        f.Hdg = Geo.Bearing(f.Route[0].Pos, f.Route[1].Pos);
        if (f.DepAirport != null)
        {
            f.AltFt = f.DepAirport.ElevFt;
            f.Tas = 150;
            f.Phase = FlightPhase.Departure;
        }
        else
        {
            f.AltFt = f.CruiseAlt;
            f.Tas = f.Type.CruiseKt;
            f.Phase = FlightPhase.Cruise;
        }
        f.Gs = f.Tas;
        f.WantAlt = f.AltFt;
        return true;
    }

    private void PlaceEnRoute(Flight f)
    {
        var max = f.ArrAirport != null ? f.RouteLength - 62 : f.RouteLength - 25;
        var min = f.DepAirport != null ? 12 : 8;
        if (max <= min) { PlaceAtStart(f); return; }
        var d = min + _rng.NextDouble() * (max - min);
        f.Pos = f.PointAt(d);
        f.Leg = 1;
        while (f.Leg < f.Route.Count - 1 && f.CumDist[f.Leg] <= d) f.Leg++;
        f.Hdg = Geo.Bearing(f.Pos, f.Route[f.Leg].Pos);
        f.AltFt = f.PlannedAlt(d);
        f.WantAlt = f.AltFt;
        f.Tas = TargetTas(f, f.RouteLength - d, false);
        f.Gs = f.Tas;
        f.Phase = FlightPhase.Cruise;
        var step = f.Gs / 3600.0;
        for (var k = 12; k >= 1; k--)
        {
            f.Trail[f.TrailHead] = f.PointAt(d - k * step * 20);
            f.TrailHead = (f.TrailHead + 1) % f.Trail.Length;
            f.TrailCount++;
        }
        for (var k = 22; k >= 1; k--)
        {
            var dd = d - k * step * 30;
            if (dd < 0) continue;
            f.History.Add(new HistSample(Time - k * 30, f.PlannedAlt(dd), TargetTasAt(f, f.PlannedAlt(dd), f.RouteLength - dd), dd));
        }
    }

    // ───────────────────────────── flight dynamics ─────────────────────────────

    private static double TargetTasAt(Flight f, double alt, double remaining)
    {
        double v = f.Type.CruiseKt;
        if (alt < 10000) v = Math.Min(v, 250);
        else if (alt < 28000) v = Math.Min(v, 250 + (f.Type.CruiseKt - 250) * (alt - 10000) / 18000.0);
        if (f.ArrAirport != null)
        {
            if (remaining < 6) v = Math.Min(v, 140);
            else if (remaining < 13) v = Math.Min(v, 170);
            else if (remaining < 26) v = Math.Min(v, 200);
            else if (remaining < 45) v = Math.Min(v, 230);
        }
        return v;
    }

    private double TargetTas(Flight f, double remaining, bool holding)
    {
        var v = TargetTasAt(f, f.AltFt, remaining);
        if (holding) v = Math.Min(v, 220);
        if (f.DepAirport != null && f.AltFt < f.DepAirport.ElevFt + 3000 && f.Flown < 12) v = Math.Min(v, 190);
        return v;
    }

    private double Deviate(Flight f, double desired)
    {
        foreach (var c in Weather.Cells)
        {
            if (!c.Storm || Weather.CellIntensity(c, Time) < 0.55) continue;
            var cp = Weather.CellPos(c, Time);
            var d = Vec2.Dist(f.Pos, cp);
            var reach = c.Radius + 30;
            if (d > reach) continue;
            var off = Geo.AngleDiff(desired, Geo.Bearing(f.Pos, cp));
            if (Math.Abs(off) > 78) continue;
            var xt = d * Math.Sin(off * Math.PI / 180);
            if (Math.Abs(xt) > c.Radius * 0.8 + 7) continue;
            if (!f.Deviating)
            {
                f.Deviating = true;
                f.DeviateSide = off >= 0 ? -1 : 1;
                Raise(EventKind.Weather, $"{f.Callsign} DEVIATING {(f.DeviateSide < 0 ? "LEFT" : "RIGHT")} OF TRACK · CB AHEAD", f.Id);
            }
            return desired + f.DeviateSide * 44 * Geo.Clamp(1.25 - d / reach, 0.3, 1);
        }
        if (f.Deviating)
        {
            f.Deviating = false;
            Raise(EventKind.Weather, $"{f.Callsign} CLEAR OF WEATHER · DIRECT {f.NextFix}", f.Id);
        }
        return desired;
    }

    private void UpdateFlight(Flight f, double h)
    {
        if (f.Leg >= f.Route.Count) return;
        var holding = f.IsHolding(Time);
        var remaining = f.Remaining;
        var tp = f.Route[f.Leg];

        double desired, rate = TurnRate;
        if (holding)
        {
            desired = f.Hdg + 90;
            rate = 1.7;
        }
        else
        {
            desired = Geo.Bearing(f.Pos, tp.Pos);
            if (Scenario.StormCells > 0 && !(f.ArrAirport != null && remaining < 34) && f.AltFt > 6000)
                desired = Deviate(f, desired);
        }
        f.Hdg = Geo.Norm360(f.Hdg + Geo.Clamp(Geo.AngleDiff(f.Hdg, desired), -rate * h, rate * h));

        var vt = TargetTas(f, remaining, holding);
        f.Tas += Geo.Clamp(vt - f.Tas, -1.7 * h, 1.3 * h);
        var wind = Weather.WindAt(f.Pos, Time) * Geo.Clamp(f.AltFt / 36000.0, 0.25, 1.0);
        var dir = Vec2.FromBearing(f.Hdg);
        f.Gs = Math.Max(90, f.Tas + Vec2.Dot(wind, dir));
        f.Pos += dir * (f.Gs / 3600.0 * h);

        double want;
        if (holding) want = f.HoldAlt;
        else
        {
            want = f.CruiseAlt;
            if (f.ArrAirport != null)
                want = Math.Min(want, f.ArrAirport.ElevFt + remaining * Flight.DescentGradient);
            if (Time < f.StopUntil) want = Math.Max(want, Math.Min(f.StopAlt, f.AltFt));
        }
        f.WantAlt = want;
        var up = f.Type.ClimbFpm * (1 - 0.55 * f.AltFt / 41000.0);
        var down = f.AltFt > 10000 ? 2500.0 : 1700.0;
        var dAlt = Geo.Clamp(want - f.AltFt, -down * h / 60, up * h / 60);
        f.AltFt += dAlt;
        f.Vs = dAlt / h * 60;

        if (holding) f.Phase = FlightPhase.Holding;
        else if (f.ArrAirport != null && remaining < 28) f.Phase = FlightPhase.Approach;
        else if (f.Vs > 250) f.Phase = f.DepAirport != null && f.Flown < 30 ? FlightPhase.Departure : FlightPhase.Climb;
        else if (f.Vs < -250) f.Phase = FlightPhase.Descent;
        else f.Phase = FlightPhase.Cruise;

        if (!holding) Sequence(f);
    }

    private void Sequence(Flight f)
    {
        var tp = f.Route[f.Leg];
        var d = Vec2.Dist(f.Pos, tp.Pos);
        var prev = f.Route[Math.Max(0, f.Leg - 1)].Pos;
        var passed = Vec2.Dot(f.Pos - tp.Pos, tp.Pos - prev) > 0;

        if (f.Leg == f.Route.Count - 1)
        {
            if (f.ArrAirport != null)
            {
                if (d < 0.6 || (passed && d < 4)) Finish(f, true);
            }
            else if (d < 2 || passed) Finish(f, false);
            return;
        }

        var next = f.Route[f.Leg + 1];
        var turn = Math.Abs(Geo.AngleDiff(Geo.Bearing(f.Pos, tp.Pos), Geo.Bearing(tp.Pos, next.Pos)));
        var radius = f.Gs / 3600.0 / (TurnRate * Math.PI / 180);
        var lead = Math.Min(9, radius * Math.Tan(Math.Min(turn, 150) * Math.PI / 360)) + 0.4;
        if (d < lead || (passed && d < 32))
        {
            f.Leg++;
            if (f.Leg - 1 == f.GateLeg) AtGate(f, tp);
        }
    }

    private void AtGate(Flight f, RoutePoint gate)
    {
        var ap = f.ArrAirport!;
        var spacing = Scenario.SlotSec * (ap.Major ? 1.0 : 1.35);
        if (Weather.StormNear(ap.Pos, Time, 12) != null)
        {
            spacing *= 2.2;
            if (Time - _tRateNote > 480)
            {
                _tRateNote = Time;
                Raise(EventKind.Weather, $"{ap.Code} ARRIVAL RATE REDUCED · CB WITHIN 15 NM OF FIELD");
            }
        }
        if (Time >= ap.NextSlot)
        {
            ap.NextSlot = Time + spacing;
            return;
        }
        f.HoldUntil = ap.NextSlot;
        ap.NextSlot += spacing;
        var stack = Flights.Count(o => o != f && o.IsHolding(Time) && o.HoldFix == gate.Name && o.ArrAirport == ap);
        f.HoldFix = gate.Name;
        f.HoldAlt = Math.Max(6000, Math.Min(Math.Floor(f.AltFt / 1000) * 1000, 8000 + stack * 1000));
        Raise(EventKind.Hold, $"{f.Callsign} HOLD AT {gate.Name} {Geo.Fl(f.HoldAlt)} · EXPECT APPROACH {Hm(ClockAt(f.HoldUntil))}", f.Id);
    }

    private void Finish(Flight f, bool landed)
    {
        if (landed)
        {
            f.Phase = FlightPhase.Landed;
            Raise(EventKind.Arrival, $"{f.Callsign} LANDED {f.ArrCode} RWY {f.Runway}", f.Id);
            if (f.ArrAirport == World.Hub) HubLanding?.Invoke(f);
        }
        else
        {
            f.Phase = FlightPhase.Transferred;
            var fix = World.Fixes.FirstOrDefault(x => x.Name == f.Route[^1].Name);
            Raise(EventKind.Handoff, $"{f.Callsign} EXIT {f.Route[^1].Name} {Geo.Fl(f.AltFt)} · TRANSFERRED {fix?.Adjacent}", f.Id);
        }
        f.Leg = f.Route.Count;
        _done.Add(f);
    }

    private void LevelChanges()
    {
        foreach (var f in Flights)
        {
            if (Time < f.NextLevelChange) continue;
            f.NextLevelChange = Time + 420 + _rng.NextDouble() * 600;
            if (f.Phase != FlightPhase.Cruise || f.Alert != AlertLevel.None) continue;
            if (f.ArrAirport != null && f.Remaining < 170) continue;
            var up = _rng.NextDouble() < 0.65;
            var target = f.CruiseAlt + (up ? 2000 : -2000);
            if (target > f.Type.CeilingFl * 100 || target < 16000) continue;
            f.CruiseAlt = target;
            Raise(EventKind.Level, $"{f.Callsign} STEP {(up ? "CLIMB" : "DESCENT")} {Geo.Fl(target)}", f.Id);
        }
    }

    // ───────────────────────────── sectors, alerts, recording ─────────────────────────────

    private void UpdateSectors(bool announce)
    {
        foreach (var s in World.Sectors) s.Count = 0;
        foreach (var f in Flights)
        {
            var s = World.SectorAt(f.Pos);
            if (s != f.Sector)
            {
                if (announce && s != null && f.Sector != null)
                    Raise(EventKind.Handoff, $"{f.Callsign} HANDOFF {f.Sector.Name} > {s.Name} {s.Freq}", f.Id);
                f.Sector = s;
            }
            if (s != null) s.Count++;
        }
    }

    private static bool Eligible(Flight f) =>
        f.AltFt > 4500 && !(f.ArrAirport != null && f.Remaining < 18);

    private static double Predict(Flight f, double t)
    {
        var a = f.AltFt + f.Vs * t / 60.0;
        return f.Vs > 0 ? Math.Min(a, Math.Max(f.WantAlt, f.AltFt)) : Math.Max(a, Math.Min(f.WantAlt, f.AltFt));
    }

    private void UpdateConflicts()
    {
        foreach (var f in Flights) { f.Alert = AlertLevel.None; f.AlertWith = -1; }

        for (var i = 0; i < Flights.Count; i++)
        {
            var a = Flights[i];
            if (!Eligible(a)) continue;
            for (var j = i + 1; j < Flights.Count; j++)
            {
                var b = Flights[j];
                if (!Eligible(b)) continue;
                var lat = Vec2.Dist(a.Pos, b.Pos);
                if (lat > 50) continue;
                var vert = Math.Abs(a.AltFt - b.AltFt);
                var level = AlertLevel.None;
                double ttg = 0;
                if (lat < 5 && vert < 900) level = AlertLevel.Red;
                else
                {
                    var va = Vec2.FromBearing(a.Hdg, a.Gs / 3600.0);
                    var vb = Vec2.FromBearing(b.Hdg, b.Gs / 3600.0);
                    for (double t = 15; t <= 120; t += 15)
                    {
                        if (Vec2.Dist(a.Pos + va * t, b.Pos + vb * t) < 5 && Math.Abs(Predict(a, t) - Predict(b, t)) < 900)
                        {
                            level = AlertLevel.Amber;
                            ttg = t;
                            break;
                        }
                    }
                }
                if (level == AlertLevel.None) continue;

                var c = Conflicts.FirstOrDefault(x => x.A == a.Id && x.B == b.Id);
                if (c == null)
                {
                    c = new Conflict { A = a.Id, B = b.Id, Since = Time, Level = AlertLevel.None };
                    Conflicts.Add(c);
                }
                if (level > c.Level)
                {
                    if (level == AlertLevel.Red)
                        Raise(EventKind.AlertRed, $"SEPARATION ALERT · {a.Callsign} / {b.Callsign} · {lat:0.0} NM {vert:0} FT", a.Id);
                    else
                        Raise(EventKind.AlertAmber, $"PREDICTED CONFLICT · {a.Callsign} / {b.Callsign} · {ttg:0} S", a.Id);
                }
                c.Level = level;
                c.LastSeen = Time;
                c.Lateral = lat;
                c.Vertical = vert;
                c.TimeToGo = ttg;
                if (level > a.Alert) { a.Alert = level; a.AlertWith = b.Id; }
                if (level > b.Alert) { b.Alert = level; b.AlertWith = a.Id; }
            }
        }

        for (var i = Conflicts.Count - 1; i >= 0; i--)
        {
            var c = Conflicts[i];
            var a = Find(c.A);
            var b = Find(c.B);
            if (a == null || b == null) { Conflicts.RemoveAt(i); continue; }
            if (Time - c.LastSeen > 6)
            {
                Raise(EventKind.Info, $"CONFLICT CLEAR · {a.Callsign} / {b.Callsign}", a.Id);
                Conflicts.RemoveAt(i);
                continue;
            }
            if (!c.ActionIssued && Time - c.Since > 40) Resolve(c, a, b);
        }
    }

    private void Resolve(Conflict c, Flight a, Flight b)
    {
        c.ActionIssued = true;
        var mover = b.Phase == FlightPhase.Cruise ? b : a.Phase == FlightPhase.Cruise ? a : b;
        var other = mover == a ? b : a;
        if (mover.ArrAirport != null && mover.Phase is FlightPhase.Descent or FlightPhase.Approach)
        {
            mover.StopAlt = Math.Ceiling((mover.AltFt + 400) / 1000) * 1000;
            mover.StopUntil = Time + 110;
            Raise(EventKind.Level, $"AVOIDING ACTION · {mover.Callsign} STOP DESCENT {Geo.Fl(mover.StopAlt)}", mover.Id);
            return;
        }
        if (mover.IsHolding(Time))
        {
            mover.HoldAlt += mover.AltFt >= other.AltFt ? 1000 : -1000;
            Raise(EventKind.Level, $"AVOIDING ACTION · {mover.Callsign} HOLD LEVEL {Geo.Fl(mover.HoldAlt)}", mover.Id);
            return;
        }
        var up = mover.AltFt >= other.AltFt;
        var target = Math.Round(mover.AltFt / 1000) * 1000 + (up ? 1000 : -1000);
        if (target > mover.Type.CeilingFl * 100) { up = false; target -= 2000; }
        mover.CruiseAlt = target;
        Raise(EventKind.Level, $"AVOIDING ACTION · {mover.Callsign} {(up ? "CLIMB" : "DESCEND")} {Geo.Fl(target)}", mover.Id);
    }

    /// <summary>
    /// Every so often two crossing flights are put on the same level so that the alerting logic has
    /// something to show. This is a demonstration device, not a model of real traffic.
    /// </summary>
    private void SeedConflict()
    {
        _tSeed = Time + 45;
        for (var i = 0; i < Flights.Count; i++)
        {
            var a = Flights[i];
            if (a.Phase != FlightPhase.Cruise || a.AltFt < 20000 || a.Alert != AlertLevel.None) continue;
            if (a.ArrAirport != null && a.Remaining < 130) continue;
            for (var j = 0; j < Flights.Count; j++)
            {
                var b = Flights[j];
                if (i == j || b.Phase != FlightPhase.Cruise || b.AltFt < 20000 || b.Alert != AlertLevel.None) continue;
                if (b.ArrAirport != null && b.Remaining < 130) continue;
                var dv = a.AltFt - b.AltFt;
                if (dv < 900 || dv > 4100) continue;
                if (Math.Abs(Geo.AngleDiff(a.Hdg, b.Hdg)) < 25) continue;
                var r = b.Pos - a.Pos;
                var v = Vec2.FromBearing(b.Hdg, b.Gs / 3600.0) - Vec2.FromBearing(a.Hdg, a.Gs / 3600.0);
                var vv = Vec2.Dot(v, v);
                if (vv < 1e-9) continue;
                var tcpa = -Vec2.Dot(r, v) / vv;
                if (tcpa < 170 || tcpa > 430) continue;
                if ((r + v * tcpa).Length > 3.2) continue;
                if (a.AltFt > b.Type.CeilingFl * 100) continue;
                b.CruiseAlt = Math.Round(a.AltFt / 1000) * 1000;
                b.NextLevelChange = Time + 900;
                a.NextLevelChange = Time + 900;
                Raise(EventKind.Level, $"{b.Callsign} CLIMB {Geo.Fl(b.CruiseAlt)} · PILOT REQUEST", b.Id);
                _tSeed = Time + Scenario.SeedConflictEverySec * (0.7 + _rng.NextDouble() * 0.6);
                return;
            }
        }
    }

    private void RecordSnapshot()
    {
        var n = Flights.Count;
        var s = new Snapshot
        {
            Time = Time, Ids = new int[n], X = new float[n], Y = new float[n], Alt = new float[n],
            Gs = new float[n], Hdg = new float[n], Vs = new float[n], Alert = new byte[n],
            Index = new Dictionary<int, int>(n),
        };
        for (var i = 0; i < n; i++)
        {
            var f = Flights[i];
            s.Ids[i] = f.Id;
            s.X[i] = (float)f.Pos.X;
            s.Y[i] = (float)f.Pos.Y;
            s.Alt[i] = (float)f.AltFt;
            s.Gs[i] = (float)f.Gs;
            s.Hdg[i] = (float)f.Hdg;
            s.Vs[i] = (float)f.Vs;
            s.Alert[i] = (byte)f.Alert;
            s.Index[f.Id] = i;
        }
        Snapshots.Add(s);
        if (Snapshots.Count > MaxSnapshots) Snapshots.RemoveAt(0);
    }

    public double HistoryStart => Snapshots.Count > 0 ? Snapshots[0].Time : Time;

    /// <summary>Index of the last snapshot at or before <paramref name="t"/>.</summary>
    public int SnapshotIndex(double t)
    {
        int lo = 0, hi = Snapshots.Count - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (Snapshots[mid].Time <= t) lo = mid;
            else hi = mid - 1;
        }
        return lo;
    }
}
