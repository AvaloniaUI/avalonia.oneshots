using System;
using System.Collections.Generic;
using System.Linq;

namespace AtcSimulator.Simulation;

public enum FixKind { Waypoint, Boundary, Airport }

public sealed class Fix
{
    public required string Name { get; init; }
    public required Vec2 Pos { get; init; }
    public FixKind Kind { get; init; }
    public Airport? Airport { get; init; }
    public string Adjacent { get; init; } = "";
    public List<Fix> Links { get; } = new();
}

/// <summary>A runway. <see cref="Low"/> is the designator used when flying <see cref="HeadingDeg"/>.</summary>
public sealed record Runway(string Low, string High, double HeadingDeg, double LengthNm, Vec2 Offset);

public sealed class Airport
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required Vec2 Pos { get; init; }
    public int ElevFt { get; init; }
    public bool Major { get; init; }
    public required Runway[] Runways { get; init; }
    public Fix Node { get; set; } = null!;
    public double NextSlot { get; set; }

    /// <summary>Landing heading and designator for a wind blowing from <paramref name="windFrom"/>.</summary>
    public (double Heading, string Name) LandingRunway(double windFrom)
    {
        var best = (Heading: Runways[0].HeadingDeg, Name: Runways[0].Low);
        var bestDiff = double.MaxValue;
        foreach (var r in Runways.Take(Major ? 2 : Runways.Length))
        {
            var d1 = Math.Abs(Geo.AngleDiff(r.HeadingDeg, windFrom));
            if (d1 < bestDiff) { bestDiff = d1; best = (r.HeadingDeg, r.Low); }
            var rec = Geo.Norm360(r.HeadingDeg + 180);
            var d2 = Math.Abs(Geo.AngleDiff(rec, windFrom));
            if (d2 < bestDiff) { bestDiff = d2; best = (rec, r.High); }
        }
        return best;
    }
}

public sealed record Airway(string Name, Fix[] Fixes);

public sealed class Sector
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required Vec2[] Poly { get; init; }
    public int FloorFl { get; init; }
    public int CeilFl { get; init; }
    public required string Freq { get; init; }
    public int Capacity { get; init; }
    public Vec2 LabelPos { get; init; }
    public int Count { get; set; }
    public bool Contains(Vec2 p) => Geo.PointInPoly(p, Poly);
}

public sealed record ControlZone(string Name, Vec2[] Poly, string Limits, string Freq);

public sealed record AircraftType(
    string Code, string Name, string Maker, char Wake, int CruiseKt, int CeilingFl, int ClimbFpm,
    double SpanM, double LengthM, int MtowT, string Engines, int Seats);

public sealed record Airline(string Code, string Name, string Telephony);

/// <summary>
/// The fictional airspace. Every name, position and designator here is invented; the coastline, islands,
/// lakes and rivers are grown from a handful of control points with seeded midpoint displacement.
/// </summary>
public sealed class World
{
    public static World Instance { get; } = new();

    public const double Extent = 330;

    public List<Vec2[]> Land { get; } = new();
    public List<Vec2[]> Lakes { get; } = new();
    public List<Vec2[]> Rivers { get; } = new();
    public List<Airport> Airports { get; } = new();
    public List<Fix> Fixes { get; } = new();
    public List<Airway> Airways { get; } = new();
    public List<Sector> Sectors { get; } = new();
    public List<ControlZone> Zones { get; } = new();
    public List<(Fix A, Fix B)> Links { get; } = new();
    public Airport Hub => Airports[0];

    public AircraftType[] Types { get; } =
    {
        new("AL32", "Aldane 320 Meridian", "Aldane Aerospace", 'M', 452, 390, 2400, 35.8, 37.6, 78, "2 x TF-56 turbofan", 180),
        new("AL21", "Aldane 210 Courier", "Aldane Aerospace", 'M', 446, 390, 2600, 34.1, 33.8, 68, "2 x TF-52 turbofan", 144),
        new("AL35", "Aldane 350 Longreach", "Aldane Aerospace", 'H', 488, 430, 2000, 64.7, 66.8, 280, "2 x TF-97 turbofan", 325),
        new("T780", "Tessel 780 Stratus", "Tessel Aircraft Works", 'H', 490, 430, 2100, 60.1, 62.8, 254, "2 x GX-74 turbofan", 296),
        new("T738", "Tessel 738 Cirrus", "Tessel Aircraft Works", 'M', 450, 410, 2300, 35.8, 39.5, 79, "2 x CK-7 turbofan", 186),
        new("NR90", "Norrin Regional 90", "Norrin Flygindustri", 'M', 428, 390, 2500, 28.7, 36.2, 47, "2 x PT-19 turbofan", 96),
        new("C210", "Corvid 210 Turboprop", "Corvid Regional", 'M', 286, 250, 1500, 27.1, 27.2, 23, "2 x KW-127 turboprop", 70),
        new("H400", "Halvard 400 Freighter", "Halvard Heavy Lift", 'H', 474, 410, 1700, 64.4, 70.7, 396, "4 x RB-21 turbofan", 0),
        new("NR70", "Norrin Regional 70", "Norrin Flygindustri", 'M', 420, 370, 2600, 26.0, 29.9, 37, "2 x PT-17 turbofan", 76),
    };

