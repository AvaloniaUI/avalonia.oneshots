using System;
using System.Collections.Generic;
using System.Linq;

namespace Taktwerk.Sim;

public enum FeatureKind
{
    Length,
    Diameter,
    Depth
}

/// <summary>An inspection characteristic with fictional tolerances and a fictional measured value.</summary>
public sealed class FeatureDef
{
    public string Name { get; }
    public FeatureKind Kind { get; }
    public Vec3 A { get; }
    public Vec3 B { get; }
    public Vec3 Offset { get; }
    public double Nominal { get; }
    public double TolPlus { get; }
    public double TolMinus { get; }
    public double Measured { get; }
    public string Note { get; }

    public FeatureDef(string name, FeatureKind kind, Vec3 a, Vec3 b, Vec3 offset, double nominal, double tolPlus,
        double tolMinus, double measured, string note)
    {
        Name = name;
        Kind = kind;
        A = a;
        B = b;
        Offset = offset;
        Nominal = nominal;
        TolPlus = tolPlus;
        TolMinus = tolMinus;
        Measured = measured;
        Note = note;
    }

    public double Deviation => Measured - Nominal;
    public bool InTolerance => Deviation <= TolPlus + 1e-9 && Deviation >= TolMinus - 1e-9;

    public static FeatureDef Len(string name, Vec3 a, Vec3 b, Vec3 offset, double nominal, double plus, double minus,
        double measured, string note) => new(name, FeatureKind.Length, a, b, offset, nominal, plus, minus, measured, note);

    public static FeatureDef Dia(string name, Vec3 centre, double radius, double nominal, double plus, double minus,
        double measured, string note) => new(name, FeatureKind.Diameter, centre,
        new Vec3(centre.X + radius, centre.Y, centre.Z), default, nominal, plus, minus, measured, note);

    public static FeatureDef Dep(string name, Vec3 top, Vec3 bottom, double nominal, double plus, double minus,
        double measured, string note) => new(name, FeatureKind.Depth, top, bottom, default, nominal, plus, minus, measured, note);
}

public enum AnomalyKind
{
    LoadSpike,
    Chatter,
    ThermalDrift,
    FeedDrop
}

public sealed class AnomalyDef
{
    public int OpNumber { get; }
    public double Frac { get; }
    public AnomalyKind Kind { get; }
    public double Duration { get; }
    public double Magnitude { get; }
    public string Title { get; }
    public string Detail { get; }

    public AnomalyDef(int opNumber, double frac, AnomalyKind kind, double duration, double magnitude, string title, string detail)
    {
        OpNumber = opNumber;
        Frac = frac;
        Kind = kind;
        Duration = duration;
        Magnitude = magnitude;
        Title = title;
        Detail = detail;
    }
}

/// <summary>A demonstration part: stock, target geometry, machining plan, features and telemetry quirks.</summary>
public abstract class ProjectDef
{
    public abstract string Name { get; }
    public abstract string Subtitle { get; }
    public abstract string ProgrammeNo { get; }
    public abstract string MaterialName { get; }
    public abstract MaterialLook Look { get; }
    public abstract int LookIndex { get; }
    public abstract double SizeX { get; }
    public abstract double SizeY { get; }
    public abstract double SizeZ { get; }
    public abstract double Grip { get; }
    public abstract double Floor { get; }
    public virtual double FeedFactor => 1;
    public virtual double LoadFactor => 1;
    public virtual double CentreX => 0;
    public virtual double CentreY => 0;
    public virtual int Seed => 1;

    /// <summary>Signed distance to the part outline in the XY plane, negative inside.</summary>
    public abstract double Sd(double x, double y);

    /// <summary>Finished surface height inside the outline.</summary>
    public abstract double Surface(double x, double y);

    public abstract void Plan(CamBuilder b);
    public abstract FeatureDef[] Features { get; }
    public abstract AnomalyDef[] Anomalies { get; }
    public abstract Hole[] Holes { get; }

    public double Target(double x, double y) =>
        Sd(x, y) > 0 ? Floor : Math.Max(Floor, Math.Min(0, Surface(x, y)));

