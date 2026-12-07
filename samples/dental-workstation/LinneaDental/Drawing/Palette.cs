using System.Globalization;
using Avalonia;
using Avalonia.Media;
using LinneaDental.Models;

namespace LinneaDental.Drawing;

/// <summary>
/// The visual identity in code, for custom-drawn controls. The same values are published as
/// XAML resources in App.axaml; keep the two in step.
/// </summary>
public static class Palette
{
    // Porcelain and paper
    public static readonly Color Porcelain = Color.Parse("#FAF7F2");
    public static readonly Color Paper = Color.Parse("#F5F1E8");
    public static readonly Color PaperDeep = Color.Parse("#EEE8DB");
    public static readonly Color White = Color.Parse("#FFFEFB");

    // Sage
    public static readonly Color SageMist = Color.Parse("#EDF1EA");
    public static readonly Color SageLight = Color.Parse("#E1E8DD");
    public static readonly Color Sage = Color.Parse("#CBD6C6");
    public static readonly Color SageStrong = Color.Parse("#9FB39B");
    public static readonly Color SageDeep = Color.Parse("#6F8A70");

    // Forest (type)
    public static readonly Color Forest = Color.Parse("#1F3A2D");
    public static readonly Color ForestSoft = Color.Parse("#3F5A4B");
    public static readonly Color Muted = Color.Parse("#6E8074");
    public static readonly Color Faint = Color.Parse("#9AA79D");

    // Copper
    public static readonly Color Copper = Color.Parse("#B26B36");
    public static readonly Color CopperLight = Color.Parse("#D6A074");
    public static readonly Color CopperPale = Color.Parse("#F1DFCB");

    // Lines
    public static readonly Color Divider = Color.Parse("#DCD8CA");
    public static readonly Color DividerSoft = Color.Parse("#E8E4D8");

    // Tooth materials
    public static readonly Color Enamel = Color.Parse("#FFFDF7");
    public static readonly Color EnamelShade = Color.Parse("#EFE6D5");
    public static readonly Color EnamelEdge = Color.Parse("#DCCFB8");
    public static readonly Color EnamelLine = Color.Parse("#AFA28B");
    public static readonly Color Dentine = Color.Parse("#F0E3C8");
    public static readonly Color DentineShade = Color.Parse("#E0CDA6");
    public static readonly Color DentineLine = Color.Parse("#B9A784");
    public static readonly Color Gum = Color.Parse("#E3A9A0");
    public static readonly Color GumShade = Color.Parse("#CF8F87");
    public static readonly Color GumLight = Color.Parse("#F1CBC3");
    public static readonly Color Bone = Color.Parse("#EFE7D6");

    public static readonly IBrush ForestBrush = new SolidColorBrush(Forest).ToImmutable();
    public static readonly IBrush ForestSoftBrush = new SolidColorBrush(ForestSoft).ToImmutable();
    public static readonly IBrush MutedBrush = new SolidColorBrush(Muted).ToImmutable();
    public static readonly IBrush FaintBrush = new SolidColorBrush(Faint).ToImmutable();
    public static readonly IBrush CopperBrush = new SolidColorBrush(Copper).ToImmutable();
    public static readonly IBrush CopperLightBrush = new SolidColorBrush(CopperLight).ToImmutable();
    public static readonly IBrush CopperPaleBrush = new SolidColorBrush(CopperPale).ToImmutable();
    public static readonly IBrush PorcelainBrush = new SolidColorBrush(Porcelain).ToImmutable();
    public static readonly IBrush PaperBrush = new SolidColorBrush(Paper).ToImmutable();
    public static readonly IBrush WhiteBrush = new SolidColorBrush(White).ToImmutable();
    public static readonly IBrush SageMistBrush = new SolidColorBrush(SageMist).ToImmutable();
    public static readonly IBrush SageLightBrush = new SolidColorBrush(SageLight).ToImmutable();
    public static readonly IBrush SageBrush = new SolidColorBrush(Sage).ToImmutable();
    public static readonly IBrush SageStrongBrush = new SolidColorBrush(SageStrong).ToImmutable();
    public static readonly IBrush SageDeepBrush = new SolidColorBrush(SageDeep).ToImmutable();
    public static readonly IBrush DividerBrush = new SolidColorBrush(Divider).ToImmutable();

