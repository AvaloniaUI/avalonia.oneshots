using System.Diagnostics.CodeAnalysis;
using Avalonia;
using SkiaSharp;

namespace Korin.ViewModels;

public enum Station { Retina, Field, Perimeter, Tomography, Refraction, Anterior, Archive, Journal, Consultation, Report }
public enum Tool { Pan, Distance, Ellipse, Outline, Point, Label }
public enum Plate { Fundus, Field, Bowl, Section, Thickness, Phoropter, Rays, Iris, Anatomy, Acuity }

public sealed record Patient(int Index, string Name, int Age)
{
    public string Id => $"KL-{2418 + Index * 13:0000}";
    public string Initials => string.Concat(Name.Split(' ').Select(n => n[0]));
    public DateTime Date(int visit) => new DateTime(2026, 11, 18).AddDays(-Index * 2).AddMonths(-visit * 6);
    public int Thickness(int eye, int visit) => 252 + (Index * 13 + eye * 8) % 37 + (int)Math.Round(3 * Math.Sin(Index + visit * 1.3 + eye));
    public double Sphere(int eye, int visit) => -.25 * (3 + (Index * 2 + eye + visit) % 12);
    public double Field(double x, double y, int eye, int visit)
    {
        double pitX = .28 * Math.Cos(Index * .93 + eye), pitY = .41 * Math.Sin(Index * 1.43 + .6);
        double pit = Math.Exp(-((x - pitX) * (x - pitX) * 9 + (y - pitY) * (y - pitY) * 12));
        return Math.Clamp(33.4 - 8.5 * (x * x + y * y) - (3 + Index % 5 + visit * .65) * pit + 1.6 * Math.Sin(4 * x + Index) * Math.Cos(3 * y + eye), 9, 36);
    }
    public string Note(int visit) => new[] {
        "Bilateral posterior pole series acquired. Disc margins and macular detail are visible in both simulated frames.",
        "Repeat macular line scan acquired at the saved fixation position. Layer boundaries marked for comparison.",
        "Threshold series completed with central fixation. Paired sensitivity maps retained in the examination record.",
        "Baseline colour photographs recorded with an anterior segment study under oblique illumination."
    }[visit];
    public static readonly Patient[] All = new[] { "Hana Mori", "Leo Duarte", "Mika Sato", "Ari Chen", "Lena Vos", "Yuki Ito", "Iris Bell", "Noa Park", "Emil Reed", "Mei Asano", "Ada Noor", "Riku Aoki", "Nina Vale", "Theo Lind", "Aya Kishi", "Milo Vega" }
        .Select((n, i) => new Patient(i, n, 34 + i * 7 % 39)).ToArray();
}

public sealed class TracePoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(TracePoint))]
    public TracePoint(string label, double value) { Label = label; Value = value; }
    public string Label { get; }
    public double Value { get; }
}

public sealed class Mark(Tool tool, Point first, string label)
{
    public Tool Kind { get; } = tool;
    public List<Point> Points { get; } = [first, first];
    public string Label { get; } = label;
}

public sealed class EyePose
{
    public double Zoom = 1, Rotation, Brightness, Contrast = 1, PanX, PanY;
    public void Copy(EyePose p) { Zoom = p.Zoom; Rotation = p.Rotation; Brightness = p.Brightness; Contrast = p.Contrast; PanX = p.PanX; PanY = p.PanY; }
}

public sealed class Observation
{
    public EyePose[] Eyes { get; } = [new(), new()];
    public List<Mark>[] Marks { get; } = [[], []];
    public int Spectrum;
    public Station Station;
    public double Scan = .48;
    public string Note = "";
    public double[,] Refraction { get; } = new double[2, 3];
    public Observation? Saved { get; set; }
    public int SavedEye, SavedMap;
    public void CopyViewFrom(Observation source)
    {
        Station = source.Station; Spectrum = source.Spectrum; Scan = source.Scan; SavedEye = source.SavedEye; SavedMap = source.SavedMap;
        Array.Copy(source.Refraction, Refraction, 6);
        for (int eye = 0; eye < 2; eye++)
        {
            Eyes[eye].Copy(source.Eyes[eye]); Marks[eye].Clear();
            foreach (var mark in source.Marks[eye])
            {
                var clone = new Mark(mark.Kind, mark.Points[0], mark.Label);
                clone.Points.Clear(); clone.Points.AddRange(mark.Points); Marks[eye].Add(clone);
            }
        }
    }
}

