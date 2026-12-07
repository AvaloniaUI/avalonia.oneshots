using System;

namespace Taktwerk.Sim;

public enum ToolKind
{
    FaceMill,
    Rougher,
    EndMill,
    BallNose,
    SpotDrill,
    Drill,
    Chamfer,
    Tap,
    Probe
}

public sealed class ToolUse
{
    public string Job { get; }
    public string Date { get; }
    public double Minutes { get; }

    public ToolUse(string job, string date, double minutes)
    {
        Job = job;
        Date = date;
        Minutes = minutes;
    }
}

/// <summary>A fictional tool in the 12 pocket magazine.</summary>
public sealed class ToolDef
{
    public int Number { get; init; }
    public string Name { get; init; } = "";
    public string Short { get; init; } = "";
    public string Category { get; init; } = "";
    public ToolKind Kind { get; init; }
    public double Diameter { get; init; }
    public double ShankDiameter { get; init; }
    public double FluteLength { get; init; }

    /// <summary>Length from the holder nose down to the tool tip.</summary>
    public double Stickout { get; init; }

    public int Flutes { get; init; }
    public string Coating { get; init; } = "";
    public string Substrate { get; init; } = "";
    public string Holder { get; init; } = "";
    public string Article { get; init; } = "";
    public int MaxRpm { get; init; }
    public double LifeMinutes { get; init; }
    public double UsedMinutes { get; init; }
    public uint CoatingArgb { get; init; }
    public ToolUse[] History { get; init; } = Array.Empty<ToolUse>();

    public double Radius => Diameter / 2;
    public bool Cuts => Kind != ToolKind.Probe && Kind != ToolKind.Tap;
    public string Label => $"T{Number:00}";

    /// <summary>Height of the cutting profile above the tip at a distance d from the tool axis.</summary>
    public double Profile(double d)
    {
        switch (Kind)
        {
            case ToolKind.BallNose:
            {
                double r = Radius;
                double q = r * r - d * d;
                return q <= 0 ? r : r - Math.Sqrt(q);
            }
            case ToolKind.Drill:
                return d * 0.6;
            case ToolKind.SpotDrill:
            case ToolKind.Chamfer:
                return d;
            default:
                return 0;
        }
    }
}

public static class ToolLibrary
{
    /// <summary>Distance from the spindle nose to the bottom of the holder.</summary>
    public const double HolderLength = 50;