    public static IBrush Brush(Color c, double opacity = 1) => new SolidColorBrush(c, opacity).ToImmutable();
    public static Color WithAlpha(Color c, double a) => Color.FromArgb((byte)(a * 255), c.R, c.G, c.B);

    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    // ── Type ──
    public static readonly FontFamily SerifFamily = new("avares://LinneaDental/Assets/Fonts#Spectral");
    public static readonly FontFamily SansFamily = new("fonts:Inter#Inter");
    public static readonly Typeface Serif = new(SerifFamily);
    public static readonly Typeface SerifMedium = new(SerifFamily, FontStyle.Normal, FontWeight.Medium);
    public static readonly Typeface SerifItalic = new(SerifFamily, FontStyle.Italic);
    public static readonly Typeface Sans = new(SansFamily);
    public static readonly Typeface SansMedium = new(SansFamily, FontStyle.Normal, FontWeight.Medium);
    public static readonly Typeface SansSemiBold = new(SansFamily, FontStyle.Normal, FontWeight.SemiBold);

    public static FormattedText Text(string s, Typeface face, double size, IBrush brush) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush);

    /// <summary>Draws text centred on a point.</summary>
    public static void DrawCentred(DrawingContext dc, string s, Typeface face, double size, IBrush brush, Point centre)
    {
        var ft = Text(s, face, size, brush);
        dc.DrawText(ft, new Point(centre.X - ft.Width / 2, centre.Y - ft.Height / 2));
    }

    // ── Chart conditions ──
    public static Color Of(Condition c) => c switch
    {
        Condition.Caries => Color.Parse("#B4533A"),
        Condition.Composite => Color.Parse("#7E9FB4"),
        Condition.Amalgam => Color.Parse("#59646E"),
        Condition.Crown => Color.Parse("#C0903F"),
        Condition.Implant => Color.Parse("#8A96A1"),
        Condition.Missing => Color.Parse("#A9A796"),
        Condition.RootCanal => Color.Parse("#CF7466"),
        Condition.Sealant => Color.Parse("#6FA58C"),
        Condition.Veneer => Color.Parse("#A995C4"),
        Condition.Fracture => Color.Parse("#7C2F24"),
        _ => Color.Parse("#CFA23F")
    };

    // ── Appointment types, in muted botanical colours ──
    public static Color Of(AppointmentType t) => t switch
    {
        AppointmentType.Examination => Color.Parse("#9DB49A"),   // sage
        AppointmentType.Hygiene => Color.Parse("#8DB7B0"),       // eucalyptus
        AppointmentType.Restorative => Color.Parse("#CDA283"),   // clay
        AppointmentType.Endodontic => Color.Parse("#B59EBB"),    // heather
        AppointmentType.Surgery => Color.Parse("#CB928B"),       // rosehip
        AppointmentType.Orthodontic => Color.Parse("#CDBB74"),   // lichen
        AppointmentType.Consultation => Color.Parse("#97ABC2"),  // harebell
        _ => Color.Parse("#B8683F")                              // rust
    };

    public static string BotanicalName(AppointmentType t) => t switch
    {
        AppointmentType.Examination => "Sage",
        AppointmentType.Hygiene => "Eucalyptus",
        AppointmentType.Restorative => "Clay",
        AppointmentType.Endodontic => "Heather",
        AppointmentType.Surgery => "Rosehip",
        AppointmentType.Orthodontic => "Lichen",
        AppointmentType.Consultation => "Harebell",
        _ => "Rust"
    };

    public static Color Of(AppointmentStatus s) => s switch
    {
        AppointmentStatus.Booked => Faint,
        AppointmentStatus.Confirmed => SageDeep,
        AppointmentStatus.Arrived => Copper,
        AppointmentStatus.InChair => Forest,
        AppointmentStatus.Completed => SageStrong,
        AppointmentStatus.Cancelled => Color.Parse("#B9B4A6"),
        _ => Color.Parse("#B4533A")
    };

    public static Color Of(ProcedureStatus s) => s switch
    {
        ProcedureStatus.Proposed => CopperLight,
        ProcedureStatus.Scheduled => Copper,
        _ => SageDeep
    };

    /// <summary>Periodontal probing depth colour: calm sage, ochre, then terracotta.</summary>
    public static Color OfDepth(int mm) => mm <= 3 ? SageDeep : mm <= 5 ? Color.Parse("#CFA23F") : Color.Parse("#B4533A");
}