    public Airline[] Airlines { get; } =
    {
        new("NVA", "Nordvale Air", "NORDVALE"), new("KST", "Kestrel Airways", "KESTREL"),
        new("ORL", "Orlan Atlantic", "ORLAN"), new("TVS", "Tavros Air Lines", "TAVROS"),
        new("HLX", "Helix Regional", "HELIX"), new("MRD", "Meridian Skyways", "MERIDIAN"),
        new("SLN", "Solenne", "SOLENNE"), new("AUK", "Auk Island Air", "AUK"),
        new("QNT", "Quanta Cargo", "QUANTA"), new("VMX", "Valmere Express", "VALEX"),
    };

    public (string Code, string Name)[] Remote { get; } =
    {
        ("QOST", "Ostmark"), ("QWEX", "Wexley"), ("QNOR", "Norrvik"), ("QSUD", "Sudholm"),
        ("QISL", "Isleby"), ("QKAR", "Karsund"), ("QPEL", "Pellan"), ("QDRA", "Dravik"),
    };

    private readonly Dictionary<string, Fix> _byName = new();
    private readonly Dictionary<(Fix, Fix), List<Fix>?> _routeCache = new();

    private World()
    {
        BuildGeography();
        BuildAirports();
        BuildFixes();
        BuildAirways();
        BuildSectors();
    }

    public Fix Fix(string name) => _byName[name];
    public Airport Airport(string code) => Airports.First(a => a.Code == code);
    public IEnumerable<Fix> BoundaryFixes => Fixes.Where(f => f.Kind == FixKind.Boundary);

    public Sector? SectorAt(Vec2 p)
    {
        foreach (var s in Sectors)
            if (s.Contains(p)) return s;
        return null;
    }

    public ControlZone? ZoneAt(Vec2 p)
    {
        foreach (var z in Zones)
            if (Geo.PointInPoly(p, z.Poly)) return z;
        return null;
    }

    // ───────────────────────────── geography ─────────────────────────────

    private static List<Vec2> Fractal(IReadOnlyList<Vec2> pts, bool closed, int levels, double rough, Random rng)
    {
        var cur = pts.ToList();
        for (var l = 0; l < levels; l++)
        {
            var next = new List<Vec2>(cur.Count * 2);
            var n = cur.Count;
            var segs = closed ? n : n - 1;
            for (var i = 0; i < segs; i++)
            {
                var a = cur[i];
                var b = cur[(i + 1) % n];
                next.Add(a);
                var d = b - a;
                var len = d.Length;
                var mid = (a + b) * 0.5;
                if (len > 1e-6)
                {
                    var nrm = new Vec2(-d.Y / len, d.X / len);
                    mid += nrm * ((rng.NextDouble() * 2 - 1) * len * rough);
                }
                next.Add(mid);
            }
            if (!closed) next.Add(cur[^1]);
            cur = next;
        }
        return cur;
    }

    private static Vec2[] Blob(Vec2 c, double rx, double ry, double rot, Random rng, int levels = 4, double rough = 0.2)
    {
        var pts = new List<Vec2>();
        const int n = 9;
        var cr = Math.Cos(rot);
        var sr = Math.Sin(rot);
        for (var i = 0; i < n; i++)
        {
            var a = i * 2 * Math.PI / n;
            var k = 0.78 + rng.NextDouble() * 0.44;
            var x = Math.Cos(a) * rx * k;
            var y = Math.Sin(a) * ry * k;
            pts.Add(new Vec2(c.X + x * cr - y * sr, c.Y + x * sr + y * cr));
        }
        return Fractal(pts, true, levels, rough, rng).ToArray();
    }

