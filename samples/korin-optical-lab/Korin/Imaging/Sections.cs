using Avalonia;
using Korin.ViewModels;
using SkiaSharp;
using System.Runtime.InteropServices;

namespace Korin.Imaging;

public static partial class Optics
{
    private static SKColor Ramp(double t, params SKColor[] colors)
    {
        double f = Math.Clamp(t, 0, 1) * (colors.Length - 1); int i = Math.Min((int)f, colors.Length - 2); f -= i;
        return new((byte)(colors[i].Red * (1 - f) + colors[i + 1].Red * f), (byte)(colors[i].Green * (1 - f) + colors[i + 1].Green * f), (byte)(colors[i].Blue * (1 - f) + colors[i + 1].Blue * f));
    }
    private static readonly SKColor[] Thermal = [new(30, 57, 93), new(51, 123, 152), new(72, 170, 158), new(190, 202, 121), new(240, 184, 97), new(213, 100, 67)];
    private static readonly SKColor[] Greys = [new(36, 41, 48), new(117, 128, 133), new(245, 243, 231)];
    private static double Layer(double x, int patient, int eye, double scan)
    {
        double mid = .51 + .035 * Math.Sin(patient * .8 + eye);
        return .37 + .045 * Math.Cos(x * 5 + patient * .3) + .025 * Math.Sin(9 * x + scan * 3) + .154 * Math.Exp(-Math.Pow((x - mid) / .105, 2) - Math.Pow((scan - .51) / .24, 2));
    }
    private static SKImage Raster(Plate plate, MainViewModel vm, int eye, int visit)
    {
        int mode = plate == Plate.Field ? vm.MapMode : 0;
        int scan = plate == Plate.Section ? (int)Math.Round(vm.Get(visit).Scan * 100) : 0;
        var key = (plate, vm.Patient.Index, eye, visit, mode, scan);
        if (Rasters.TryGetValue(key, out var cached)) return cached;
        int w = plate == Plate.Section ? 680 : 230, h = plate == Plate.Section ? 320 : 230;
        using var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Opaque);
        var bytes = new byte[w * h * 4]; var rng = new Random(7234 + vm.Patient.Index * 17 + eye);
        for (int ix = 0; ix < w; ix++)
        {
            double x = (double)ix / (w - 1), surface = Layer(x, vm.Patient.Index, eye, scan * .01);
            double basal = .67 + .035 * Math.Cos(x * 4.9 + vm.Patient.Index * .35) + .018 * Math.Sin(9 * x + scan * .03) + (vm.Patient.Thickness(eye, visit) - 260) * .0009;
            double shadow = 1 - .42 * Math.Pow(Math.Max(0, Math.Sin(55 * x + vm.Patient.Index) + .26 * Math.Sin(93 * x)) * .8, 8);
            for (int iy = 0; iy < h; iy++)
            {
                double y = (double)iy / (h - 1); SKColor color;
                if (plate == Plate.Section)
                {
                    double d = (y - surface) / (basal - surface), speck = rng.NextDouble();
                    double G(double n, double width) => Math.Exp(-Math.Pow((d - n) / width, 2));
                    double val = d < 0 ? 4 + 6 * speck : d < 1.21 ? 23 + 57 * G(.02, .063) + 35 * G(.18, .088) + 66 * G(.42, .077) + 38 * G(.61, .06) + 133 * G(.86, .032) + 172 * G(1, .061) : 16 + 32 * Math.Exp(-3 * (d - 1.2)) * (1 + Math.Sin(x * 72 + y * 32) * Math.Sin(x * 17 - y * 55));
                    val *= shadow * (.33 + 1.49 * speck); byte b = (byte)Math.Clamp(val, 1, 250); color = new(b, (byte)Math.Min(255, b + 3), (byte)Math.Min(255, b + 4));
                }
                else
                {
                    double nx = 2 * x - 1, ny = 2 * y - 1;
                    double field = vm.Patient.Field(nx, ny, eye, visit);
                    double t = (field - 16) / 19;
                    if (plate == Plate.Thickness) t = .23 + .63 * Math.Exp(-Math.Pow((Math.Sqrt(nx * nx + ny * ny) - .44) / .32, 2)) + .09 * Math.Sin(nx * 3 + vm.Patient.Index + eye) + visit * .015;
                    else if (mode == 2) t = (field - 33 + 7 * (nx * nx + ny * ny) + 8) / 10;
                    double steps = Math.Clamp(t, 0, 1) * 14;
                    t = (Math.Floor(steps) + .55 * (steps % 1)) / 14;
                    color = Ramp(t, plate == Plate.Field && mode == 1 ? Greys : Thermal);
                }
                int o = (iy * w + ix) * 4; bytes[o] = color.Red; bytes[o + 1] = color.Green; bytes[o + 2] = color.Blue; bytes[o + 3] = 255;
            }
        }
        Marshal.Copy(bytes, 0, bmp.GetPixels(), bytes.Length); var result = SKImage.FromBitmap(bmp);
        if (Rasters.Count >= 16) { var old = Rasters.Keys.First(); Rasters[old].Dispose(); Rasters.Remove(old); }
        return Rasters[key] = result;
    }
    private static void DrawMap(SKCanvas c, Plate plate, MainViewModel vm, int eye, int visit, float x, float y, float r, bool small)
    {
        c.Save(); using var clip = new SKPath(); clip.AddCircle(x, y, r); c.ClipPath(clip, SKClipOperation.Intersect, true);
        if (plate == Plate.Bowl)
        {
            using var glow = SKShader.CreateRadialGradient(new(x - r * .22f, y - r * .29f), r * 1.44f, [new SKColor(224, 229, 217), new SKColor(182, 198, 189), new SKColor(117, 142, 141), new SKColor(53, 76, 80)], [0, .51f, .81f, 1], SKShaderTileMode.Clamp);
            using var p = Paint(SKColors.White); p.Shader = glow; c.DrawCircle(x, y, r, p);
            Line(c, x - 6, y, x + 6, y, Orange, 1.4f); Line(c, x, y - 6, x, y + 6, Orange, 1.4f);
            if (vm.Running && vm.Progress < MainViewModel.Sites.Length)
            {
                var site = MainViewModel.Sites[vm.Progress]; float sx = x + (float)site.X * r, sy = y + (float)site.Y * r;
                float pulse = (float)(.5 + .5 * Math.Cos(vm.Phase * 6));
                Circle(c, sx, sy, 8 + 4 * pulse, SKColors.White.WithAlpha(53)); Circle(c, sx, sy, 2.2f + 2 * pulse, SKColors.White);
            }
        }
        else
        {
            bool live = vm.Page == Station.Perimeter && !small;
            if (live) Circle(c, x, y, r, new(42, 61, 65));
            else c.DrawImage(Raster(plate, vm, eye, visit), new SKRect(x - r, y - r, x + r, y + r), new SKSamplingOptions(SKFilterMode.Linear));
            for (int n = 1; n <= 3; n++) Circle(c, x, y, r * n / 3, SKColors.White.WithAlpha(83), .6f);
            for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; Line(c, x, y, x + r * (float)Math.Cos(a), y + r * (float)Math.Sin(a), SKColors.White.WithAlpha(63), .7f); }
            if (plate == Plate.Field && !small)
            {
                var sites = MainViewModel.Sites;
                int count = live ? vm.Progress : sites.Length;
                for (int i = 0; i < count; i++)
                {
                    var a = sites[i]; float xx = x + (float)a.X * r, yy = y + (float)a.Y * r;
                    double v = vm.Patient.Field(a.X, a.Y, eye, visit);
                    if (live) Circle(c, xx, yy, 5, vm.Response(i) ? Ramp((v - 16) / 19, Thermal) : Orange);
                    else if (vm.MapMode == 3) Text(c, Math.Round(v).ToString(), xx, yy + 3, Math.Clamp(r * .059f, 8, 13), Ink, SKTextAlign.Center);
                    else Circle(c, xx, yy, 1.65f, Ink.WithAlpha(178));
                }
                float xx1 = x + (float)vm.Region.X * r, yy1 = y + (float)vm.Region.Y * r;
                Circle(c, xx1, yy1, 7, Orange, 1.6f); Circle(c, xx1, yy1, 1.4f, Orange);
            }
        }
        c.Restore(); if (!small) ScaleRing(c, x, y, r, true);
    }
    private static void DrawSection(SKCanvas c, MainViewModel vm, int eye, int visit, float w, float h, bool small)
    {
        var rect = new SKRect(0, h * .04f, w, h * .96f);
        c.DrawImage(Raster(Plate.Section, vm, eye, visit), rect, new SKSamplingOptions(SKFilterMode.Linear));
        if (!small && vm.Layers)
        {
            foreach (var lower in new[] { false, true })
            {
                using var path = new SKPath(); double scan = vm.Get(visit).Scan;
                for (int n = 0; n <= 160; n++)
                {
                    double x = n / 160d; double y = lower ? .67 + .035 * Math.Cos(x * 4.9 + vm.Patient.Index * .35) + .018 * Math.Sin(x * 9 + scan * 3) + (vm.Patient.Thickness(eye, visit) - 260) * .0009 : Layer(x, vm.Patient.Index, eye, scan);
                    float py = rect.Top + rect.Height * (float)y; if (n == 0) path.MoveTo(0, py); else path.LineTo((float)x * w, py);
                }
                using var p = Paint(lower ? new(99, 208, 178) : Orange, 1); c.DrawPath(path, p);
            }
            Text(c, "ILM", 12, h * .29f, 10, Orange); Text(c, "RPE", 12, h * .81f, 10, new(99, 208, 178));
        }
        if (!small) { Line(c, w - 66, h - 24, w - 16, h - 24, Mist, 2); Text(c, "1 mm", w - 41, h - 11, 9, Mist, SKTextAlign.Center); }
    }
}
