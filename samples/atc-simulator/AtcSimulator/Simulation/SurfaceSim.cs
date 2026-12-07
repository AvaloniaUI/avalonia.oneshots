using System;
using System.Collections.Generic;
using System.Linq;

namespace AtcSimulator.Simulation;

public enum GroundState { Landing, TaxiIn, Parked, Pushback, TaxiOut, LineUp, Takeoff }

public sealed class SurfaceNode
{
    public required string Name { get; init; }
    public required Vec2 Pos { get; init; }
    public List<SurfaceNode> Out { get; } = new();
}

public sealed class Stand
{
    public required string Name { get; init; }
    public required Vec2 Pos { get; init; }
    public required SurfaceNode Lane { get; init; }
    public bool North { get; init; }
    public GroundAircraft? Occupant { get; set; }
}

public sealed class GroundAircraft
{
    public int Id;
    public string Callsign = "", TypeCode = "";
    public GroundState State;
    public Vec2 Pos;
    public double Hdg, Speed;
    public Stand? Stand;
    public List<Vec2> Path = new();
    public int PathIndex;
    public double Timer;
    public double SpanM = 36;

    public string StateText => State switch
    {
        GroundState.Landing => "LANDING 27R",
        GroundState.TaxiIn => "TAXI IN",
        GroundState.Parked => "ON STAND",
        GroundState.Pushback => "PUSHBACK",
        GroundState.TaxiOut => "TAXI OUT",
        GroundState.LineUp => "LINE UP 27L",
        _ => "TAKE-OFF 27L",
    };
}

public sealed class GroundVehicle
{
    public string Name = "", Kind = "";
    public double S, Speed, Target, Wait;
    public Vec2 Pos;
    public double Hdg;
}

/// <summary>
/// Surface movement at the fictional hub (Valmere International). Coordinates are metres, x east, y north.
/// Taxi flows are one-way so that following aircraft only ever need to keep a gap behind the one in front.
/// </summary>
public sealed class SurfaceSim
{
    public const double RwyNorthY = 600, RwySouthY = -700;

    public List<SurfaceNode> Nodes { get; } = new();
    public List<(Vec2 A, Vec2 B, string Name)> Taxiways { get; } = new();
    public List<(Vec2 A, Vec2 B, string Low, string High)> Runways { get; } = new();
    public List<Stand> Stands { get; } = new();
    public List<GroundAircraft> Aircraft { get; } = new();
    public List<GroundVehicle> Vehicles { get; } = new();
    public List<Vec2> ServiceLoop { get; } = new();
    public double[] LoopDist = Array.Empty<double>();
    public double LoopLength;

    public event Action<string, string>? TookOff;
    public event Action<string>? Notice;

    private readonly Dictionary<string, SurfaceNode> _nodes = new();
    private Random _rng = new(7);
    private int _nextId = 1;
    private double _depTimer, _depInterval = 240;
    private double _towTimer = 60;
    private int _minParked = 6;
    private World _world = World.Instance;

    public SurfaceSim() => BuildLayout();

    private SurfaceNode N(string name, double x, double y)
    {
        var n = new SurfaceNode { Name = name, Pos = new Vec2(x, y) };
        Nodes.Add(n);
        _nodes[name] = n;
        return n;
    }

    private void Edge(string a, string b) => _nodes[a].Out.Add(_nodes[b]);

    private void Chain(params string[] names)
    {
        for (var i = 0; i < names.Length - 1; i++) Edge(names[i], names[i + 1]);
    }