    private void BuildGeography()
    {
        var rng = new Random(4711);

        Vec2[] coast =
        {
            new(-460, -64), new(-360, -50), new(-300, -72), new(-248, -46), new(-214, -6), new(-180, -24),
            new(-150, -58), new(-122, -50), new(-96, -70), new(-70, -40), new(-58, 2), new(-34, 30),
            new(-12, 34), new(-2, 20), new(2, 9), new(7, 22), new(22, 40), new(48, 52), new(72, 44),
            new(90, 66), new(104, 102), new(94, 138), new(108, 176), new(146, 196), new(184, 178),
            new(204, 136), new(192, 98), new(214, 72), new(256, 84), new(310, 62), new(370, 86), new(460, 70),
        };
        var main = Fractal(coast, false, 5, 0.2, rng);
        // Run the mainland well past the edge of coverage so its closing edges are never on screen.
        main.Insert(0, new Vec2(-3000, -64));
        main.Add(new Vec2(3000, 70));
        main.Add(new Vec2(3000, -3000));
        main.Add(new Vec2(-3000, -3000));
        Land.Add(main.ToArray());

        Land.Add(Blob(new Vec2(-120, 110), 40, 22, 0.35, rng, 5, 0.22));   // Skelder
        Land.Add(Blob(new Vec2(-42, 96), 9, 6, 1.1, rng));
        Land.Add(Blob(new Vec2(-206, 62), 14, 9, -0.4, rng));
        Land.Add(Blob(new Vec2(42, 122), 7, 5, 0.2, rng));
        Land.Add(Blob(new Vec2(-152, 172), 12, 7, 0.9, rng));
        Land.Add(Blob(new Vec2(236, 152), 16, 10, -0.6, rng));
        Land.Add(Blob(new Vec2(-268, 150), 10, 15, 0.1, rng));
        Land.Add(Blob(new Vec2(-74, 148), 5, 4, 0.0, rng, 3));
        Land.Add(Blob(new Vec2(-252, 12), 6, 4, 0.5, rng, 3));
        Land.Add(Blob(new Vec2(14, 62), 4, 3, 0.3, rng, 3));

        Lakes.Add(Blob(new Vec2(-62, -122), 10, 5, 0.5, rng, 3, 0.18));
        Lakes.Add(Blob(new Vec2(152, -62), 13, 7, -0.3, rng, 3, 0.18));
        Lakes.Add(Blob(new Vec2(58, -196), 9, 6, 0.1, rng, 3, 0.18));
        Lakes.Add(Blob(new Vec2(-252, -142), 11, 6, 0.8, rng, 3, 0.18));
        Lakes.Add(Blob(new Vec2(150, 128), 6, 9, 0.2, rng, 3, 0.18));
        Lakes.Add(Blob(new Vec2(-124, 106), 7, 3, 0.4, rng, 3, 0.18));

        void River(params Vec2[] pts) => Rivers.Add(Fractal(pts, false, 4, 0.16, rng).ToArray());
        River(new(124, -186), new(92, -142), new(70, -102), new(42, -70), new(22, -40), new(9, -12), new(2, 9));
        River(new(-204, -206), new(-172, -152), new(-142, -112), new(-128, -78), new(-122, -50));
        River(new(244, -124), new(226, -62), new(236, -12), new(222, 40), new(214, 72));
        River(new(-44, -152), new(-12, -112), new(20, -82), new(42, -70));
        River(new(152, -62), new(120, -40), new(92, -22), new(60, -30), new(22, -40));
        River(new(150, 128), new(142, 160), new(146, 196));
        River(new(-62, -122), new(-84, -96), new(-96, -70));
        River(new(300, -150), new(280, -90), new(244, -124));
    }

    // ───────────────────────────── airports ─────────────────────────────