    /// <summary>Fictional form deviation in micrometres for the inspection colour map.</summary>
    public double Deviation(double x, double y)
    {
        double s = Seed;
        return 13 * Math.Sin(x / 23.0 + s) * Math.Cos(y / 17.0 - s * 0.7)
               + 7 * Math.Sin((x + y) / 11.0 + s * 2.1)
               + 4 * Math.Cos((x - 2 * y) / 29.0)
               + 3 * (s % 2 == 0 ? 1 : -1);
    }

    protected IEnumerable<(double X, double Y)> ProbeTargets()
    {
        foreach (var f in Features)
        {
            if (f.Kind == FeatureKind.Diameter)
            {
                double r = Math.Abs(f.B.X - f.A.X);
                double inset = r > 6 ? r - 2.5 : r * 0.5;
                yield return (f.A.X + inset, f.A.Y);
                yield return (f.A.X - inset, f.A.Y);
            }
            else
            {
                yield return (f.A.X, f.A.Y);
                yield return (f.B.X, f.B.Y);
            }
        }
    }

    public static readonly ProjectDef[] All =
    {
        new BracketProject(), new HousingProject(), new ImpellerProject(), new PlateProject()
    };
}

// ------------------------------------------------------------------------------------------------

public sealed class BracketProject : ProjectDef
{
    public override string Name => "AEROSPACE WING RIB BRACKET";
    public override string Subtitle => "AX-7 · precision structural bracket";
    public override string ProgrammeNo => "7104";
    public override string MaterialName => "ALUMINIUM EN AW-7075 T651";
    public override MaterialLook Look => MaterialLook.Aluminium;
    public override int LookIndex => 0;
    public override double SizeX => 150;
    public override double SizeY => 100;
    public override double SizeZ => 42;
    public override double Grip => 10;
    public override double Floor => -30;
    public override int Seed => 3;

    public override double Sd(double x, double y)
    {
        double bar = Geo.Box(x, y, -45, 0, 22, 42, 9);
        double w = Geo.Lerp(32, 21, Math.Clamp((x + 40) / 95, 0, 1));
        double arm = Math.Max(Math.Abs(y) - w, Math.Max(-40 - x, x - 58));
        double boss = Geo.Circle(x, y, 47, 0, 24);
        return Math.Min(bar, Math.Min(arm, boss));
    }

    public override double Surface(double x, double y)
    {
        if (Sd(x, y) > -4) return -2;
        double z = -22;
        double rb = Math.Sqrt((x - 47) * (x - 47) + y * y);
        if (x > -22 && x < 31)
        {
            double d1 = Geo.Segment(x, y, -22, -24, 31, 10);
            double d2 = Geo.Segment(x, y, -22, 24, 31, -10);
            if (Math.Min(d1, d2) < 2.2) z = -7;
        }

        if (Math.Abs(x + 23) < 2.2 && Math.Abs(y) < 31) z = -2;
        if (rb < 16) z = -1;
        if (rb < 7) z = -26;
        if (Geo.Box(x, Math.Abs(y), -45, 29.5, 9, 9.5, 3) < 0) z = Math.Max(z, -9);

        if (Geo.Box(x, y, -45, 0, 11, 8, 4) < 0) z = -27;
        return z;
    }

    public override Hole[] Holes { get; } =
    {
        new(-45, -28, 6.8, -9, -31.5), new(-45, 28, 6.8, -9, -31.5), new(-8, 0, 6.8, -22, -31.5)
    };

    public override void Plan(CamBuilder b)
    {
        b.Op(10, OpKind.Facing, "FACING", 1, 9000, 2400);
        b.Face(-1, 34);
        b.Op(20, OpKind.Roughing, "ROUGHING", 2, 11000, 2200);
        b.RoughRaster(5, 11, 0.6, 0.8);
        b.Op(30, OpKind.RestRoughing, "REST ROUGHING", 4, 16000, 1500);
        b.RoughRaster(4.5, 3.6, 0.5, 0.5);
        b.Op(40, OpKind.Drilling, "DRILLING Ø6.8", 8, 5200, 420);
        b.Drill(Holes, 5);
        b.Op(50, OpKind.Contouring, "CONTOURING", 3, 14000, 1300);
        b.Contour(new[] { -10.0, -20.0, -30.0 });
        b.Op(60, OpKind.Finishing, "SURFACE FINISHING", 5, 18000, 1700);
        b.FinishRaster(1.5);
        b.Op(70, OpKind.Inspection, "INSPECTION", 12, 0, 3000, false);
        b.ProbePoints(ProbeTargets());
    }