    private void BuildLayout()
    {
        Runways.Add((new Vec2(-1850, RwyNorthY), new Vec2(1850, RwyNorthY), "09L", "27R"));
        Runways.Add((new Vec2(-1550, RwySouthY), new Vec2(2150, RwySouthY), "09R", "27L"));
        Runways.Add((new Vec2(-2750, -520), new Vec2(-1950, 430), "04", "22"));

        // Runway 27R exits and the northern parallel taxiway A.
        N("R1", -1700, RwyNorthY); N("R2", -900, RwyNorthY); N("R3", 0, RwyNorthY);
        N("A1", -1700, 380); N("A2", -900, 380); N("A3", 0, 380); N("AC", -1100, 380); N("AD", 1200, 380);
        N("A4", 900, 380); N("A5", 1700, 380);
        // Cross taxiways C (west, inbound) and D (east, outbound).
        N("CT", -1100, 120); N("CU", -1100, -220); N("CB", -1100, -480);
        N("DT", 1200, 120); N("DU", 1200, -220); N("DB", 1200, -480);
        // Southern parallel taxiway B and the 27L holding point.
        N("B1", -1400, -480); N("B2", -500, -480); N("B3", 400, -480); N("B4", 1300, -480); N("B5", 2000, -480);
        N("H27L", 2000, -640); N("L27L", 2000, RwySouthY);

        Taxiways.Add((new Vec2(-1700, 380), new Vec2(1700, 380), "A"));
        Taxiways.Add((new Vec2(-1400, -480), new Vec2(2000, -480), "B"));
        Taxiways.Add((new Vec2(-1100, 380), new Vec2(-1100, -480), "C"));
        Taxiways.Add((new Vec2(1200, 380), new Vec2(1200, -480), "D"));
        Taxiways.Add((new Vec2(-1100, 120), new Vec2(1200, 120), "T"));
        Taxiways.Add((new Vec2(-1100, -220), new Vec2(1200, -220), "U"));
        foreach (var x in new[] { -1700.0, -900, 0, 900, 1700 })
            Taxiways.Add((new Vec2(x, 380), new Vec2(x, RwyNorthY), "N"));
        foreach (var x in new[] { -1400.0, -500, 400, 1300, 2000 })
            Taxiways.Add((new Vec2(x, -480), new Vec2(x, RwySouthY), "S"));

        Chain("R1", "A1", "AC");
        Chain("R2", "A2", "AC");
        Chain("R3", "A3", "A2");
        Chain("AC", "CT", "CU");
        Chain("DT", "DU", "DB", "B4", "B5", "H27L", "L27L");

        // Stands either side of the pier, served by the one-way taxilanes T (north) and U (south).
        string prevT = "CT", prevU = "CU";
        var i = 0;
        for (var x = -900.0; x <= 1000; x += 190, i++)
        {
            var t = N("T" + i, x, 120);
            var u = N("U" + i, x, -220);
            Edge(prevT, t.Name);
            Edge(prevU, u.Name);
            prevT = t.Name;
            prevU = u.Name;
            Stands.Add(new Stand { Name = (101 + i).ToString(), Pos = new Vec2(x, 48), Lane = t, North = true });
            Stands.Add(new Stand { Name = (201 + i).ToString(), Pos = new Vec2(x, -148), Lane = u, North = false });
        }
        Edge(prevT, "DT");
        Edge(prevU, "DU");

        // Service road: a clockwise loop around the pier, close in under the aircraft noses.
        ServiceLoop.AddRange(new[]
        {
            new Vec2(-1000, -50), new Vec2(-1000, 18), new Vec2(1080, 18), new Vec2(1080, -118),
            new Vec2(-1000, -118), new Vec2(-1000, -50),
        });
        LoopDist = new double[ServiceLoop.Count];
        for (var k = 1; k < ServiceLoop.Count; k++)
            LoopDist[k] = LoopDist[k - 1] + Vec2.Dist(ServiceLoop[k - 1], ServiceLoop[k]);
        LoopLength = LoopDist[^1];
    }

