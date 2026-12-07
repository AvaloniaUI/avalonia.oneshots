using Korin.ViewModels;
using SkiaSharp;

namespace Korin.Imaging;

public static partial class Optics
{
    private static void Metal(SKCanvas c, float x, float y, float r, SKColor a, SKColor b)
    {
        using var g = SKShader.CreateLinearGradient(new(x - r, y - r), new(x + r, y + r), [a, b, a, b], [0, .45f, .71f, 1], SKShaderTileMode.Clamp);
        using var p = Paint(SKColors.White); p.Shader = g; c.DrawCircle(x, y, r, p);
    }
    private static void DrawPhoropter(SKCanvas c, MainViewModel vm, float w, float h)
    {
        float s = Math.Min(w / 500, h / 290); c.Save(); c.Translate(w / 2, h / 2); c.Scale(s);
        var silver = new SKColor(197, 208, 207); var dark = new SKColor(70, 89, 92);
        Fill(c, new SKRect(-9, -145, 9, -83), silver); Fill(c, new SKRect(-112, -87, 112, -70), dark);
        for (int e = 0; e < 2; e++)
        {
            float sign = e == 0 ? -1 : 1, cx = sign * 88; Metal(c, cx, -37, 77, silver, dark); Metal(c, cx, 19, 64, silver, dark);
            Metal(c, cx + sign * 45, -49, 29, Mist, Ink); Metal(c, cx - sign * 43, -60, 23, silver, Ink);
            Metal(c, cx + sign * 62, 4, 20, silver, Ink); Metal(c, cx + sign * 43, 49, 16, Mist, Ink);
            Circle(c, cx, 5, 47, Ink); Circle(c, cx, 5, 43, new(116, 134, 136), 2); Circle(c, cx, 5, 36, new(39, 68, 75));
            using var glass = SKShader.CreateRadialGradient(new(cx - 9, -10), 61, [new SKColor(111, 171, 182), new SKColor(30, 62, 72), new SKColor(8, 22, 29)], null, SKShaderTileMode.Clamp);
            using var p = Paint(SKColors.White); p.Shader = glass; c.DrawCircle(cx, 5, 30, p);
            for (int j = 0; j < 36; j++) { double a = (j * 10 + vm.Refraction[e, 2]) * Math.PI / 180; float dx = (float)Math.Cos(a), dy = (float)Math.Sin(a); Line(c, cx + dx * 35, 5 + dy * 35, cx + dx * (j % 3 == 0 ? 41 : 38), 5 + dy * (j % 3 == 0 ? 41 : 38), j == 0 ? Orange : Mist); }
            Text(c, vm.Refraction[e, 0].ToString("+0.00;-0.00;0.00"), cx, -56, 10, SKColors.White, SKTextAlign.Center);
            Text(c, e == 0 ? "OD" : "OS", cx, 101, 13, Mist, SKTextAlign.Center);
        }
        c.Restore();
    }
    private static void DrawRays(SKCanvas c, MainViewModel vm, int eye, float w, float h)
    {
        c.Clear(new(239, 244, 240)); float lx = w * .40f, cy = h * .53f;
        float focus = w * (float)(.77 + .055 * (vm.Refraction[eye, 0] - vm.Patient.Sphere(eye, vm.Visit)) + .014 * vm.Refraction[eye, 1]);
        Line(c, 15, cy, w - 14, cy, new(155, 173, 174), .8f);
        var lens = new SKRect(lx - w * .035f, h * .15f, lx + w * .035f, h * .88f); Ellipse(c, lens, new(172, 207, 208)); Ellipse(c, lens, new(92, 145, 150), 1);
        float target = w * .77f; Line(c, target, h * .16f, target, h * .89f, new(157, 172, 173));
        for (int j = -3; j <= 3; j++)
        {
            float yy = cy + j * h * .076f, fy = yy + (float)Math.Sin(vm.Refraction[eye, 2] * Math.PI / 180) * j * 2;
            Line(c, 10, yy, lx, fy, Orange, 1); Line(c, lx, fy, focus, cy, Orange, 1); Line(c, focus, cy, w - 8, cy + (cy - fy) * (w - 8 - focus) / Math.Max(10, focus - lx), Orange.WithAlpha(139), .8f);
            var t = (float)((vm.Phase * .4 + j * .09) % 1 + 1) % 1; Circle(c, lx + t * (focus - lx), fy + t * (cy - fy), 1.8f, Orange);
        }
        Text(c, "OPTICAL AXIS", 12, h - 10, 9, Ink); Text(c, "RETINAL PLANE", w - 13, h - 10, 9, Ink, SKTextAlign.Right);
    }
    private static void DrawAcuity(SKCanvas c, MainViewModel vm, int eye, float w, float h)
    {
        c.Clear(new(245, 245, 234)); double error = Math.Abs(vm.Refraction[eye, 0] - vm.Patient.Sphere(eye, vm.Visit)) + .35 * Math.Abs(vm.Refraction[eye, 1]) + .45 * Math.Abs(Math.Sin(vm.Refraction[eye, 2] * Math.PI / 180));
        using var blur = SKImageFilter.CreateBlur((float)error * .7f, (float)error * .7f);
        using var p = Paint(Ink); p.ImageFilter = blur; float at = h * .28f;
        string[] rows = ["K", "R  N", "H  O  V", "T  A  K  E", "N  O  R  I  M"];
        for (int i = 0; i < rows.Length; i++) { float sz = Math.Min(h * .21f, w * .18f) * (float)Math.Pow(.71, i); using var font = new SKFont(Mono, sz); c.DrawText(rows[i], w / 2, at, SKTextAlign.Center, font, p); at += sz * .97f; }
    }
    internal static readonly string[] AnatomyNames = ["Cornea", "Crystalline lens", "Retina", "Optic nerve"];
    private static void DrawAnatomy(SKCanvas c, MainViewModel vm, float w, float h)
    {
        c.Clear(new(232, 240, 238)); float s = Math.Min(w / 510, h / 310); c.Save(); c.Translate(w * .51f, h * .50f); c.Scale(s);
        c.RotateDegrees((float)vm.ModelAngle * .42f);
        var shell = new SKRect(-156, -110, 141, 110);
        Ellipse(c, shell, new(206, 213, 201)); Ellipse(c, shell, new(87, 113, 113), 1.2f);
        using var nerve = new SKPath(); nerve.MoveTo(116, 31); nerve.CubicTo(153, 47, 165, 65, 214, 65); nerve.LineTo(211, 88); nerve.CubicTo(174, 86, 145, 69, 109, 60); nerve.Close();
        using var np = Paint(vm.Structure == 3 ? Orange : new(205, 169, 118)); c.DrawPath(nerve, np);
        Ellipse(c, new SKRect(-143, -102, 134, 102), vm.Structure == 2 ? Orange : new(179, 103, 67));
        Ellipse(c, new SKRect(-135, -94, 126, 94), new(207, 224, 217));
        using var cornea = new SKPath(); cornea.MoveTo(-114, -76); cornea.CubicTo(-192, -60, -194, 61, -114, 77); cornea.CubicTo(-155, 33, -156, -33, -114, -76); cornea.Close();
        using var cp = Paint(vm.Structure == 0 ? new(98, 181, 181) : new(151, 199, 201)); c.DrawPath(cornea, cp);
        Ellipse(c, new SKRect(-105, -47, -62, 47), vm.Structure == 1 ? new(244, 193, 119) : new(184, 212, 198));
        Ellipse(c, new SKRect(-105, -47, -62, 47), new(94, 147, 143), 1.5f);
        Line(c, -112, -67, -103, -19, new(90, 112, 77), 6); Line(c, -112, 68, -103, 19, new(90, 112, 77), 6);
        for (int i = -2; i <= 2; i++) { Line(c, -213, i * 12, -82, i * 12, Orange.WithAlpha(140)); Line(c, -82, i * 12, 122, 8, Orange.WithAlpha(140)); }
        float[] px = [-163, -82, 105, 172], py = [-12, -30, -56, 68]; float xx = px[vm.Structure], yy = py[vm.Structure];
        Circle(c, xx, yy, 5, Orange, 2); Line(c, xx, yy, xx + 17, yy - 20, Orange); c.Restore();
        Text(c, AnatomyNames[vm.Structure].ToUpperInvariant(), 16, h - 14, 11, Ink);
    }
}
