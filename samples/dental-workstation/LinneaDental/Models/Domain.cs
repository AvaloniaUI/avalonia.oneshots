using System;
using System.Collections.Generic;
using System.Linq;

namespace LinneaDental.Models;

// ───────────────────────────── Enumerations ─────────────────────────────

[Flags]
public enum Surfaces
{
    None = 0,
    Mesial = 1,
    Distal = 2,
    Occlusal = 4,
    Buccal = 8,
    Lingual = 16,
    All = 31
}

/// <summary>Everything that can be charted on a tooth.</summary>
public enum Condition
{
    Caries,
    Composite,
    Amalgam,
    Crown,
    Implant,
    Missing,
    RootCanal,
    Sealant,
    Veneer,
    Fracture,
    Watch
}

public enum ToothKind
{
    CentralIncisor,
    LateralIncisor,
    Canine,
    FirstPremolar,
    SecondPremolar,
    FirstMolar,
    SecondMolar,
    ThirdMolar
}

public enum ProcedureKind
{
    Examination,
    Hygiene,
    CompositeFilling,
    Crown,
    RootCanalTreatment,
    Extraction,
    ImplantPlacement,
    FissureSealant,
    Veneer,
    Whitening
}

public enum ProcedureStatus { Proposed, Scheduled, Completed }

public enum AppointmentType
{
    Examination,
    Hygiene,
    Restorative,
    Endodontic,
    Surgery,
    Orthodontic,
    Consultation,
    Emergency
}

public enum AppointmentStatus { Booked, Confirmed, Arrived, InChair, Completed, Cancelled, NoShow }

public enum ImageKind
{
    Panoramic,
    BitewingRight,
    BitewingLeft,
    IntraoralFrontal,
    IntraoralUpper,
    IntraoralLower
}

public enum LetterKind { Welcome, Recall, Referral, Estimate, Aftercare }

public enum AnnotationKind { Marker, Measure, Note }

// ───────────────────────────── Entities ─────────────────────────────
// Plain mutable classes with public properties so that the System.Text.Json
// source generator can serialise the whole clinic without reflection.

public sealed class Practitioner
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public string Initials { get; set; } = "";
    public string Room { get; set; } = "";
    /// <summary>Appointment types this practitioner usually takes.</summary>
    public List<AppointmentType> Types { get; set; } = new();
}

public sealed class Patient
{
    public int Id { get; set; }
    public string First { get; set; } = "";
    public string Last { get; set; } = "";
    public DateTime Born { get; set; }
    /// <summary>0 = feminine portrait styling, 1 = masculine portrait styling.</summary>
    public int Presentation { get; set; }
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Address { get; set; } = "";
    public string Occupation { get; set; } = "";
    public string Plan { get; set; } = "";
    public int PractitionerId { get; set; }
    public int PortraitSeed { get; set; }
    public DateTime Since { get; set; }
    public List<string> Alerts { get; set; } = new();
    public List<string> Notes { get; set; } = new();

    public string FullName => First + " " + Last;
    public string Reference => "LD-" + (10400 + Id * 37).ToString();
    public int AgeOn(DateTime day)
    {
        var a = day.Year - Born.Year;
        if (day < Born.AddYears(a)) a--;
        return a;
    }
}

/// <summary>One dated entry on one tooth. The chart is a fold over these.</summary>
public sealed class ToothRecord
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public int Tooth { get; set; }
    public Condition Condition { get; set; }
    public Surfaces Surfaces { get; set; }
    public DateTime Date { get; set; }
    public int PractitionerId { get; set; }
    public string Note { get; set; } = "";
    /// <summary>True when the entry describes work carried out (a treatment) rather than an observation.</summary>
    public bool IsTreatment { get; set; }
}

public sealed class Procedure
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public ProcedureKind Kind { get; set; }
    public List<int> Teeth { get; set; } = new();
    public Surfaces Surfaces { get; set; }
    public double Cost { get; set; }
    public ProcedureStatus Status { get; set; }
    public int? AppointmentId { get; set; }
    /// <summary>Scheduled date, or completion date once completed.</summary>
    public DateTime? Date { get; set; }
    public int PractitionerId { get; set; }
    public string Note { get; set; } = "";
    public int Order { get; set; }
}

public sealed class Appointment
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public int PractitionerId { get; set; }
    public DateTime Start { get; set; }
    public int Minutes { get; set; }
    public AppointmentType Type { get; set; }
    public AppointmentStatus Status { get; set; }
    public string Note { get; set; } = "";

    public DateTime End => Start.AddMinutes(Minutes);
}

