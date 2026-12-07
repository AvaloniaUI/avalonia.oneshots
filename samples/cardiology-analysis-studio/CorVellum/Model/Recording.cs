using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace CorVellum.Model;

public sealed record Preset(string Name, double Rate, double Variation, double Axis, double Gain, double Noise, bool Ectopic = false, bool Motion = false)
{
    public static readonly Preset[] Examples =
    [
        new("Resting rhythm", 72, .035, 58, 1, .012),
        new("Elevated rate", 112, .025, 65, .94, .015),
        new("Reduced rate", 48, .045, 48, 1.08, .009),
        new("Variable intervals", 78, .20, 72, .96, .016),
        new("Ectopic sequence", 75, .045, 54, 1.05, .014, true),
        new("Motion artefact", 84, .055, 67, .93, .14, false, true)
    ];
}

public sealed record Examination(string Id, string Date, string Note, int Seed, Preset Preset)
{
    public static readonly Examination[] Library =
    [
        new("CV-0241", "07 DEC 2026", "Resting acquisition. Supine, quiet room.", 12, Preset.Examples[0]),
        new("CV-0234", "30 NOV 2026", "Recovery sequence following light movement.", 31, Preset.Examples[1]),
        new("CV-0220", "16 NOV 2026", "Evening ambulatory study with interval variation.", 56, Preset.Examples[3]),
        new("CV-0206", "02 NOV 2026", "Overnight acquisition with a slower reference rhythm.", 22, Preset.Examples[2])
    ];
}

public sealed record Observation(Examination Exam, Preset Settings, double Start, double End, double Zoom, int Lead, string Text, string Kind, string Mode = "Free");

public sealed record SamplePoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(SamplePoint))]
    public SamplePoint(double x, double value, string? label = null)
    {
        X = x;
        Value = value;
        Label = label ?? x.ToString("0.##", CultureInfo.InvariantCulture);
    }
    public double X { get; }
    public double Value { get; }
    public string Label { get; }
}

public sealed class Recording
{
    public const double Duration = 86400;
    public const int SampleRate = 500;
    public static readonly string[] Leads = ["I", "II", "III", "aVR", "aVL", "aVF", "V1", "V2", "V3", "V4", "V5", "V6"];
    private readonly double[] _peaks;
    public Examination Exam { get; }
    public Preset Settings { get; }

    public Recording(Examination exam, Preset settings)
    {
        Exam = exam;
        Settings = settings;
        var peaks = new List<double>((int)(settings.Rate * 1450));
        double time = -.48;
        int i = 0;
        while (time < Duration + 3)
        {
            peaks.Add(time);
            double variation = settings.Variation * (.65 * Math.Sin(i * .51 + exam.Seed) + .35 * Math.Sin(i * .137));
            double daily = 1 + .13 * Math.Sin(time / Duration * Math.Tau);
            double interval = 60 / settings.Rate * (1 + variation) / daily;
            if (settings.Ectopic) interval *= i % 9 == 5 ? .64 : i % 9 == 6 ? 1.36 : 1;
            time += interval;
            i++;
        }
        _peaks = peaks.ToArray();
    }

    public int Index(double t)
    {
        int index = Array.BinarySearch(_peaks, t);
        if (index < 0) index = ~index - 1;
        return Math.Clamp(index, 0, _peaks.Length - 2);
    }
    public int Nearest(double t)
    {
        int i = Index(t);
        return t - Peak(i) < Peak(i + 1) - t ? i : Math.Min(_peaks.Length - 2, i + 1);
    }
    public double Peak(int i) => _peaks[Math.Clamp(i, 0, _peaks.Length - 1)];
    public double RR(int i) => Peak(i + 1) - Peak(i);
    public double Phase(double t) { int i = Index(t); return Math.Clamp((t - Peak(i)) / RR(i), 0, 1); }
    public double Activation(double t)
    {
        int i = Nearest(t);
        var f = Features(i);
        if (t < f.P || t > f.S + .065) return -1;
        return t < f.Q ? .38 * (t - f.P) / (f.Q - f.P) : .38 + .62 * (t - f.Q) / (f.S + .065 - f.Q);
    }
    public (double P, double Q, double S, double T) Features(int i)
    {
        double scale = Math.Clamp(Math.Sqrt(RR(i) / .8333), .66, 1.18);
        double broad = Settings.Ectopic && i % 9 == 6 ? 1.55 : 1;
        return (Snap(Peak(i) - .2 * scale), Snap(Peak(i) - .041 * scale * broad),
            Snap(Peak(i) + .048 * scale * broad), Snap(Peak(i) + .338 * scale));
    }
    public static double Snap(double t) => Math.Round(t * SampleRate) / SampleRate;
    public (double A, double B) Measure(string mode, int i)
    {
        var f = Features(i);
        return mode switch { "PR" => (f.P, f.Q), "QRS" => (f.Q, f.S), "QT" => (f.Q, f.T), "Amplitude" => (Snap(Peak(i)), Snap(Peak(i) + (f.S - Peak(i)) * .56)), "Free" => (f.P, f.T), _ => (Snap(Peak(i)), Snap(Peak(i + 1))) };
    }