    public override FeatureDef[] Features { get; } =
    {
        FeatureDef.Len("OVERALL LENGTH", new Vec3(-67, -42, -2), new Vec3(71, -42, -2), new Vec3(0, -9, 0), 138.00, 0.10, -0.10, 138.034, "Datum A to boss tangent"),
        FeatureDef.Len("FLANGE WIDTH", new Vec3(-67, -42, -2), new Vec3(-67, 42, -2), new Vec3(-9, 0, 0), 84.00, 0.10, -0.10, 83.962, "Across mounting bar"),
        FeatureDef.Dia("BOSS Ø32", new Vec3(47, 0, -1), 16, 32.000, 0.025, 0, 32.011, "Bearing boss, fit h7"),
        FeatureDef.Dia("BORE Ø14 H7", new Vec3(47, 0, -1), 7, 14.000, 0.018, 0, 14.021, "Pivot bore, oversize by 3 µm"),
        FeatureDef.Dep("BORE DEPTH", new Vec3(47, 0, -1), new Vec3(47, 0, -26), 25.00, 0.05, -0.05, 25.018, "From boss face"),
        FeatureDef.Dep("POCKET DEPTH", new Vec3(0, 19, -2), new Vec3(0, 19, -22), 20.00, 0.05, -0.05, 19.981, "Flange top to web floor"),
        FeatureDef.Len("HOLE SPACING", new Vec3(-45, -28, -9), new Vec3(-45, 28, -9), new Vec3(8, 0, 6), 56.000, 0.030, -0.030, 56.012, "Mounting pattern, basic")
    };

    public override AnomalyDef[] Anomalies { get; } =
    {
        new(20, 0.42, AnomalyKind.LoadSpike, 10, 24, "SPINDLE LOAD SPIKE", "Chip packing in the deep bar pocket"),
        new(50, 0.55, AnomalyKind.Chatter, 11, 3.2, "CHATTER DETECTED", "Thin flange wall resonating at 412 Hz"),
        new(60, 0.50, AnomalyKind.ThermalDrift, 70, 5.5, "THERMAL DRIFT", "Spindle growth compensation active")
    };
}

// ------------------------------------------------------------------------------------------------

public sealed class HousingProject : ProjectDef
{
    public override string Name => "BRASS INSTRUMENT HOUSING";
    public override string Subtitle => "CH-II · decorative chronometer housing";
    public override string ProgrammeNo => "2218";
    public override string MaterialName => "BRASS CuZn39Pb3";
    public override MaterialLook Look => MaterialLook.Brass;
    public override int LookIndex => 1;
    public override double SizeX => 120;
    public override double SizeY => 120;
    public override double SizeZ => 38;
    public override double Grip => 10;
    public override double Floor => -26;
    public override double FeedFactor => 0.95;
    public override double LoadFactor => 0.8;
    public override int Seed => 6;

    public override double Sd(double x, double y)
    {
        double r = Math.Sqrt(x * x + y * y), th = Math.Atan2(y, x);
        return r - (51 + 3 * Math.Cos(6 * th));
    }

    public override double Surface(double x, double y)
    {
        double r = Math.Sqrt(x * x + y * y), th = Math.Atan2(y, x);
        if (r > 46.5) return -18;
        if (r > 38)
        {
            double u = (r - 38) / 8.5;
            double z = -2 - 16 * Geo.Smooth(0, 1, u);
            double flute = 0.95 * (0.5 - 0.5 * Math.Cos(48 * th)) * Math.Sin(Math.PI * u);
            return z - flute;
        }

        if (r > 32) return -2;
        if (r > 28.5) return -8;
        double floor = -11;
        if (r < 7.5) floor = -6.5;
        for (int k = 0; k < 3; k++)
        {
            double a = Math.PI / 2 + k * 2 * Math.PI / 3;
            double dx = x - 17 * Math.Cos(a), dy = y - 17 * Math.Sin(a);
            if (dx * dx + dy * dy < 6.5 * 6.5) floor = -13.5;
        }

        return floor;
    }