/// <summary>
/// Periodontal record of one examination. Six sites per tooth in <see cref="Teeth.All"/> order:
/// 0 mesio-buccal, 1 buccal, 2 disto-buccal, 3 mesio-lingual, 4 lingual, 5 disto-lingual.
/// Each string holds 192 characters, one digit per site.
/// </summary>
public sealed class PerioRecord
{
    public string Depths { get; set; } = "";
    public string Recession { get; set; } = "";
    public string Bleeding { get; set; } = "";

    public const int Sites = 192;
    public static int SiteIndex(int fdi, int site) => Teeth.Index(fdi) * 6 + site;

    public int Depth(int fdi, int site) => Depths[SiteIndex(fdi, site)] - '0';
    public int Recede(int fdi, int site) => Recession[SiteIndex(fdi, site)] - '0';
    public bool Bleeds(int fdi, int site) => Bleeding[SiteIndex(fdi, site)] == '1';

    public void SetDepth(int fdi, int site, int mm) => Depths = Replace(Depths, SiteIndex(fdi, site), (char)('0' + Math.Clamp(mm, 0, 9)));
    public void SetRecession(int fdi, int site, int mm) => Recession = Replace(Recession, SiteIndex(fdi, site), (char)('0' + Math.Clamp(mm, 0, 9)));
    public void SetBleeding(int fdi, int site, bool on) => Bleeding = Replace(Bleeding, SiteIndex(fdi, site), on ? '1' : '0');

    private static string Replace(string s, int i, char c)
    {
        var a = s.ToCharArray();
        a[i] = c;
        return new string(a);
    }
}

public sealed class Exam
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public DateTime Date { get; set; }
    public int PractitionerId { get; set; }
    public string Summary { get; set; } = "";
    public PerioRecord Perio { get; set; } = new();
}

public sealed class Annotation
{
    public AnnotationKind Kind { get; set; }
    /// <summary>Normalised image coordinates, 0..1.</summary>
    public double X1 { get; set; }
    public double Y1 { get; set; }
    public double X2 { get; set; }
    public double Y2 { get; set; }
    public string Text { get; set; } = "";
}

public sealed class ImageAsset
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public ImageKind Kind { get; set; }
    public DateTime Date { get; set; }
    public int Seed { get; set; }
    public string Caption { get; set; } = "";
    public List<Annotation> Annotations { get; set; } = new();
}

public sealed class Letter
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public LetterKind Kind { get; set; }
    public DateTime Date { get; set; }
    public int PractitionerId { get; set; }
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
}

/// <summary>The whole fictional practice. This is what gets persisted.</summary>
public sealed class ClinicData
{
    public int Version { get; set; }
    public DateTime Anchor { get; set; }
    public int NextId { get; set; } = 1;
    public List<Practitioner> Practitioners { get; set; } = new();
    public List<Patient> Patients { get; set; } = new();
    public List<ToothRecord> Records { get; set; } = new();
    public List<Procedure> Procedures { get; set; } = new();
    public List<Appointment> Appointments { get; set; } = new();
    public List<Exam> Exams { get; set; } = new();
    public List<ImageAsset> Images { get; set; } = new();
    public List<Letter> Letters { get; set; } = new();
}

// ───────────────────────────── Tooth helpers ─────────────────────────────

/// <summary>FDI two-digit notation helpers.</summary>
public static class Teeth
{
    /// <summary>Upper arch from the patient's right to the patient's left (viewer's left to right).</summary>
    public static readonly int[] Upper = { 18, 17, 16, 15, 14, 13, 12, 11, 21, 22, 23, 24, 25, 26, 27, 28 };
    /// <summary>Lower arch from the patient's right to the patient's left.</summary>
    public static readonly int[] Lower = { 48, 47, 46, 45, 44, 43, 42, 41, 31, 32, 33, 34, 35, 36, 37, 38 };
    public static readonly int[] All = Upper.Concat(Lower).ToArray();

    private static readonly Dictionary<int, int> IndexMap = All.Select((t, i) => (t, i)).ToDictionary(p => p.t, p => p.i);