    public void Reset(ScenarioDef def)
    {
        _rng = new Random(def.Seed + 900);
        _nextId = 1;
        Aircraft.Clear();
        Vehicles.Clear();
        foreach (var s in Stands) s.Occupant = null;
        _depInterval = 3600.0 / Math.Max(1, def.HubDepPerHr);
        _depTimer = _depInterval * 0.3;
        _towTimer = 60;
        _minParked = Math.Max(5, def.ParkedAtStart - 2);

        var free = Stands.OrderBy(_ => _rng.Next()).Take(def.ParkedAtStart).ToList();
        foreach (var s in free) Park(s, RandomCallsign(), RandomType(), _rng.NextDouble() * 500);

        string[] kinds = { "FUEL", "BUS", "TUG", "CAT", "BAG", "FLW", "BAG", "BUS", "FUEL", "TUG" };
        var count = def.Key == "NIGHT" ? 5 : 10;
        for (var k = 0; k < count; k++)
        {
            var v = new GroundVehicle
            {
                Kind = kinds[k], Name = $"{kinds[k]} {k + 1}", S = _rng.NextDouble() * LoopLength,
                Speed = 7 + _rng.NextDouble() * 4,
            };
            v.Target = (v.S + 200 + _rng.NextDouble() * 900) % LoopLength;
            Vehicles.Add(v);
        }
    }

    private string RandomCallsign()
    {
        var al = _world.Airlines[_rng.Next(_world.Airlines.Length)];
        return al.Code + _rng.Next(100, 999);
    }

    private string RandomType()
    {
        string[] t = { "AL32", "AL21", "T738", "NR90", "AL32", "T738", "AL35", "T780", "NR70" };
        return t[_rng.Next(t.Length)];
    }

    private double Span(string type) => _world.Types.FirstOrDefault(t => t.Code == type)?.SpanM ?? 36;

    private void Park(Stand s, string callsign, string type, double parkedFor)
    {
        var a = new GroundAircraft
        {
            Id = _nextId++, Callsign = callsign, TypeCode = type, State = GroundState.Parked, Stand = s,
            Pos = s.Pos, Hdg = s.North ? 180 : 0, Timer = parkedFor, SpanM = Span(type),
        };
        s.Occupant = a;
        Aircraft.Add(a);
    }

    /// <summary>Called by the airspace engine when an arrival touches down at the hub.</summary>
    public void AddArrival(string callsign, string type)
    {
        var stand = Stands.Where(s => s.Occupant == null).OrderBy(_ => _rng.Next()).FirstOrDefault();
        if (stand == null) return;
        if (Aircraft.Any(a => a.State == GroundState.Landing)) return;
        var a = new GroundAircraft
        {
            Id = _nextId++, Callsign = callsign, TypeCode = type, State = GroundState.Landing, Stand = stand,
            Pos = new Vec2(2700, RwyNorthY), Hdg = 270, Speed = 68, SpanM = Span(type),
        };
        stand.Occupant = a;
        Aircraft.Add(a);
    }

    private List<Vec2> Route(SurfaceNode from, SurfaceNode to)
    {
        var prev = new Dictionary<SurfaceNode, SurfaceNode>();
        var seen = new HashSet<SurfaceNode> { from };
        var q = new Queue<SurfaceNode>();
        q.Enqueue(from);
        while (q.Count > 0)
        {
            var u = q.Dequeue();
            if (u == to) break;
            foreach (var v in u.Out)
                if (seen.Add(v)) { prev[v] = u; q.Enqueue(v); }
        }
        var path = new List<Vec2>();
        if (!seen.Contains(to)) return path;
        for (var c = to; ; c = prev[c])
        {
            path.Add(c.Pos);
            if (c == from) break;
        }
        path.Reverse();
        return path;
    }

    public void Step(double dt)
    {
        while (dt > 1e-6)
        {
            var h = Math.Min(dt, 1.0);
            StepCore(h);
            dt -= h;
        }
    }

    private bool Blocked(GroundAircraft a)
    {
        var dir = Vec2.FromBearing(a.Hdg);
        foreach (var o in Aircraft)
        {
            if (o == a || o.State is GroundState.Parked or GroundState.Landing or GroundState.Takeoff) continue;
            var r = o.Pos - a.Pos;
            var d = r.Length;
            if (d > 110 || d < 1) continue;
            if (Vec2.Dot(r, dir) / d > 0.6) return true;
        }
        return false;
    }