    public static readonly ToolDef[] All =
    {
        new()
        {
            Number = 1, Name = "FACE MILL Ø50", Short = "FACE MILL Ø50", Category = "MILLING CUTTER", Kind = ToolKind.FaceMill,
            Diameter = 50, ShankDiameter = 22, FluteLength = 20, Stickout = 52, Flutes = 5,
            Coating = "PVD TiAlN", Substrate = "5 × indexable carbide insert", Holder = "HSK-A63 shell mill arbor",
            Article = "TW-FM50-5W", MaxRpm = 12000, LifeMinutes = 480, UsedMinutes = 131, CoatingArgb = 0xFFB8905A,
            History = new[] { new ToolUse("MP-220 plate, lot 14", "02.12", 38), new ToolUse("AX-7 bracket, lot 08", "30.11", 41), new ToolUse("Fixture base FB-3", "27.11", 52) }
        },
        new()
        {
            Number = 2, Name = "ROUGHING END MILL Ø16", Short = "ROUGHER Ø16", Category = "MILLING CUTTER", Kind = ToolKind.Rougher,
            Diameter = 16, ShankDiameter = 16, FluteLength = 34, Stickout = 56, Flutes = 4,
            Coating = "AlCrN", Substrate = "Solid carbide, serrated", Holder = "HSK-A63 hydraulic chuck",
            Article = "TW-RM16-4K", MaxRpm = 14000, LifeMinutes = 360, UsedMinutes = 198, CoatingArgb = 0xFF4A4658,
            History = new[] { new ToolUse("AX-7 bracket, lot 08", "30.11", 74), new ToolUse("MP-220 plate, lot 13", "28.11", 66), new ToolUse("Manifold block M-9", "24.11", 58) }
        },
        new()
        {
            Number = 3, Name = "END MILL Ø10", Short = "END MILL Ø10", Category = "MILLING CUTTER", Kind = ToolKind.EndMill,
            Diameter = 10, ShankDiameter = 10, FluteLength = 26, Stickout = 46, Flutes = 3,
            Coating = "ZrN", Substrate = "Solid carbide", Holder = "HSK-A63 shrink fit",
            Article = "TW-EM10-3Z", MaxRpm = 18000, LifeMinutes = 300, UsedMinutes = 84, CoatingArgb = 0xFFC9B26A,
            History = new[] { new ToolUse("Chronometer housing, lot 03", "01.12", 29), new ToolUse("AX-7 bracket, lot 08", "30.11", 33), new ToolUse("Turbo wheel prototype", "26.11", 22) }
        },
        new()
        {
            Number = 4, Name = "END MILL Ø6", Short = "END MILL Ø6", Category = "MILLING CUTTER", Kind = ToolKind.EndMill,
            Diameter = 6, ShankDiameter = 6, FluteLength = 20, Stickout = 40, Flutes = 3,
            Coating = "ZrN", Substrate = "Solid carbide", Holder = "HSK-A63 shrink fit",
            Article = "TW-EM06-3Z", MaxRpm = 22000, LifeMinutes = 240, UsedMinutes = 151, CoatingArgb = 0xFFC9B26A,
            History = new[] { new ToolUse("Turbo wheel prototype", "26.11", 61), new ToolUse("MP-220 plate, lot 13", "28.11", 47), new ToolUse("Chronometer housing, lot 02", "21.11", 43) }
        },
        new()
        {
            Number = 5, Name = "BALL NOSE Ø8", Short = "BALL NOSE Ø8", Category = "FINISHING TOOL", Kind = ToolKind.BallNose,
            Diameter = 8, ShankDiameter = 8, FluteLength = 22, Stickout = 48, Flutes = 2,
            Coating = "DLC", Substrate = "Solid carbide, micro grain", Holder = "HSK-A63 shrink fit",
            Article = "TW-BN08-2D", MaxRpm = 24000, LifeMinutes = 420, UsedMinutes = 96, CoatingArgb = 0xFF2E3238,
            History = new[] { new ToolUse("AX-7 bracket, lot 08", "30.11", 44), new ToolUse("Chronometer housing, lot 03", "01.12", 52) }
        },
        new()
        {
            Number = 6, Name = "BALL NOSE Ø4", Short = "BALL NOSE Ø4", Category = "FINISHING TOOL", Kind = ToolKind.BallNose,
            Diameter = 4, ShankDiameter = 6, FluteLength = 14, Stickout = 38, Flutes = 2,
            Coating = "DLC", Substrate = "Solid carbide, micro grain", Holder = "HSK-A63 shrink fit",
            Article = "TW-BN04-2D", MaxRpm = 24000, LifeMinutes = 280, UsedMinutes = 187, CoatingArgb = 0xFF2E3238,
            History = new[] { new ToolUse("Turbo wheel prototype", "26.11", 118), new ToolUse("Chronometer housing, lot 03", "01.12", 39), new ToolUse("Mould insert MI-21", "19.11", 30) }
        },
        new()
        {
            Number = 7, Name = "SPOT DRILL Ø10 / 90°", Short = "SPOT DRILL Ø10", Category = "DRILL", Kind = ToolKind.SpotDrill,
            Diameter = 10, ShankDiameter = 10, FluteLength = 12, Stickout = 42, Flutes = 2,
            Coating = "TiN", Substrate = "Solid carbide", Holder = "HSK-A63 collet chuck ER32",
            Article = "TW-SD10-90", MaxRpm = 12000, LifeMinutes = 600, UsedMinutes = 72, CoatingArgb = 0xFFD9A441,
            History = new[] { new ToolUse("MP-220 plate, lot 14", "02.12", 9), new ToolUse("Manifold block M-9", "24.11", 21) }
        },
        new()
        {
            Number = 8, Name = "TWIST DRILL Ø6.8", Short = "DRILL Ø6.8", Category = "DRILL", Kind = ToolKind.Drill,
            Diameter = 6.8, ShankDiameter = 8, FluteLength = 46, Stickout = 70, Flutes = 2,
            Coating = "TiAlN", Substrate = "Solid carbide, through coolant", Holder = "HSK-A63 collet chuck ER32",
            Article = "TW-DR068-5D", MaxRpm = 10000, LifeMinutes = 320, UsedMinutes = 233, CoatingArgb = 0xFF5B4A62,
            History = new[] { new ToolUse("MP-220 plate, lot 14", "02.12", 44), new ToolUse("MP-220 plate, lot 13", "28.11", 46), new ToolUse("AX-7 bracket, lot 08", "30.11", 12) }
        },
        new()
        {
            Number = 9, Name = "TWIST DRILL Ø10", Short = "DRILL Ø10", Category = "DRILL", Kind = ToolKind.Drill,
            Diameter = 10, ShankDiameter = 10, FluteLength = 58, Stickout = 82, Flutes = 2,
            Coating = "TiAlN", Substrate = "Solid carbide, through coolant", Holder = "HSK-A63 collet chuck ER32",
            Article = "TW-DR100-5D", MaxRpm = 8000, LifeMinutes = 340, UsedMinutes = 58, CoatingArgb = 0xFF5B4A62,
            History = new[] { new ToolUse("Turbo wheel prototype", "26.11", 7), new ToolUse("MP-220 plate, lot 14", "02.12", 18) }
        },
        new()
        {
            Number = 10, Name = "CHAMFER MILL Ø12 / 90°", Short = "CHAMFER Ø12", Category = "FINISHING TOOL", Kind = ToolKind.Chamfer,
            Diameter = 12, ShankDiameter = 12, FluteLength = 8, Stickout = 44, Flutes = 4,
            Coating = "TiN", Substrate = "Solid carbide", Holder = "HSK-A63 shrink fit",
            Article = "TW-CM12-90", MaxRpm = 16000, LifeMinutes = 500, UsedMinutes = 109, CoatingArgb = 0xFFD9A441,
            History = new[] { new ToolUse("MP-220 plate, lot 14", "02.12", 16), new ToolUse("Chronometer housing, lot 03", "01.12", 24) }
        },
        new()
        {
            Number = 11, Name = "MACHINE TAP M8 × 1.25", Short = "TAP M8", Category = "ACCESSORY", Kind = ToolKind.Tap,
            Diameter = 8, ShankDiameter = 8, FluteLength = 22, Stickout = 62, Flutes = 4,
            Coating = "TiCN", Substrate = "HSS-E PM", Holder = "HSK-A63 synchro tapping chuck",
            Article = "TW-TP08-125", MaxRpm = 2000, LifeMinutes = 200, UsedMinutes = 148, CoatingArgb = 0xFF7C8FA6,
            History = new[] { new ToolUse("MP-220 plate, lot 14", "02.12", 11), new ToolUse("MP-220 plate, lot 13", "28.11", 12), new ToolUse("Manifold block M-9", "24.11", 19) }
        },
        new()
        {
            Number = 12, Name = "TOUCH PROBE · RUBY Ø6", Short = "TOUCH PROBE", Category = "ACCESSORY", Kind = ToolKind.Probe,
            Diameter = 6, ShankDiameter = 40, FluteLength = 50, Stickout = 96, Flutes = 0,
            Coating = "NONE", Substrate = "Ruby sphere on ceramic stylus", Holder = "HSK-A63 infrared probe body",
            Article = "TW-TP60-IR", MaxRpm = 0, LifeMinutes = 2400, UsedMinutes = 412, CoatingArgb = 0xFFC2283A,
            History = new[] { new ToolUse("Daily calibration", "06.12", 3), new ToolUse("MP-220 plate, lot 14", "02.12", 6), new ToolUse("AX-7 bracket, lot 08", "30.11", 5) }
        }
    };

    public static ToolDef T(int number) => All[Math.Clamp(number, 1, All.Length) - 1];

    /// <summary>Distance from the spindle nose to the tool tip.</summary>
    public static double Gauge(ToolDef t) => HolderLength + t.Stickout;
}