    public static int Index(int fdi) => IndexMap[fdi];
    public static bool IsValid(int fdi) => IndexMap.ContainsKey(fdi);
    public static int Quadrant(int fdi) => fdi / 10;
    public static int Position(int fdi) => fdi % 10;
    public static bool IsUpper(int fdi) => fdi / 10 is 1 or 2;
    /// <summary>True for the patient's right side, which is drawn on the viewer's left.</summary>
    public static bool IsPatientRight(int fdi) => fdi / 10 is 1 or 4;
    public static ToothKind Kind(int fdi) => (ToothKind)(fdi % 10 - 1);
    public static bool IsMolar(int fdi) => fdi % 10 >= 6;
    public static bool IsPremolar(int fdi) => fdi % 10 is 4 or 5;
    public static bool IsAnterior(int fdi) => fdi % 10 <= 3;

    /// <summary>Neighbour along the arch in viewer order (left to right), or null at the ends.</summary>
    public static int? Neighbour(int fdi, int step)
    {
        var arch = IsUpper(fdi) ? Upper : Lower;
        var i = Array.IndexOf(arch, fdi) + step;
        return i >= 0 && i < arch.Length ? arch[i] : null;
    }

    public static string KindName(ToothKind k) => k switch
    {
        ToothKind.CentralIncisor => "central incisor",
        ToothKind.LateralIncisor => "lateral incisor",
        ToothKind.Canine => "canine",
        ToothKind.FirstPremolar => "first premolar",
        ToothKind.SecondPremolar => "second premolar",
        ToothKind.FirstMolar => "first molar",
        ToothKind.SecondMolar => "second molar",
        _ => "third molar"
    };

    /// <summary>For example "Upper right first molar".</summary>
    public static string Name(int fdi) =>
        (IsUpper(fdi) ? "Upper " : "Lower ") + (IsPatientRight(fdi) ? "right " : "left ") + KindName(Kind(fdi));

    /// <summary>Plain-language name used in consultation mode.</summary>
    public static string FriendlyName(int fdi)
    {
        var where = (IsUpper(fdi) ? "upper " : "lower ") + (IsPatientRight(fdi) ? "right" : "left");
        var what = Kind(fdi) switch
        {
            ToothKind.CentralIncisor or ToothKind.LateralIncisor => "front tooth",
            ToothKind.Canine => "canine tooth",
            ToothKind.FirstPremolar or ToothKind.SecondPremolar => "side tooth",
            ToothKind.ThirdMolar => "wisdom tooth",
            _ => "back tooth"
        };
        return "a " + what + " on the " + where;
    }

    public static readonly Surfaces[] SurfaceOrder =
        { Surfaces.Mesial, Surfaces.Distal, Surfaces.Occlusal, Surfaces.Buccal, Surfaces.Lingual };

    public static int SurfaceIndex(Surfaces s) => s switch
    {
        Surfaces.Mesial => 0,
        Surfaces.Distal => 1,
        Surfaces.Occlusal => 2,
        Surfaces.Buccal => 3,
        _ => 4
    };

    /// <summary>Surface label adapted to the tooth: incisal instead of occlusal on front teeth, palatal on upper teeth.</summary>
    public static string SurfaceName(Surfaces s, int fdi) => s switch
    {
        Surfaces.Mesial => "Mesial",
        Surfaces.Distal => "Distal",
        Surfaces.Occlusal => IsAnterior(fdi) ? "Incisal" : "Occlusal",
        Surfaces.Buccal => IsAnterior(fdi) ? "Labial" : "Buccal",
        Surfaces.Lingual => IsUpper(fdi) ? "Palatal" : "Lingual",
        _ => ""
    };

    public static string SurfaceCode(Surfaces set)
    {
        if (set == Surfaces.None) return "";
        var s = "";
        if (set.HasFlag(Surfaces.Mesial)) s += "M";
        if (set.HasFlag(Surfaces.Occlusal)) s += "O";
        if (set.HasFlag(Surfaces.Distal)) s += "D";
        if (set.HasFlag(Surfaces.Buccal)) s += "B";
        if (set.HasFlag(Surfaces.Lingual)) s += "L";
        return s;
    }
}

/// <summary>The condition of a tooth at one moment, produced by folding its records.</summary>
public sealed class ToothState
{
    public bool Missing;
    public bool Implant;
    public bool Crown;
    public bool RootCanal;
    public bool Veneer;
    public bool Fracture;
    public bool Watch;
    /// <summary>Per surface (index via <see cref="Teeth.SurfaceIndex"/>): Caries, Composite, Amalgam or Sealant.</summary>
    public readonly Condition?[] Surface = new Condition?[5];

    public bool HasSurface(Condition c) => Surface.Any(x => x == c);
    public bool IsSound => !Missing && !Implant && !Crown && !RootCanal && !Veneer && !Fracture && !Watch && Surface.All(x => x is null);