    private bool Follow(GroundAircraft a, double h, double cruise)
    {
        if (a.PathIndex >= a.Path.Count) return true;
        var target = Blocked(a) ? 0 : cruise;
        a.Speed += Geo.Clamp(target - a.Speed, -4 * h, 1.6 * h);
        var move = a.Speed * h;
        while (move > 0 && a.PathIndex < a.Path.Count)
        {
            var tp = a.Path[a.PathIndex];
            var d = Vec2.Dist(a.Pos, tp);
            if (d <= move)
            {
                a.Pos = tp;
                move -= d;
                a.PathIndex++;
            }
            else
            {
                var want = Geo.Bearing(a.Pos, tp);
                a.Hdg = Geo.Norm360(a.Hdg + Geo.Clamp(Geo.AngleDiff(a.Hdg, want), -40 * h, 40 * h));
                a.Pos += (tp - a.Pos) * (move / d);
                move = 0;
            }
        }
        return a.PathIndex >= a.Path.Count;
    }

    private void StepCore(double h)
    {
        _depTimer -= h;
        if (_depTimer <= 0)
        {
            _depTimer = _depInterval * (0.7 + _rng.NextDouble() * 0.6);
            var ready = Aircraft.Where(a => a.State == GroundState.Parked && a.Timer > 240).OrderByDescending(a => a.Timer).FirstOrDefault();
            if (ready != null)
            {
                ready.State = GroundState.Pushback;
                ready.Timer = 0;
                // A turned-round aircraft leaves under a new flight number.
                ready.Callsign = ready.Callsign[..3] + _rng.Next(100, 999);
                Notice?.Invoke($"{ready.Callsign} PUSHBACK APPROVED STAND {ready.Stand!.Name}");
            }
            else
            {
                var stand = Stands.Where(s => s.Occupant == null).OrderBy(_ => _rng.Next()).FirstOrDefault();
                if (stand != null && Aircraft.Count(a => a.State == GroundState.Parked) < 6)
                    Park(stand, RandomCallsign(), RandomType(), 200);
            }
        }

        // Keep the apron populated: aircraft are towed over from the remote stands as the pier empties.
        _towTimer -= h;
        if (_towTimer <= 0)
        {
            _towTimer = 70 + _rng.NextDouble() * 110;
            if (Aircraft.Count(a => a.State == GroundState.Parked) < _minParked)
            {
                var stand = Stands.Where(s => s.Occupant == null).OrderBy(_ => _rng.Next()).FirstOrDefault();
                if (stand != null)
                {
                    Park(stand, RandomCallsign(), RandomType(), _rng.NextDouble() * 120);
                    Notice?.Invoke($"{stand.Occupant!.Callsign} TOWED ONTO STAND {stand.Name}");
                }
            }
        }

        for (var i = Aircraft.Count - 1; i >= 0; i--)
        {
            var a = Aircraft[i];
            switch (a.State)
            {
                case GroundState.Parked:
                    a.Timer += h;
                    break;

                case GroundState.Landing:
                {
                    // Roll out on 27R, then leave at the first exit the aircraft can make.
                    if (a.Pos.X < 1500) a.Speed = Math.Max(14, a.Speed - 2.3 * h);
                    a.Pos = new Vec2(a.Pos.X - a.Speed * h, RwyNorthY);
                    foreach (var exit in new[] { "R3", "R2", "R1" })
                    {
                        var n = _nodes[exit];
                        if (a.Speed <= 16 && a.Pos.X <= n.Pos.X + 30 && a.Pos.X >= n.Pos.X - 80)
                        {
                            a.State = GroundState.TaxiIn;
                            a.Path = Route(n, a.Stand!.Lane);
                            a.Path.Add(a.Stand.Pos);
                            a.PathIndex = 0;
                            break;
                        }
                    }
                    if (a.Pos.X < -1780) { a.State = GroundState.TaxiIn; a.Path = Route(_nodes["R1"], a.Stand!.Lane); a.Path.Add(a.Stand.Pos); a.PathIndex = 0; }
                    break;
                }

                case GroundState.TaxiIn:
                    if (Follow(a, h, 13))
                    {
                        a.State = GroundState.Parked;
                        a.Speed = 0;
                        a.Timer = 0;
                        a.Hdg = a.Stand!.North ? 180 : 0;
                        Notice?.Invoke($"{a.Callsign} ON STAND {a.Stand.Name}");
                    }
                    break;

                case GroundState.Pushback:
                {
                    var lane = a.Stand!.Lane.Pos;
                    var d = Vec2.Dist(a.Pos, lane);
                    if (d > 3) a.Pos += (lane - a.Pos) * Math.Min(1, 2.2 * h / d);
                    else
                    {
                        a.Timer += h;
                        a.Hdg = Geo.Norm360(a.Hdg + Geo.Clamp(Geo.AngleDiff(a.Hdg, 90), -9 * h, 9 * h));
                        if (a.Timer > 14)
                        {
                            a.State = GroundState.TaxiOut;
                            a.Path = Route(a.Stand.Lane, _nodes["H27L"]);
                            a.PathIndex = 1;
                            a.Stand.Occupant = null;
                            a.Stand = null;
                        }
                    }
                    break;
                }

                case GroundState.TaxiOut:
                    if (Follow(a, h, 13))
                    {
                        a.Speed = 0;
                        if (!Aircraft.Any(o => o != a && o.State is GroundState.LineUp or GroundState.Takeoff))
                        {
                            a.State = GroundState.LineUp;
                            a.Path = new List<Vec2> { _nodes["L27L"].Pos };
                            a.PathIndex = 0;
                            a.Timer = 0;
                        }
                    }
                    break;

                case GroundState.LineUp:
                    if (Follow(a, h, 7))
                    {
                        a.Hdg = Geo.Norm360(a.Hdg + Geo.Clamp(Geo.AngleDiff(a.Hdg, 270), -14 * h, 14 * h));
                        a.Timer += h;
                        if (a.Timer > 12)
                        {
                            a.State = GroundState.Takeoff;
                            a.Speed = 2;
                            a.Hdg = 270;
                            Notice?.Invoke($"{a.Callsign} CLEARED TAKE-OFF RWY 27L");
                        }
                    }
                    break;

                case GroundState.Takeoff:
                    a.Speed = Math.Min(84, a.Speed + 2.4 * h);
                    a.Pos = new Vec2(a.Pos.X - a.Speed * h, RwySouthY);
                    if (a.Pos.X < -1500)
                    {
                        Aircraft.RemoveAt(i);
                        TookOff?.Invoke(a.Callsign, a.TypeCode);
                    }
                    break;
            }
        }

        foreach (var v in Vehicles)
        {
            if (v.Wait > 0) { v.Wait -= h; }
            else
            {
                var ahead = (v.Target - v.S + LoopLength) % LoopLength;
                var step = v.Speed * h;
                if (ahead <= step)
                {
                    v.S = v.Target;
                    v.Wait = 25 + _rng.NextDouble() * 70;
                    v.Target = (v.S + 150 + _rng.NextDouble() * 1400) % LoopLength;
                }
                else v.S = (v.S + step) % LoopLength;
            }
            var k = 1;
            while (k < LoopDist.Length - 1 && LoopDist[k] < v.S) k++;
            var seg = LoopDist[k] - LoopDist[k - 1];
            var t = seg <= 0 ? 0 : (v.S - LoopDist[k - 1]) / seg;
            v.Pos = ServiceLoop[k - 1] + (ServiceLoop[k] - ServiceLoop[k - 1]) * t;
            v.Hdg = Geo.Bearing(ServiceLoop[k - 1], ServiceLoop[k]);
        }
    }
}