    public override Hole[] Holes { get; } =
    {
        new(0, 0, 6.8, -6.5, -24),
        new(50, 0, 6.8, -18, -27.5),
        new(50 * Math.Cos(2 * Math.PI / 3), 50 * Math.Sin(2 * Math.PI / 3), 6.8, -18, -27.5),
        new(50 * Math.Cos(4 * Math.PI / 3), 50 * Math.Sin(4 * Math.PI / 3), 6.8, -18, -27.5)
    };

    private static IEnumerable<List<(double X, double Y)>> Rosette()
    {
        for (int k = 0; k < 5; k++)
        {
            var curve = new List<(double, double)>(400);
            for (int i = 0; i <= 380; i++)
            {
                double a = 2 * Math.PI * i / 380;
                double rho = 18.5 + 7.5 * Math.Cos(5 * a + k * 2 * Math.PI / 25);
                curve.Add((rho * Math.Cos(a), rho * Math.Sin(a)));
            }

            yield return curve;
        }
    }

    public override void Plan(CamBuilder b)
    {
        b.Op(10, OpKind.Roughing, "ROUGHING", 3, 12000, 1900);
        b.RoughRaster(4, 6.5, 0.5, 0.6);
        b.Op(20, OpKind.Contouring, "PROFILE CONTOURING", 4, 16000, 1200);
        b.Contour(new[] { -9.0, -18.0, -26.0 });
        b.Op(30, OpKind.Drilling, "DRILLING Ø6.8", 8, 6000, 520);
        b.Drill(Holes, 6);
        b.Op(40, OpKind.Finishing, "CONCENTRIC FINISHING", 5, 20000, 1800);
        b.FinishConcentric(0, 0, 56, 1.5, 1.5);
        b.Op(50, OpKind.Finishing, "BEZEL FLUTING", 6, 24000, 1300);
        b.FinishConcentric(0, 0, 47.5, 37, 0.8);
        b.Op(60, OpKind.Engraving, "GUILLOCHE ENGRAVING", 10, 15000, 900);
        b.Engrave(Rosette(), 0.9);
        b.Op(70, OpKind.Inspection, "INSPECTION", 12, 0, 3000, false);
        b.ProbePoints(ProbeTargets());
    }

    public override FeatureDef[] Features { get; } =
    {
        FeatureDef.Dia("FLANGE Ø108", new Vec3(0, 0, -18), 54, 108.00, 0.05, -0.05, 107.972, "Across the six lobes"),
        FeatureDef.Dia("BEZEL CROWN Ø76", new Vec3(0, 0, -2), 38, 76.00, 0.03, -0.03, 76.008, "Outer edge of the crown"),
        FeatureDef.Dia("DIAL RECESS Ø64", new Vec3(0, 0, -2), 32, 64.000, 0.030, 0, 64.019, "Crystal seat, fit H8"),
        FeatureDef.Dep("DIAL DEPTH", new Vec3(-20, 8, -2), new Vec3(-20, 8, -11), 9.00, 0.02, -0.02, 9.006, "Crown to dial floor"),
        FeatureDef.Dia("SUB-DIAL Ø13", new Vec3(0, 17, -11), 6.5, 13.00, 0.02, -0.02, 12.991, "Seconds register"),
        FeatureDef.Dep("CENTRE BOSS", new Vec3(5, 0, -6.5), new Vec3(5, 0, -11), 4.50, 0.02, -0.02, 4.512, "Arbor boss height"),
        FeatureDef.Dia("HOLE CIRCLE Ø100", new Vec3(0, 0, -18), 50, 100.00, 0.05, -0.05, 100.021, "Three mounting holes")
    };