    public Surfaces SurfacesWith(Condition c)
    {
        var set = Surfaces.None;
        for (var i = 0; i < 5; i++)
            if (Surface[i] == c) set |= Teeth.SurfaceOrder[i];
        return set;
    }

    public ToothState Clone()
    {
        var s = new ToothState
        {
            Missing = Missing, Implant = Implant, Crown = Crown, RootCanal = RootCanal,
            Veneer = Veneer, Fracture = Fracture, Watch = Watch
        };
        Array.Copy(Surface, s.Surface, 5);
        return s;
    }

    public void Apply(Condition c, Surfaces where)
    {
        switch (c)
        {
            case Condition.Missing:
                Reset();
                Missing = true;
                break;
            case Condition.Implant:
                Reset();
                Implant = true;
                Crown = true;
                break;
            case Condition.Crown:
                if (Missing) break;
                Crown = true;
                Fracture = false;
                Veneer = false;
                Watch = false;
                Array.Clear(Surface);
                break;
            case Condition.RootCanal:
                if (!Missing && !Implant) RootCanal = true;
                break;
            case Condition.Veneer:
                if (!Missing && !Crown) Veneer = true;
                break;
            case Condition.Fracture:
                if (!Missing) Fracture = true;
                break;
            case Condition.Watch:
                if (!Missing) Watch = true;
                break;
            default:
                if (Missing || Crown) break;
                if (where == Surfaces.None) where = Surfaces.Occlusal;
                for (var i = 0; i < 5; i++)
                    if (where.HasFlag(Teeth.SurfaceOrder[i]))
                        Surface[i] = c;
                if (c is Condition.Composite or Condition.Amalgam) Watch = false;
                break;
        }
    }

    private void Reset()
    {
        Missing = Implant = Crown = RootCanal = Veneer = Fracture = Watch = false;
        Array.Clear(Surface);
    }

    /// <summary>Short clinical summary, for example "Crown · root canal".</summary>
    public string Describe()
    {
        if (Missing) return "Missing";
        var parts = new List<string>();
        if (Implant) parts.Add("Implant with crown");
        else if (Crown) parts.Add("Crown");
        if (RootCanal) parts.Add("Root filled");
        if (Veneer) parts.Add("Veneer");
        foreach (var c in new[] { Condition.Caries, Condition.Composite, Condition.Amalgam, Condition.Sealant })
        {
            var s = SurfacesWith(c);
            if (s != Surfaces.None) parts.Add(Labels.Of(c) + " " + Teeth.SurfaceCode(s));
        }
        if (Fracture) parts.Add("Fracture line");
        if (Watch) parts.Add("Under observation");
        return parts.Count == 0 ? "Sound" : string.Join(" · ", parts);
    }
}

/// <summary>Display names. Kept in one place so every workspace words things the same way.</summary>
public static class Labels
{
    public static string Of(Condition c) => c switch
    {
        Condition.Caries => "Caries",
        Condition.Composite => "Composite",
        Condition.Amalgam => "Amalgam",
        Condition.Crown => "Crown",
        Condition.Implant => "Implant",
        Condition.Missing => "Missing",
        Condition.RootCanal => "Root canal",
        Condition.Sealant => "Sealant",
        Condition.Veneer => "Veneer",
        Condition.Fracture => "Fracture",
        _ => "Watch"
    };

    public static string Describe(Condition c) => c switch
    {
        Condition.Caries => "Illustrative carious lesion",
        Condition.Composite => "Tooth-coloured restoration",
        Condition.Amalgam => "Historic amalgam restoration",
        Condition.Crown => "Full-coverage crown",
        Condition.Implant => "Implant fixture with crown",
        Condition.Missing => "Tooth absent",
        Condition.RootCanal => "Root canal filling",
        Condition.Sealant => "Fissure sealant",
        Condition.Veneer => "Labial veneer",
        Condition.Fracture => "Fracture line",
        _ => "Area under observation"
    };

    /// <summary>True when the condition is recorded on individual surfaces.</summary>
    public static bool IsSurfaceBased(Condition c) =>
        c is Condition.Caries or Condition.Composite or Condition.Amalgam or Condition.Sealant;