    // Compact cosine lobes have finite support. Their boundaries are the fiducials used by the calipers.
    private static double Lobe(double t, double left, double mid, double right)
    {
        if (t <= left || t >= right) return 0;
        double phase = t < mid ? (t - left) / (mid - left) : (right - t) / (right - mid);
        return .5 - .5 * Math.Cos(Math.PI * phase);
    }
    private static double Project(int lead, double axis, double limbOffset)
    {
        ReadOnlySpan<double> angles = [0, 60, 120, -150, -30, 90];
        return Math.Cos((axis + limbOffset - angles[lead]) * Math.PI / 180);
    }
    public double Voltage(int lead, double t)
    {
        t = Snap(t);
        int i = Index(t);
        double voltage = BeatVoltage(lead, t, i);
        if (Peak(i + 1) - t < .25) voltage += BeatVoltage(lead, t, i + 1);
        double n = Settings.Noise * (.37 * Math.Sin(t * 195 + lead) + .22 * Math.Sin(t * 321 + Exam.Seed) + .41 * Math.Sin(t * 29));
        if (Settings.Motion) n += Settings.Noise * Math.Sin(t * 2.3) * (1 + Math.Sin(t * .9));
        return voltage + .016 * Math.Sin(t * 1.31 + lead * .4) + n;
    }
    private double BeatVoltage(int lead, double t, int i)
    {
        var f = Features(i);
        if (t < f.P || t > f.T) return 0;
        double r = Peak(i);
        double scale = (f.T - r) / .338;
        double a = Settings.Axis;
        ReadOnlySpan<double> chestR = [.16, .37, .73, 1.14, 1.04, .89];
        ReadOnlySpan<double> chestS = [.78, .81, .61, .22, .12, .08];
        double rv = lead < 6 ? Project(lead, a, 0) : chestR[lead - 6] * (1 + .22 * Math.Sin((a - 58) * Math.PI / 180));
        double sv = lead < 6 ? .19 * Project(lead, a, -20) : chestS[lead - 6];
        double pv = lead < 6 ? Project(lead, a, -8) : .78;
        double tv = lead < 6 ? Project(lead, a, -16) : lead == 6 ? -.35 : .76 + .15 * Math.Sin(lead);
        bool ectopic = Settings.Ectopic && i % 9 == 6;
        double width = ectopic ? 1.55 : 1;
        if (ectopic) { rv *= 1.22; sv *= 1.6; tv *= -1.3; pv = 0; }
        double voltage = .12 * pv * Lobe(t, f.P, f.P + .042 * scale, f.P + .084 * scale)
            - .13 * rv * Lobe(t, f.Q, r - .018 * scale, r - .01 * scale)
            + 1.10 * rv * Lobe(t, r - .019 * scale * width, r, r + .018 * scale * width)
            - sv * Lobe(t, r + .009 * scale * width, r + .027 * scale * width, f.S)
            + .27 * tv * Lobe(t, r + .12 * scale, r + .232 * scale, f.T);
        return Settings.Gain * voltage * (1 + .042 * Math.Sin(i * .75));
    }
    public List<SamplePoint> Intervals(double start, double seconds)
    {
        var values = new List<SamplePoint>();
        int i = Index(start);
        for (; i < _peaks.Length - 1 && Peak(i) < Math.Min(Duration, start + seconds); i++)
            values.Add(new(Peak(i), RR(i) * 1000));
        return values;
    }
    public static List<SamplePoint> Histogram(IReadOnlyList<SamplePoint> values)
    {
        double lo = Math.Floor(values.Min(p => p.Value)), span = Math.Max(12, values.Max(p => p.Value) - lo + .2);
        int[] bins = new int[12];
        foreach (var p in values) bins[Math.Clamp((int)((p.Value - lo) / span * bins.Length), 0, 11)]++;
        return bins.Select((v, i) => new SamplePoint(lo + span * (i + .5) / 12, v, (lo + span * (i + .5) / 12).ToString("0"))).ToList();
    }
    public List<SamplePoint> Spectrum(double start, int seconds)
    {
        // Resample the tachogram at 2 Hz, remove its mean and apply a Hann window before the DFT.
        int n = Math.Min(seconds * 2, 1200);
        var data = new double[n];
        for (int i = 0; i < n; i++)
        {
            double t = start + i * .5;
            int b = Index(t);
            data[i] = 1000 * (RR(b) + (RR(b + 1) - RR(b)) * Phase(t));
        }
        double mean = data.Average();
        for (int i = 0; i < n; i++) data[i] = (data[i] - mean) * (.5 - .5 * Math.Cos(Math.Tau * i / (n - 1)));
        var spectrum = new List<SamplePoint>();
        for (int j = 1; j <= Math.Max(2, n / 4); j++)
        {
            double re = 0, im = 0;
            for (int i = 0; i < n; i++) { double a = Math.Tau * j * i / n; re += data[i] * Math.Cos(a); im += data[i] * Math.Sin(a); }
            spectrum.Add(new(2d * j / n, (re * re + im * im) / (n * n)));
        }
        return spectrum;
    }
    public static string Clock(double t) => TimeSpan.FromSeconds(Math.Clamp(t, 0, Duration - 0.001)).ToString(@"hh\:mm\:ss");
}