    public override AnomalyDef[] Anomalies { get; } =
    {
        new(10, 0.30, AnomalyKind.Chatter, 9, 2.6, "CHATTER DETECTED", "Long reach into the dial recess"),
        new(40, 0.62, AnomalyKind.FeedDrop, 16, 0.4, "ADAPTIVE FEED REDUCTION", "Controller slowed across the fluted bezel"),
        new(60, 0.40, AnomalyKind.LoadSpike, 7, 14, "TOOL DEFLECTION", "Engraver crossing a sub-dial edge")
    };
}

// ------------------------------------------------------------------------------------------------

public sealed class ImpellerProject : ProjectDef
{
    public override string Name => "AUTOMOTIVE TURBO IMPELLER";
    public override string Subtitle => "TC-112 · compressor wheel, 7 + 7 blades";
    public override string ProgrammeNo => "5530";
    public override string MaterialName => "TITANIUM Ti-6Al-4V";
    public override MaterialLook Look => MaterialLook.Titanium;
    public override int LookIndex => 2;
    public override double SizeX => 124;
    public override double SizeY => 124;
    public override double SizeZ => 46;
    public override double Grip => 10;
    public override double Floor => -34;
    public override double FeedFactor => 0.6;
    public override double LoadFactor => 1.3;
    public override int Seed => 9;

    private const int Blades = 7;

    public override double Sd(double x, double y) => Math.Sqrt(x * x + y * y) - 56;

    public override double Surface(double x, double y)
    {
        double r = Math.Sqrt(x * x + y * y);
        if (r < 9) return -1;
        double u = (r - 9) / 47;
        double hub = -33 + 32 * Math.Pow(1 - u, 2.3);
        if (r < 12) return hub;
        double th = Math.Atan2(y, x);
        double top = -1.5 - 21.5 * Math.Pow(u, 1.25);
        double pitch = 2 * Math.PI / Blades;
        double a = th - 1.05 * u;
        double best = hub;

        double am = a - pitch * Math.Round(a / pitch);
        double arc = Math.Abs(am) * r;
        double mainTop = top - Math.Max(0, 16 - r) * 2.4;
        double zb = arc < 1.7 ? mainTop : mainTop - (arc - 1.7) * 2.6;
        if (zb > best) best = zb;

        if (r > 27)
        {
            double a2 = a - pitch / 2;
            double am2 = a2 - pitch * Math.Round(a2 / pitch);
            double arc2 = Math.Abs(am2) * r;
            double splitTop = top - 1.2 - Math.Max(0, 32 - r) * 2.0;
            double zs = arc2 < 1.5 ? splitTop : splitTop - (arc2 - 1.5) * 2.6;
            if (zs > best) best = zs;
        }

        return best;
    }

    public override Hole[] Holes { get; } = { new(0, 0, 10, -1, -35.5) };

    public override void Plan(CamBuilder b)
    {
        b.Op(10, OpKind.Roughing, "ROUGHING", 3, 6500, 1900);
        b.RoughRaster(4.5, 6.5, 0.6, 0.6);
        b.Op(20, OpKind.RestRoughing, "REST ROUGHING", 4, 9000, 1500);
        b.RoughRaster(4.5, 3.4, 0.45, 0.4);
        b.Op(30, OpKind.Drilling, "BORE DRILLING Ø10", 9, 2400, 420);
        b.Drill(Holes, 4);
        b.Op(40, OpKind.Contouring, "OUTER CONTOURING", 3, 6500, 1300);
        b.Contour(new[] { -12.0, -23.0, -34.0 });
        b.Op(50, OpKind.Finishing, "BLADE FINISHING", 6, 16000, 1700);
        b.FinishConcentric(0, 0, 58, 9.5, 1.15);
        b.Op(60, OpKind.Inspection, "INSPECTION", 12, 0, 3000, false);
        b.ProbePoints(ProbeTargets());
    }