    public static string Of(ProcedureKind k) => k switch
    {
        ProcedureKind.Examination => "Examination",
        ProcedureKind.Hygiene => "Hygiene visit",
        ProcedureKind.CompositeFilling => "Composite restoration",
        ProcedureKind.Crown => "Ceramic crown",
        ProcedureKind.RootCanalTreatment => "Root canal treatment",
        ProcedureKind.Extraction => "Extraction",
        ProcedureKind.ImplantPlacement => "Implant placement",
        ProcedureKind.FissureSealant => "Fissure sealant",
        ProcedureKind.Veneer => "Porcelain veneer",
        _ => "Whitening course"
    };

    /// <summary>The chart condition a procedure leaves behind once completed, if any.</summary>
    public static Condition? Outcome(ProcedureKind k) => k switch
    {
        ProcedureKind.CompositeFilling => Condition.Composite,
        ProcedureKind.Crown => Condition.Crown,
        ProcedureKind.RootCanalTreatment => Condition.RootCanal,
        ProcedureKind.Extraction => Condition.Missing,
        ProcedureKind.ImplantPlacement => Condition.Implant,
        ProcedureKind.FissureSealant => Condition.Sealant,
        ProcedureKind.Veneer => Condition.Veneer,
        _ => null
    };

    public static double TypicalCost(ProcedureKind k) => k switch
    {
        ProcedureKind.Examination => 95,
        ProcedureKind.Hygiene => 120,
        ProcedureKind.CompositeFilling => 240,
        ProcedureKind.Crown => 980,
        ProcedureKind.RootCanalTreatment => 720,
        ProcedureKind.Extraction => 260,
        ProcedureKind.ImplantPlacement => 2850,
        ProcedureKind.FissureSealant => 70,
        ProcedureKind.Veneer => 890,
        _ => 420
    };

    public static AppointmentType AppointmentFor(ProcedureKind k) => k switch
    {
        ProcedureKind.Examination => AppointmentType.Examination,
        ProcedureKind.Hygiene or ProcedureKind.Whitening => AppointmentType.Hygiene,
        ProcedureKind.RootCanalTreatment => AppointmentType.Endodontic,
        ProcedureKind.Extraction or ProcedureKind.ImplantPlacement => AppointmentType.Surgery,
        _ => AppointmentType.Restorative
    };

    public static int TypicalMinutes(ProcedureKind k) => k switch
    {
        ProcedureKind.Examination => 30,
        ProcedureKind.Hygiene => 45,
        ProcedureKind.CompositeFilling => 45,
        ProcedureKind.Crown => 75,
        ProcedureKind.RootCanalTreatment => 90,
        ProcedureKind.Extraction => 45,
        ProcedureKind.ImplantPlacement => 120,
        ProcedureKind.FissureSealant => 30,
        ProcedureKind.Veneer => 75,
        _ => 60
    };

    public static string Of(ProcedureStatus s) => s.ToString();

    public static string Of(AppointmentType t) => t.ToString();

    public static string Of(AppointmentStatus s) => s switch
    {
        AppointmentStatus.InChair => "In chair",
        AppointmentStatus.NoShow => "Did not attend",
        _ => s.ToString()
    };

    public static string Of(ImageKind k) => k switch
    {
        ImageKind.Panoramic => "Panoramic radiograph",
        ImageKind.BitewingRight => "Bitewing, right",
        ImageKind.BitewingLeft => "Bitewing, left",
        ImageKind.IntraoralFrontal => "Intraoral photograph, frontal",
        ImageKind.IntraoralUpper => "Intraoral photograph, upper arch",
        _ => "Intraoral photograph, lower arch"
    };

    public static string Of(LetterKind k) => k switch
    {
        LetterKind.Welcome => "Welcome letter",
        LetterKind.Recall => "Recall reminder",
        LetterKind.Referral => "Referral",
        LetterKind.Estimate => "Treatment estimate",
        _ => "Aftercare note"
    };

    public static bool IsRadiograph(ImageKind k) => k is ImageKind.Panoramic or ImageKind.BitewingLeft or ImageKind.BitewingRight;

    /// <summary>Teeth an image of the given kind shows, used to synchronise imaging with the chart.</summary>
    public static IReadOnlyList<int> TeethShown(ImageKind k) => k switch
    {
        ImageKind.BitewingRight => new[] { 17, 16, 15, 14, 47, 46, 45, 44 },
        ImageKind.BitewingLeft => new[] { 24, 25, 26, 27, 34, 35, 36, 37 },
        ImageKind.IntraoralFrontal => new[] { 13, 12, 11, 21, 22, 23, 43, 42, 41, 31, 32, 33 },
        ImageKind.IntraoralUpper => Teeth.Upper,
        ImageKind.IntraoralLower => Teeth.Lower,
        _ => Teeth.All
    };
}