    private void BuildAirports()
    {
        Airports.Add(new Airport
        {
            Code = "QVAL", Name = "Valmere International", Pos = new Vec2(0, 0), ElevFt = 60, Major = true,
            Runways = new[]
            {
                new Runway("09L", "27R", 90, 1.95, new Vec2(0.0, 0.33)),
                new Runway("09R", "27L", 90, 1.95, new Vec2(0.16, -0.38)),
                new Runway("04", "22", 40, 1.3, new Vec2(-1.35, -0.05)),
            },
        });
        Airports.Add(new Airport
        {
            Code = "QVLC", Name = "Valmere City", Pos = new Vec2(24, -16), ElevFt = 110,
            Runways = new[] { new Runway("06", "24", 60, 1.1, new Vec2(0, 0)) },
        });
        Airports.Add(new Airport
        {
            Code = "QARN", Name = "Arnholt", Pos = new Vec2(-30, -20), ElevFt = 240,
            Runways = new[] { new Runway("11", "29", 110, 1.2, new Vec2(0, 0)) },
        });
        Airports.Add(new Airport
        {
            Code = "QTOR", Name = "Torhaven", Pos = new Vec2(-112, -68), ElevFt = 35, Major = true,
            Runways = new[] { new Runway("07", "25", 70, 1.6, new Vec2(0, 0)), new Runway("16", "34", 160, 1.2, new Vec2(0.5, 0.4)) },
        });
        Airports.Add(new Airport
        {
            Code = "QBRN", Name = "Brennick", Pos = new Vec2(224, 30), ElevFt = 410, Major = true,
            Runways = new[] { new Runway("08", "26", 80, 1.7, new Vec2(0, 0)) },
        });
        Airports.Add(new Airport
        {
            Code = "QSKE", Name = "Skelder Island", Pos = new Vec2(-116, 112), ElevFt = 20,
            Runways = new[] { new Runway("12", "30", 120, 1.0, new Vec2(0, 0)) },
        });
        Airports.Add(new Airport
        {
            Code = "QHAL", Name = "Halvik", Pos = new Vec2(142, 150), ElevFt = 180,
            Runways = new[] { new Runway("10", "28", 100, 1.2, new Vec2(0, 0)) },
        });
        Airports.Add(new Airport
        {
            Code = "QMOR", Name = "Morvane", Pos = new Vec2(80, -150), ElevFt = 890,
            Runways = new[] { new Runway("08", "26", 80, 1.3, new Vec2(0, 0)) },
        });
        Airports.Add(new Airport
        {
            Code = "QLUN", Name = "Lundby", Pos = new Vec2(-232, -122), ElevFt = 520,
            Runways = new[] { new Runway("06", "24", 60, 1.2, new Vec2(0, 0)) },
        });
    }

    // ───────────────────────────── fixes and airways ─────────────────────────────

    private Fix AddFix(string name, double x, double y, FixKind kind = FixKind.Waypoint, string adjacent = "")
    {
        var f = new Fix { Name = name, Pos = new Vec2(x, y), Kind = kind, Adjacent = adjacent };
        Fixes.Add(f);
        _byName[name] = f;
        return f;
    }

    private void BuildFixes()
    {
        AddFix("GARIX", -36, 38); AddFix("FENOL", 40, 48); AddFix("DELVO", 44, -40); AddFix("CODAN", -44, -46);
        AddFix("HULBA", 2, 72); AddFix("KEVAN", 72, 4); AddFix("LUMOR", 6, -74); AddFix("MIRNA", -76, -4);
        AddFix("NOVIK", -112, 44); AddFix("ORBAS", -60, 124); AddFix("PELGA", 32, 142); AddFix("RISKA", 102, 78);
        AddFix("SOLEN", 152, 22); AddFix("TAVRO", 142, -72); AddFix("ULMIX", 62, -132); AddFix("VERDA", -32, -142);
        AddFix("WOLTA", -124, -124); AddFix("XENOR", -184, -32); AddFix("YARLO", -192, 112); AddFix("ZIMBA", -102, 184);
        AddFix("ALMIR", 152, 112); AddFix("BERUX", 212, -42); AddFix("EKRIS", -252, 42); AddFix("IDRAN", 12, 204);
        AddFix("JOLTE", 202, -152); AddFix("QUENT", -172, -184);

        AddFix("NORVA", -62, 268, FixKind.Boundary, "NORRVIK CTL");
        AddFix("BOREL", 72, 272, FixKind.Boundary, "NORRVIK CTL");
        AddFix("ELKIN", 236, 224, FixKind.Boundary, "KARSUND CTL");
        AddFix("OSTER", 300, 62, FixKind.Boundary, "OSTMARK CTL");
        AddFix("EKRAN", 298, -72, FixKind.Boundary, "OSTMARK CTL");
        AddFix("SUDEL", 206, -244, FixKind.Boundary, "SUDHOLM CTL");
        AddFix("MERIX", 42, -272, FixKind.Boundary, "SUDHOLM CTL");
        AddFix("SOLAN", -92, -268, FixKind.Boundary, "SUDHOLM CTL");
        AddFix("WESPA", -246, -222, FixKind.Boundary, "WEXLEY CTL");
        AddFix("VESTA", -306, -42, FixKind.Boundary, "WEXLEY CTL");
        AddFix("LINDA", -300, 92, FixKind.Boundary, "ISLEBY OCEANIC");
        AddFix("ARKTO", -216, 232, FixKind.Boundary, "ISLEBY OCEANIC");

        foreach (var a in Airports)
        {
            var f = new Fix { Name = a.Code, Pos = a.Pos, Kind = FixKind.Airport, Airport = a };
            a.Node = f;
            Fixes.Add(f);
            _byName[a.Code] = f;
        }
    }