    public override FeatureDef[] Features { get; } =
    {
        FeatureDef.Dia("WHEEL Ø112", new Vec3(0, 0, -33), 56, 112.00, 0.03, -0.03, 111.988, "Exducer diameter"),
        FeatureDef.Dia("HUB Ø18", new Vec3(0, 0, -1), 9, 18.00, 0.02, -0.02, 18.007, "Nose of the hub"),
        FeatureDef.Dia("BORE Ø10 H6", new Vec3(0, 0, -1), 5, 10.000, 0.009, 0, 10.006, "Shaft bore"),
        FeatureDef.Dep("WHEEL HEIGHT", new Vec3(-58, 0, -1), new Vec3(-58, 0, -33), 32.00, 0.05, -0.05, 32.021, "Nose to back face"),
        FeatureDef.Dep("BLADE TIP HEIGHT", new Vec3(28.3, 47.2, -22.5), new Vec3(28.3, 47.2, -33), 10.50, 0.08, -0.08, 10.443, "Exit height above the hub"),
        FeatureDef.Len("BLADE THICKNESS", new Vec3(31.9, 24.3, -14.3), new Vec3(29.7, 26.9, -14.3), new Vec3(0, 0, 9), 3.40, 0.10, -0.10, 3.47, "At mid chord")
    };

    public override AnomalyDef[] Anomalies { get; } =
    {
        new(10, 0.60, AnomalyKind.LoadSpike, 12, 28, "SPINDLE LOAD SPIKE", "Full width cut between two blades"),
        new(20, 0.35, AnomalyKind.Chatter, 10, 3.8, "CHATTER DETECTED", "Slender tool in the blade channel"),
        new(50, 0.30, AnomalyKind.ThermalDrift, 80, 7, "THERMAL DRIFT", "Titanium heat load on the spindle nose"),
        new(50, 0.72, AnomalyKind.Chatter, 9, 2.4, "BLADE TIP VIBRATION", "Thin blade tips ringing at the exducer")
    };
}

// ------------------------------------------------------------------------------------------------

public sealed class PlateProject : ProjectDef
{
    public override string Name => "MECHANICAL MOUNTING PLATE";
    public override string Subtitle => "MP-220 · gearbox mounting plate";
    public override string ProgrammeNo => "0942";
    public override string MaterialName => "STEEL 42CrMo4 +QT";
    public override MaterialLook Look => MaterialLook.Steel;
    public override int LookIndex => 3;
    public override double SizeX => 164;
    public override double SizeY => 114;
    public override double SizeZ => 30;
    public override double Grip => 8;
    public override double Floor => -20;
    public override double FeedFactor => 0.62;
    public override double LoadFactor => 1.2;
    public override int Seed => 12;

    public override double Sd(double x, double y)
    {
        double d = Geo.Box(x, y, 0, 0, 76, 51, 10);
        d = Math.Max(d, 9 - Math.Sqrt((x - 76) * (x - 76) + y * y));
        d = Math.Max(d, 9 - Math.Sqrt((x + 76) * (x + 76) + y * y));
        return d;
    }

    public override double Surface(double x, double y)
    {
        double z = -4;
        double ax = Math.Abs(x), ay = Math.Abs(y);
        if ((ax - 62) * (ax - 62) + (ay - 37) * (ay - 37) < 81) z = -1;
        if (Geo.Box(x, y, 0, 0, 27, 19, 8) < 0) z = -1;
        double rb = Math.Sqrt((ax - 46) * (ax - 46) + y * y);
        if (rb < 20.5) z = -1;
        if (rb < 16) z = -9;
        if (rb < 9) z = -20;
        if (Geo.Box(x, y, 0, 0, 21, 13, 6) < 0) z = -20;
        if (Geo.Segment(x, ay, -16, 36, 16, 36) < 4.5) z = -12;
        return z;
    }

    private static readonly Hole[] Small = BuildSmall();

    private static Hole[] BuildSmall()
    {
        var list = new List<Hole>();
        foreach (int sx in new[] { -1, 1 })
        foreach (int ox in new[] { -1, 1 })
        foreach (int oy in new[] { -1, 1 })
            list.Add(new Hole(sx * 46 + ox * 15.9, oy * 15.9, 6.8, -4, -21.5));
        return list.ToArray();
    }

    private static readonly Hole[] Large =
    {
        new(-62, -37, 10, -1, -21.5), new(62, -37, 10, -1, -21.5), new(62, 37, 10, -1, -21.5), new(-62, 37, 10, -1, -21.5)
    };

    public override Hole[] Holes { get; } = Small.Concat(Large).ToArray();