public sealed class MainViewModel : ViewModelBase
{
    private readonly Dictionary<(int, int), Observation> records = new();
    public Patient Patient { get; private set; } = Patient.All[0];
    public int Visit, Reference = 1, Eye, MapMode, Structure, Progress;
    public double Divider = .5, Speed = 1, Beam = .5, Angle, Intensity = .72, IrisZoom = 1, ModelAngle, Phase;
    public bool Linked = true, Compare, Layers = true, Running, Guides = true;
    public Point Region = new(0, 0);
    public Tool Tool;
    public string Label = "Landmark";
    public Station Page;
    public double[,] Refraction => Record.Refraction;
    public readonly bool[] ReportParts = [true, true, true, true, true];
    public readonly HashSet<int> Selection = [0, 1];
    public Observation Record => Get(Visit);
    public string EyeName => Eye == 0 ? "OD" : "OS";
    public Observation Get(int visit)
    {
        if (records.TryGetValue((Patient.Index, visit), out var record)) return record;
        record = new Observation { Station = new[] { Station.Retina, Station.Tomography, Station.Field, Station.Anterior }[visit], Scan = .48 + visit * .05 };
        if (visit > 0)
        {
            foreach (var pose in record.Eyes) pose.Zoom = 1 + visit * .12;
            var mark = new Mark(Tool.Point, new Point(.16, .04), "Macular reference");
            record.Marks[0].Add(mark);
        }
        for (int e = 0; e < 2; e++) { record.Refraction[e, 0] = Patient.Sphere(e, visit); record.Refraction[e, 1] = -.25 * (1 + (Patient.Index + e) % 5); record.Refraction[e, 2] = 15 * ((Patient.Index + e + 4) % 12); }
        return records[(Patient.Index, visit)] = record;
    }
    public MainViewModel() => SetPatient(Patient);
    public void SetPatient(Patient patient) { Patient = patient; SelectVisit(0); Selection.Clear(); Selection.UnionWith([0, 1]); }
    public void SelectVisit(int visit)
    {
        Visit = visit; Reference = (visit + 1) % 4; Progress = 0; Running = false; Compare = false;
        Eye = Record.SavedEye; MapMode = Record.SavedMap;
    }
    public void SaveObservation()
    {
        Record.Station = Page; Record.SavedEye = Eye; Record.SavedMap = MapMode;
        Record.Saved = new Observation(); Record.Saved.CopyViewFrom(Record);
    }
    public void Restore(int visit)
    {
        SelectVisit(visit);
        if (Record.Saved != null) Record.CopyViewFrom(Record.Saved);
        Eye = Record.SavedEye; MapMode = Record.SavedMap;
    }
    public void UpdatePose(int eye, Action<EyePose> update)
    {
        update(Record.Eyes[eye]);
        if (Linked) Record.Eyes[1 - eye].Copy(Record.Eyes[eye]);
    }
    public static readonly Point[] Sites = Enumerable.Range(-4, 9).SelectMany(y => Enumerable.Range(-4, 9).Where(x => x * x + y * y <= 17).Select(x => new Point(x * .21, y * .21))).OrderBy(p => (int)((p.X + 1) * 87 + (p.Y + 1) * 451) % 113).ToArray();
    public bool Response(int n) => (n * 19 + Patient.Index * 7 + Eye * 3) % 23 != 5;
    public int Latency(int n) => 260 + (n * 71 + Patient.Index * 43) % 340;
}