    private void Link(Fix a, Fix b)
    {
        if (a.Links.Contains(b)) return;
        a.Links.Add(b);
        b.Links.Add(a);
        Links.Add((a, b));
    }

    private void AddAirway(string name, params string[] fixes)
    {
        var arr = fixes.Select(Fix).ToArray();
        Airways.Add(new Airway(name, arr));
        for (var i = 0; i < arr.Length - 1; i++) Link(arr[i], arr[i + 1]);
    }

    private void Terminal(string airport, params string[] fixes)
    {
        var a = Fix(airport);
        foreach (var f in fixes) Link(a, Fix(f));
    }

    private void BuildAirways()
    {
        AddAirway("UN14", "ARKTO", "YARLO", "NOVIK", "MIRNA", "CODAN", "VERDA", "SOLAN");
        AddAirway("UN52", "NORVA", "ORBAS", "HULBA", "FENOL", "KEVAN", "TAVRO", "SUDEL");
        AddAirway("UL206", "LINDA", "YARLO", "ORBAS", "PELGA", "ALMIR", "ELKIN");
        AddAirway("UL410", "VESTA", "XENOR", "WOLTA", "VERDA", "LUMOR", "ULMIX", "TAVRO", "BERUX", "EKRAN");
        AddAirway("UM71", "BOREL", "PELGA", "FENOL", "DELVO", "ULMIX", "MERIX");
        AddAirway("UM93", "ELKIN", "ALMIR", "RISKA", "KEVAN", "DELVO", "LUMOR", "VERDA", "QUENT", "WESPA");
        AddAirway("UT33", "OSTER", "SOLEN", "KEVAN");
        AddAirway("UT35", "RISKA", "SOLEN", "BERUX");
        AddAirway("UT80", "ARKTO", "ZIMBA", "IDRAN", "BOREL");
        AddAirway("UT82", "ZIMBA", "ORBAS", "GARIX");
        AddAirway("UT84", "IDRAN", "HULBA");
        AddAirway("UP45", "LINDA", "EKRIS", "NOVIK", "GARIX", "HULBA");
        AddAirway("UP47", "EKRIS", "XENOR", "MIRNA");
        AddAirway("UP61", "WESPA", "QUENT", "WOLTA", "CODAN");
        AddAirway("UQ22", "SUDEL", "JOLTE", "TAVRO", "DELVO");
        AddAirway("UQ24", "MERIX", "ULMIX", "JOLTE", "BERUX");
        AddAirway("UQ90", "PELGA", "RISKA");
        AddAirway("UQ92", "XENOR", "NOVIK");

        Terminal("QVAL", "GARIX", "FENOL", "DELVO", "CODAN", "HULBA", "KEVAN", "LUMOR", "MIRNA");
        Terminal("QVLC", "DELVO", "KEVAN", "LUMOR", "FENOL");
        Terminal("QARN", "CODAN", "MIRNA", "GARIX");
        Terminal("QTOR", "WOLTA", "XENOR", "MIRNA", "CODAN");
        Terminal("QBRN", "SOLEN", "BERUX", "OSTER");
        Terminal("QSKE", "NOVIK", "YARLO", "ORBAS", "ZIMBA");
        Terminal("QHAL", "ALMIR", "PELGA", "ELKIN");
        Terminal("QMOR", "ULMIX", "TAVRO", "JOLTE");
        Terminal("QLUN", "QUENT", "XENOR", "WESPA");
    }