    public override void Plan(CamBuilder b)
    {
        b.Op(10, OpKind.Facing, "FACING", 1, 5200, 1500);
        b.Face(-1, 34);
        b.Op(20, OpKind.Roughing, "ROUGHING", 2, 6200, 1700);
        b.RoughRaster(3.4, 10.5, 0.5, 0.7);
        b.Op(30, OpKind.RestRoughing, "REST ROUGHING", 4, 9500, 1300);
        b.RoughRaster(3.4, 3.6, 0.4, 0.4);
        b.Op(40, OpKind.Drilling, "DRILLING Ø6.8", 8, 3200, 380);
        b.Drill(Small, 4);
        b.Op(50, OpKind.Drilling, "DRILLING Ø10", 9, 2400, 340);
        b.Drill(Large, 5);
        b.Op(60, OpKind.Tapping, "TAPPING M8", 11, 600, 1210);
        b.Tap(Small, 15);
        b.Op(70, OpKind.Contouring, "CONTOURING", 3, 8000, 1500);
        b.Contour(new[] { -7.0, -14.0, -20.0 });
        b.Op(80, OpKind.Finishing, "FLOOR FINISHING", 4, 12000, 1700);
        b.FinishRaster(2.6);
        b.Op(90, OpKind.Chamfering, "EDGE CHAMFERING", 10, 9000, 1300);
        b.ChamferOutline(1.6);
        b.Op(100, OpKind.Inspection, "INSPECTION", 12, 0, 3000, false);
        b.ProbePoints(ProbeTargets());
    }

    public override FeatureDef[] Features { get; } =
    {
        FeatureDef.Len("PLATE LENGTH", new Vec3(-76, -51, -4), new Vec3(76, -51, -4), new Vec3(0, -9, 0), 152.00, 0.05, -0.05, 152.018, "Datum B to far edge"),
        FeatureDef.Len("PLATE WIDTH", new Vec3(-76, -51, -4), new Vec3(-76, 51, -4), new Vec3(-9, 0, 0), 102.00, 0.05, -0.05, 101.979, "Datum C to far edge"),
        FeatureDef.Dia("BEARING SEAT Ø32 H7", new Vec3(46, 0, -1), 16, 32.000, 0.025, 0, 32.014, "Right hand seat"),
        FeatureDef.Dep("SEAT DEPTH", new Vec3(59, 0, -1), new Vec3(59, 0, -9), 8.00, 0.02, -0.02, 8.009, "Rim face to shoulder"),
        FeatureDef.Len("BORE SPACING", new Vec3(-46, 0, -1), new Vec3(46, 0, -1), new Vec3(0, 0, 16), 92.000, 0.015, -0.015, 92.011, "Shaft centre distance"),
        FeatureDef.Len("WINDOW LENGTH", new Vec3(-21, -13, -1), new Vec3(21, -13, -1), new Vec3(0, 0, 7), 42.00, 0.05, -0.05, 42.031, "Central window"),
        FeatureDef.Len("SLOT WIDTH", new Vec3(0, 31.5, -4), new Vec3(0, 40.5, -4), new Vec3(-24, 0, 0), 9.00, 0.05, 0, 9.062, "Adjustment slot, oversize by 12 µm"),
        FeatureDef.Dep("DATUM PAD HEIGHT", new Vec3(69.5, 37, -1), new Vec3(69.5, 37, -4), 3.00, 0.02, -0.02, 2.994, "Pad face above relief")
    };

    public override AnomalyDef[] Anomalies { get; } =
    {
        new(20, 0.25, AnomalyKind.LoadSpike, 11, 22, "SPINDLE LOAD SPIKE", "Hard spot in the forged blank"),
        new(40, 0.50, AnomalyKind.FeedDrop, 14, 0.45, "PECK CYCLE FEED DROP", "Chip evacuation limit in a deep hole"),
        new(70, 0.40, AnomalyKind.Chatter, 10, 3.0, "CHATTER DETECTED", "Interrupted cut at the edge notch"),
        new(80, 0.60, AnomalyKind.ThermalDrift, 60, 4.5, "THERMAL DRIFT", "Bed temperature rising after long cycle")
    };
}
