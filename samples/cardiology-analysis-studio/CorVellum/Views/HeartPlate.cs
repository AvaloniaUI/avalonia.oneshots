using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace CorVellum.Views;

// An anterior dissecting plate. Each anatomical layer has its own depth, ink wash and engraved fibres.
public sealed class HeartPlate : Control
{
    public double Angle { get; private set; }
    public double Axis { get; set; } = 58;
    public double Phase { get; set; }
    public double Activation { get; set; } = -1;
    public bool ShowAxis { get; set; }
    public bool Electrical { get; set; }
    public string Structure { get; set; } = "All structures";
    public event Action? Rotated;
    private double? _grab;
    private double _baseAngle;
    private DrawingGroup? _art;
    private (double, bool, string) _last;
    private static readonly Point[] Pathway = [new(84, 102), new(87, 118), new(105, 132), new(120, 145), new(133, 168), new(147, 197), new(158, 225), new(143, 207), new(122, 186)];
    public void Rotate(double angle) { Angle = Math.Clamp(angle, -60, 60); InvalidateVisual(); Rotated?.Invoke(); }
    private Matrix Layer(double depth)
    {
        double a = Angle * Math.PI / 180;
        return Matrix.CreateTranslation(-121, 0) * Matrix.CreateScale(1 - .51 * (1 - Math.Cos(a)), 1) * Matrix.CreateTranslation(121 + Math.Sin(a) * depth, 0);
    }
    public override void Render(DrawingContext c)
    {
        double w = Bounds.Width, h = Bounds.Height; if (w < 1 || h < 1) return;
        c.FillRectangle(Ink.B("#F5F0E5"), new Rect(Bounds.Size));
        using var clip = c.PushClip(new Rect(Bounds.Size));
        double scale = Math.Min((w - 20) / 252, (h - 12) / 268);
        if (scale <= 0) return;
        using var transform = c.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation((w - 252 * scale) / 2, (h - 268 * scale) / 2));
        for (int x = 9; x < 252; x += 14) for (int y = 10; y < 268; y += 14) c.DrawEllipse(Ink.B("#62BCB0A2"), null, new Point(x, y), .46, .46);
        foreach (var xy in new[] { new Point(11, 13), new Point(241, 13), new Point(11, 254), new Point(241, 254) })
        { Ink.Line(c, xy.X - 3, xy.Y, xy.X + 3, xy.Y, "#BDB2A0", .65); Ink.Line(c, xy.X, xy.Y - 3, xy.X, xy.Y + 3, "#BDB2A0", .65); }
        if (_art == null || _last != (Angle, Electrical, Structure))
        {
            _last = (Angle, Electrical, Structure); _art = new DrawingGroup();
            using var art = _art.Open();
            DrawAnatomy(art);
        }
        _art.Draw(c);
        using (c.PushTransform(Layer(20)))
        {
            if (Electrical) Conduction(c);
            if (ShowAxis || Electrical)
            {
                double rad = Axis * Math.PI / 180;
                double x = 126 + 36 * Math.Cos(rad), y = 153 + 36 * Math.Sin(rad);
                Ink.Line(c, 126, 153, x, y, Ink.Blue, 1.5);
                Ink.Stroke(c, [new(x - 6 * Math.Cos(rad - .5), y - 6 * Math.Sin(rad - .5)), new(x, y), new(x - 6 * Math.Cos(rad + .5), y - 6 * Math.Sin(rad + .5))], Ink.Blue, 1.5);
            }
            double p = Math.Max(0, Activation);
            var pt = Along(Pathway, p);
            double glow = Activation < 0 ? 1.3 : Electrical ? 3.8 : 2.4;
            c.DrawEllipse(Ink.B("#258AD2CE"), null, pt, glow + 3, glow + 3);
            c.DrawEllipse(Ink.B(Electrical ? "#178F9F" : "#EAB975"), Ink.P("#FFEFCC", .7), pt, glow, glow);
        }
        Ink.Label(c, "ANT.", 17, 13, 8, Ink.Sub);
        Ink.Label(c, Angle.ToString("+0;-0;0") + "°", 207, 13, 8, Ink.Sub);
        Callout(c, "AO", new(136, 44), new(180, 28), new(211, 28));
        Callout(c, "RA", new(76, 118), new(45, 99), new(19, 99));
        Callout(c, "LV", new(172, 192), new(192, 203), new(218, 203));
        Ink.Label(c, "FIG. 01", 17, 245, 8, Ink.Sub);
        Ink.Label(c, "CV / ATLAS", 178, 245, 8, Ink.Sub);
    }
    private void Callout(DrawingContext c, string label, Point organ, Point elbow, Point end)
    {
        organ = Layer(8).Transform(organ);
        Ink.Stroke(c, [organ, elbow, end], "#8D756C", .65);
        c.DrawEllipse(Ink.B("#80675C"), null, organ, 1.5, 1.5);
        Ink.Label(c, label, end.X - 3, end.Y - 13, 8, Ink.Wine);
    }
    private static Point Along(Point[] points, double t)
    {
        double v = Math.Clamp(t, 0, .99999) * (points.Length - 1);
        int i = (int)v; return points[i] + (points[i + 1] - points[i]) * (v - i);
    }
    private static LinearGradientBrush Wash(string shade, string mid, string light)
    {
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(.03, .15, RelativeUnit.Relative),
            EndPoint = new RelativePoint(.97, .78, RelativeUnit.Relative),
            GradientStops = [new(Color.Parse(shade), 0), new(Color.Parse(mid), .22), new(Color.Parse(light), .43), new(Color.Parse(mid), .69), new(Color.Parse(shade), 1)]
        };
    }
    private bool Active(string group) => Structure == "All structures" || Structure == group;
    private void Shape(DrawingContext c, string group, double depth, string path, string dark, string mid, string light, int fibres = 0)
    {
        using var transform = c.PushTransform(Layer(depth));
        using var opacity = c.PushOpacity(Active(group) ? (Electrical ? .61 : 1) : .13);
        var g = Ink.G(path);
        c.DrawGeometry(Wash(dark, mid, light), Ink.P(dark, .95), g);
        if (fibres == 0) return;
        using var clip = c.PushGeometryClip(g);
        for (int k = -70; k < 170; k += fibres)
        {
            var lines = new StreamGeometry();
            using (var cx = lines.Open())
            {
                cx.BeginFigure(new Point(k + 28, 56), false);
                cx.CubicBezierTo(new Point(k + 68 + 9 * Math.Sin(k * .045), 110), new Point(k + 12, 148), new Point(k + 101, 248));
                cx.EndFigure(false);
            }
            c.DrawGeometry(null, Ink.P("#5B743E40", .47), lines);
            using (c.PushTransform(Matrix.CreateTranslation(.85, 0))) c.DrawGeometry(null, Ink.P("#67FFF2D5", .55), lines);
        }
    }
    private void Vessel(DrawingContext c, string group, double depth, string path, double width, bool blue = false)
    {
        using var tx = c.PushTransform(Layer(depth));
        using var op = c.PushOpacity(Active(group) ? (Electrical ? .68 : 1) : .13);
        var g = Ink.G(path);
        string dark = blue ? "#555D70" : "#783F42", baseColor = blue ? "#818C9D" : "#B97369", lit = blue ? "#C0C4C6" : "#E3AB91";
        c.DrawGeometry(null, new Pen(Ink.B(dark), width, lineCap: PenLineCap.Round), g);
        c.DrawGeometry(null, new Pen(Ink.B(baseColor), width * .89, lineCap: PenLineCap.Round), g);
        using (c.PushTransform(Matrix.CreateTranslation(-width * .09, -.65)))
            c.DrawGeometry(null, new Pen(Ink.B(lit), width * .38, lineCap: PenLineCap.Round), g);
        using (c.PushTransform(Matrix.CreateTranslation(-width * .13, -.8))) c.DrawGeometry(null, Ink.P("#ACF2DBC2", Math.Max(.6, width * .07)), g);
    }
    private void Mouth(DrawingContext c, string structure, double x, double y, double rx, double ry, bool blue, double depth, double rot = 0)
    {
        using var tx = c.PushTransform(Matrix.CreateRotation(rot) * Matrix.CreateTranslation(x, y) * Layer(depth));
        using var op = c.PushOpacity(Active(structure) ? 1 : .14);
        c.DrawEllipse(Ink.B(blue ? "#B8B3BA" : "#DF9C8D"), Ink.P("#734C4C", .85), new(), rx, ry);
        c.DrawEllipse(Ink.B(blue ? "#626575" : "#82494C"), null, new Point(0, -.2), rx * .76, ry * .54);
    }
    private void DrawAnatomy(DrawingContext c)
    {

        Vessel(c, "Aorta", -15, "M155,119 C170,104 171,71 150,59", 15);
        Vessel(c, "Venae cavae", -13, "M77,151 C69,167 71,175 78,181", 15, true);
        Vessel(c, "Pulmonary veins", -9, "M144,119 C159,106 175,102 192,101", 10);
        Vessel(c, "Pulmonary veins", -9, "M147,124 C166,117 181,117 195,115", 9);
        Mouth(c, "Pulmonary veins", 192, 101, 4.5, 2, false, -9, 1.25); Mouth(c, "Pulmonary veins", 195, 115, 4.2, 2, false, -9, 1.28);
        Vessel(c, "Venae cavae", -7, "M79,118 C84,96 75,76 78,55", 18, true);
        Mouth(c, "Venae cavae", 78, 55, 8.8, 3.9, true, -7, .17);
        Vessel(c, "Aorta", -1, "M100,100 C105,70 103,53 94,31", 9);
        Vessel(c, "Aorta", -1, "M118,68 C119,51 113,37 115,23", 8);
        Vessel(c, "Aorta", -1, "M131,67 C133,48 135,37 139,30", 8);
        Mouth(c, "Aorta", 94, 31, 4.6, 2, false, -1, -.25); Mouth(c, "Aorta", 115, 23, 4, 1.8, false, -1, .12); Mouth(c, "Aorta", 139, 30, 3.9, 1.7, false, -1, .34);
        Vessel(c, "Aorta", 1, "M109,117 C117,101 103,80 112,64 C125,42 151,48 155,73 C157,85 152,92 151,98", 21);
        Shape(c, "Left atrium", -2, "M98,97 C112,82 146,90 158,102 C171,104 178,113 178,129 C176,146 153,152 139,143 C124,138 109,121 98,97 Z", "#87524F", "#BC8176", "#E4B1A0", 3);
        Shape(c, "Right atrium", 4, "M75,101 C59,106 54,125 56,145 C57,162 68,176 78,184 C97,189 113,173 119,150 C126,126 106,99 90,100 Z", "#79454B", "#B47B76", "#DDB2A3", 3);
        Shape(c, "Ventricular wall", 6, "M77,129 C89,113 115,109 141,111 C168,108 185,124 189,150 C193,176 179,201 166,223 C161,233 164,243 154,245 C140,245 113,222 96,207 C75,190 63,175 62,160 C61,146 67,134 77,129 Z", "#803F44", "#C78276", "#E3AA92", 3);
        Shape(c, "Left ventricle", 8, "M148,115 C168,115 184,125 188,151 C192,171 181,196 167,222 C162,232 163,242 155,244 C149,246 145,239 147,231 C154,204 149,185 138,163 C130,147 133,128 148,115 Z", "#894D4B", "#C78879", "#E2B49A", 2);
        Shape(c, "Right ventricle", 10, "M72,131 C88,117 108,119 124,132 C142,146 151,167 154,189 C158,209 153,224 151,234 C129,225 106,202 91,189 C77,177 64,161 65,148 C66,141 68,135 72,131 Z", "#995856", "#CF9181", "#EDBCA3", 3);
        Vessel(c, "Pulmonary trunk", 13, "M118,130 C120,112 128,95 144,84 C156,76 167,77 177,74", 17, true);
        Mouth(c, "Pulmonary trunk", 177, 74, 8.3, 3.5, true, 13, 1.13);
        Vessel(c, "Pulmonary trunk", 9, "M134,92 C122,83 112,82 99,83", 11, true);
        Shape(c, "Right atrium", 17, "M62,105 C66,96 78,91 92,94 C102,96 103,103 112,107 C105,112 95,111 89,116 C80,124 71,123 65,118 C61,115 59,110 62,105 Z", "#874D50", "#BA817A", "#DAB1A2", 2);
        Shape(c, "Left atrium", 17, "M145,102 C151,96 165,94 173,99 C179,103 183,110 181,119 C175,125 174,116 167,116 C156,117 154,109 146,111 Z", "#8E5452", "#CB8A77", "#E4AB8C", 2);
        // Epicardial coronary branches taper into fine vessels at the apex.
        using (var tx = c.PushTransform(Layer(19))) using (var op = c.PushOpacity(Active("Coronary vessels") ? 1 : .16))
        {
            string[] arteries = [
                "M129,116 C139,129 128,141 139,155 C148,168 143,179 153,191 C162,203 156,221 154,237",
                "M133,138 C121,144 112,155 103,162 C95,169 92,178 91,183",
                "M142,159 C131,162 124,175 111,179 C106,181 102,185 101,190",
                "M148,178 C137,180 135,193 126,198 C123,201 120,202 119,207",
                "M151,190 C161,185 169,181 173,170 C177,158 182,156 183,149",
                "M136,143 C151,139 155,128 166,126 C175,124 178,125 182,129",
                "M156,209 C163,207 168,199 171,192",
                "M128,118 C111,114 100,126 86,127 C76,127 69,135 65,141",
                "M93,126 C94,135 84,141 83,149 C80,157 75,160 75,166"];
            for (int i = 0; i < arteries.Length; i++)
            {
                var g = Ink.G(arteries[i]); double weight = i == 0 ? 3.6 : i == 7 ? 2.7 : 1.7;
                c.DrawGeometry(null, Ink.P("#935958", weight + 1.1), g);
                c.DrawGeometry(null, Ink.P("#E6B497", weight), g);
                using (c.PushTransform(Matrix.CreateTranslation(-1.45, .55))) c.DrawGeometry(null, Ink.P("#797184", weight * .42), g);
            }
            var rng = new Random(193);
            for (int j = 0; j < 32; j++)
            {
                double f = j / 32d, y = 139 + 88 * f, x = 133 + 23 * f + 2 * Math.Sin(f * 15);
                double d = (j % 2 == 0 ? 1 : -1) * (6 + rng.NextDouble() * 13) * (1 - .43 * f);
                Ink.Stroke(c, [new(x, y), new(x + d * .42, y + 1), new(x + d * .7, y + 6), new(x + d, y + 11)], j % 3 == 0 ? "#99686E" : "#B87F6B", .65);
            }
        }
        if (Active("Left ventricle"))
        {
            Shape(c, "Left ventricle", 22, "M154,145 C171,142 181,154 177,171 C174,187 164,200 160,215 C163,185 147,169 154,145 Z", "#985852", "#BF8370", "#E6AC8E", 3);
            Shape(c, "Left ventricle", 23, "M159,151 C171,146 174,157 171,169 C168,180 164,184 162,191 C163,174 155,164 159,151 Z", "#83484A", "#B4766A", "#D59A86", 2);
            using var detail = c.PushTransform(Layer(23));
            // Trabeculae, papillary muscles and fine chordae on the exposed ventricular wall.
            foreach (string path in new[]{
                "M157,150 C160,153 167,151 172,151 C170,155 169,156 167,157",
                "M160,167 C162,175 163,181 162,185 C164,185 167,177 166,174",
                "M171,161 C168,169 167,172 167,178",
                "M157,165 C159,174 161,181 160,190",
                "M165,182 C168,177 172,172 174,167"})
                c.DrawGeometry(null, Ink.P("#E6B297", 1.1), Ink.G(path));
            for (int j = 0; j < 7; j++)
            {
                double x = 157.5 + j * 2;
                Ink.Line(c, x, 152 + Math.Sin(j) * 1.8, 162 + j * .45, 170 + Math.Cos(j) * 2, "#E7C5A7", .52);
            }

        }
    }
    private void Conduction(DrawingContext c)
    {
        Ink.Stroke(c, Pathway, "#DCBA66", 3);
        Ink.Stroke(c, Pathway, "#FFF0A0", 1);
        Ink.Stroke(c, [Pathway[4], new(127, 178), new(111, 188), new(99, 177)], "#E8C76B", 1.9);
        c.DrawEllipse(Ink.B("#E1AF3D"), Ink.P("#FFF2AA"), Pathway[0], 3, 3);
        c.DrawEllipse(Ink.B("#E1AF3D"), Ink.P("#FFF2AA"), Pathway[3], 2.5, 2.5);

    }
    protected override void OnPointerPressed(PointerPressedEventArgs e) { _grab = e.GetPosition(this).X; _baseAngle = Angle; e.Pointer.Capture(this); e.Handled = true; }
    protected override void OnPointerMoved(PointerEventArgs e) { if (_grab is { } x) Rotate(_baseAngle + (e.GetPosition(this).X - x) * .55); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { _grab = null; e.Pointer.Capture(null); }
}