    /// <summary>Shortest path over the airway graph. Airports are never used as intermediate nodes.</summary>
    public List<Fix>? FindRoute(Fix from, Fix to)
    {
        if (_routeCache.TryGetValue((from, to), out var cached)) return cached;

        var dist = new Dictionary<Fix, double> { [from] = 0 };
        var prev = new Dictionary<Fix, Fix>();
        var queue = new PriorityQueue<Fix, double>();
        queue.Enqueue(from, 0);
        List<Fix>? result = null;
        while (queue.TryDequeue(out var u, out var du))
        {
            if (du > dist[u]) continue;
            if (u == to)
            {
                result = new List<Fix>();
                for (var c = to; ; c = prev[c])
                {
                    result.Add(c);
                    if (c == from) break;
                }
                result.Reverse();
                break;
            }
            if (u.Kind == FixKind.Airport && u != from) continue;
            foreach (var v in u.Links)
            {
                if (v.Kind == FixKind.Airport && v != to) continue;
                if (v.Kind == FixKind.Boundary && v != to) continue;
                var nd = du + Vec2.Dist(u.Pos, v.Pos);
                if (!dist.TryGetValue(v, out var old) || nd < old)
                {
                    dist[v] = nd;
                    prev[v] = u;
                    queue.Enqueue(v, nd);
                }
            }
        }
        _routeCache[(from, to)] = result;
        return result;
    }

    // ───────────────────────────── sectors and zones ─────────────────────────────

    private static Vec2[] Ring(Vec2 c, double r, int n, double rot = 0)
    {
        var pts = new Vec2[n];
        for (var i = 0; i < n; i++)
        {
            var a = rot + i * 2 * Math.PI / n;
            pts[i] = new Vec2(c.X + Math.Cos(a) * r, c.Y + Math.Sin(a) * r);
        }
        return pts;
    }

    private void BuildSectors()
    {
        const double e = Extent;
        Vec2 a = new(-64, 62), b = new(62, 72), c = new(92, -42), d = new(-10, -94), g = new(-112, -30);
        Vec2 at = new(-150, e), bt = new(190, e), cr = new(e, -80), db = new(40, -e), gl = new(-e, -120);

        Sectors.Add(new Sector
        {
            Code = "C6", Name = "CENTRAL", Poly = new[] { a, b, c, d, g }, FloorFl = 125, CeilFl = 660,
            Freq = "141.275", Capacity = 22, LabelPos = new Vec2(-66, 20),
        });
        Sectors.Add(new Sector
        {
            Code = "N1", Name = "NORD", Poly = new[] { a, at, bt, b }, FloorFl = 245, CeilFl = 660,
            Freq = "142.050", Capacity = 14, LabelPos = new Vec2(-20, 240),
        });
        Sectors.Add(new Sector
        {
            Code = "E2", Name = "OST", Poly = new[] { b, bt, new Vec2(e, e), cr, c }, FloorFl = 245, CeilFl = 660,
            Freq = "143.825", Capacity = 14, LabelPos = new Vec2(262, 130),
        });
        Sectors.Add(new Sector
        {
            Code = "S3", Name = "SYD", Poly = new[] { c, cr, new Vec2(e, -e), db, d }, FloorFl = 245, CeilFl = 660,
            Freq = "140.600", Capacity = 14, LabelPos = new Vec2(180, -205),
        });
        Sectors.Add(new Sector
        {
            Code = "W4", Name = "VEST", Poly = new[] { d, db, new Vec2(-e, -e), gl, g }, FloorFl = 245, CeilFl = 660,
            Freq = "144.350", Capacity = 12, LabelPos = new Vec2(-190, -235),
        });
        Sectors.Add(new Sector
        {
            Code = "H5", Name = "HAV", Poly = new[] { g, gl, new Vec2(-e, e), at, a }, FloorFl = 245, CeilFl = 660,
            Freq = "145.125", Capacity = 12, LabelPos = new Vec2(-270, 190),
        });

        Zones.Add(new ControlZone("VALMERE TMA", Ring(new Vec2(-2, -6), 46, 8, Math.PI / 8), "A025 - FL125", "139.900"));
        Zones.Add(new ControlZone("TORHAVEN TMA", Ring(new Vec2(-112, -68), 24, 6, 0.3), "A020 - FL095", "138.475"));
        Zones.Add(new ControlZone("BRENNICK TMA", Ring(new Vec2(224, 30), 24, 6, 0.1), "A020 - FL095", "138.150"));
    }
}
