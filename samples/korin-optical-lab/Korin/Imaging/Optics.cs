using Avalonia;
using Avalonia.Platform;
using Korin.ViewModels;
using SkiaSharp;
using System.Runtime.InteropServices;

namespace Korin.Imaging;

public static partial class Optics
{
    public static readonly SKColor Ink = SKColor.Parse("#19282D"), Orange = SKColor.Parse("#FF6844"), Mist = SKColor.Parse("#A4B8B9");
    public static readonly SKColor Bed = SKColor.Parse("#142125"), Grid = SKColor.Parse("#34464A");
    private static readonly SKTypeface Mono = LoadFont();
    private static readonly Dictionary<(string, int, int), SKImage> Atlas = [];
    private static readonly Dictionary<(Plate, int, int, int, int, int), SKImage> Rasters = [];
    private static SKTypeface LoadFont()
    {
        using var stream = AssetLoader.Open(new Uri("avares://Korin/Assets/Fonts/IBMPlexMono-Regular.ttf"));
        return SKTypeface.FromStream(stream);
    }
    private static SKImage Photo(string kind, int patient, int eye)
    {
        var key = (kind, patient, eye);
        if (Atlas.TryGetValue(key, out var image)) return image;
        using var stream = AssetLoader.Open(new Uri($"avares://Korin/Assets/Atlas/{kind}-{patient:00}-{eye}.jpg"));
        if (Atlas.Count >= 12) { var first = Atlas.Keys.First(); Atlas[first].Dispose(); Atlas.Remove(first); }
        return Atlas[key] = SKImage.FromEncodedData(stream);
    }
    internal static SKPaint Paint(SKColor color, float width = 0) => new() { Color = color, IsAntialias = true, Style = width > 0 ? SKPaintStyle.Stroke : SKPaintStyle.Fill, StrokeWidth = width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    internal static void Line(SKCanvas c, float x, float y, float x2, float y2, SKColor color, float width = 1)
    { using var p = Paint(color, width); c.DrawLine(x, y, x2, y2, p); }
    internal static void Circle(SKCanvas c, float x, float y, float r, SKColor color, float width = 0)
    { using var p = Paint(color, width); c.DrawCircle(x, y, r, p); }
    internal static void Text(SKCanvas c, string text, float x, float y, float size, SKColor color, SKTextAlign align = SKTextAlign.Left)
    { using var p = Paint(color); using var font = new SKFont(Mono, size) { Edging = SKFontEdging.Antialias }; c.DrawText(text, x, y, align, font, p); }
    internal static void Ellipse(SKCanvas c, SKRect rect, SKColor color, float width = 0)
    { using var p = Paint(color, width); c.DrawOval(rect, p); }
    internal static void Fill(SKCanvas c, SKRect rect, SKColor color)
    { using var p = Paint(color); c.DrawRect(rect, p); }
    internal static (float X, float Y, float R) Frame(float w, float h, bool small) =>
        (w * .5f, h * .50f, Math.Max(4, Math.Min(w, h) * .5f - (small ? 5 : 31)));
    public static void Draw(SKCanvas c, Plate plate, MainViewModel vm, int eye, int visit, float w, float h, bool small = false, float opening = 1)
    {
        c.Save(); c.ClipRect(SKRect.Create(w, h)); c.Clear(Bed);
        if (!small)
        {
            using var dots = Paint(SKColor.Parse("#314145"));
            for (float y = 12; y < h; y += 16) for (float x = 12; x < w; x += 16) c.DrawCircle(x, y, .65f, dots);
        }
        var (cx, cy, r) = Frame(w, h, small);
        if (small && plate is Plate.Fundus or Plate.Iris)
        {
            // Contact prints show a crop large enough to distinguish anatomical detail.
            float side = Math.Max(w, h) * 1.02f;
            c.DrawImage(Photo(plate == Plate.Iris ? "iris" : "fundus", vm.Patient.Index, eye), new SKRect(cx - side / 2, cy - side / 2, cx + side / 2, cy + side / 2), new SKSamplingOptions(SKFilterMode.Linear));
            c.Restore(); return;
        }
        switch (plate)
        {
            case Plate.Fundus:
                DrawFundus(c, vm, eye, visit, cx, cy, r, small, opening); break;
            case Plate.Iris:
                DrawIris(c, vm, eye, cx, cy, r, small); break;
            case Plate.Field:
            case Plate.Thickness:
            case Plate.Bowl:
                DrawMap(c, plate, vm, eye, visit, cx, cy, r, small); break;
            case Plate.Section: DrawSection(c, vm, eye, visit, w, h, small); break;
            case Plate.Phoropter: DrawPhoropter(c, vm, w, h); break;
            case Plate.Rays: DrawRays(c, vm, eye, w, h); break;
            case Plate.Acuity: DrawAcuity(c, vm, eye, w, h); break;
            case Plate.Anatomy: DrawAnatomy(c, vm, w, h); break;
        }
        c.Restore();
    }
    internal static void ScaleRing(SKCanvas c, float x, float y, float r, bool labels)
    {
        Circle(c, x, y, r + 2, new SKColor(112, 143, 146), .7f);
        Circle(c, x, y, r + 9, Grid, .7f);
        for (int i = 0; i < 120; i++)
        {
            double a = i * Math.PI / 60; float dx = (float)Math.Sin(a), dy = -(float)Math.Cos(a);
            int len = i % 10 == 0 ? 8 : i % 5 == 0 ? 5 : 2;
            var col = i == 0 ? Orange : i % 10 == 0 ? Mist : new SKColor(93, 114, 118);
            Line(c, x + (r + 6) * dx, y + (r + 6) * dy, x + (r + 6 + len) * dx, y + (r + 6 + len) * dy, col, .8f);
        }
        if (labels) for (int i = 0; i < 4; i++)
        {
            double a = i * Math.PI / 2;
            Text(c, (i * 90).ToString() + "°", x + (float)Math.Sin(a) * (r + 21), y - (float)Math.Cos(a) * (r + 21) + 3, 8, Mist, SKTextAlign.Center);
        }
    }
    private static void DrawFundus(SKCanvas c, MainViewModel vm, int eye, int visit, float x, float y, float r, bool small, float opening)
    {
        var obs = vm.Get(visit); var pose = vm.Page == Station.Archive ? vm.Record.Eyes[eye] : obs.Eyes[eye];
        c.Save();
        using var disc = new SKPath(); disc.AddCircle(x, y, r * opening);
        c.ClipPath(disc, SKClipOperation.Intersect, true);
        var compare = vm.Compare && !small && vm.Page == Station.Retina;
        void layer(int date)
        {
            c.Save(); c.Translate(x + (float)pose.PanX * r, y + (float)pose.PanY * r); c.RotateDegrees((float)pose.Rotation); c.Scale(r * (float)pose.Zoom);
            float lum = (float)pose.Brightness * 1.5f - date * 1.8f;
            float con = (float)pose.Contrast;
            float offset = (128 * (1 - con) + lum) / 255f;
            int spectrum = vm.Page == Station.Archive ? vm.Record.Spectrum : obs.Spectrum;
            float[] m = spectrum switch
            {
                1 => [0, .82f, 0, 0, 0, 0, 1.58f, 0, 0, 0, 0, .78f, 0, 0, 0, 0, 0, 0, 1, 0],
                2 => [.30f, .60f, .10f, 0, 0, .30f, .60f, .10f, 0, 0, .30f, .60f, .10f, 0, 0, 0, 0, 0, 1, 0],
                _ => [1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0]
            };
            for (int row = 0; row < 3; row++) { for (int j = 0; j < 3; j++) m[row * 5 + j] *= con; m[row * 5 + 4] = offset; }
            using var filter = SKColorFilter.CreateColorMatrix(m);
            using var paint = Paint(SKColors.White); paint.ColorFilter = filter;
            var image = Photo("fundus", vm.Patient.Index, eye);
            c.DrawImage(image, new SKRect(-1, -1, 1, 1), new SKSamplingOptions(SKFilterMode.Linear), paint);
            if (date > 0)
            {
                float px = (eye == 0 ? 1 : -1) * (.20f + .05f * MathF.Sin(vm.Patient.Index));
                using var tint = SKShader.CreateRadialGradient(new SKPoint(px, .02f), .27f, [new SKColor(61, 29, 13, (byte)(date * 18)), SKColors.Transparent], null, SKShaderTileMode.Clamp);
                using var spot = Paint(SKColors.White); spot.Shader = tint; c.DrawCircle(px, .02f, .27f, spot);
            }
            c.Restore();
        }
        layer(visit);
        float divider = x - r + 2 * r * (float)vm.Divider;
        if (compare) { c.Save(); c.ClipRect(new SKRect(x - r, y - r, divider, y + r)); layer(vm.Reference); c.Restore(); Line(c, divider, y - r, divider, y + r, Orange, 1.4f); }
        if (!small)
        {
            foreach (var mark in obs.Marks[eye]) DrawMark(c, mark, pose, x, y, r);
            if (vm.Page == Station.Tomography)
            {
                float sy = y + r * (float)(2 * obs.Scan - 1); Line(c, x - r, sy, x + r, sy, Orange, 1.8f);
                Circle(c, x + .65f * r, sy, 4, Orange);
            }
            else if (vm.Guides)
            {
                for (int i = 0; i < 4; i++) { c.Save(); c.Translate(x, y); c.RotateDegrees(i * 90); Line(c, 0, -r + 2, 0, -r + 13, SKColors.White.WithAlpha(146), .8f); c.Restore(); }
            }
        }
        c.Restore();
        if (!small && vm.Guides) ScaleRing(c, x, y, r, true);
        if (compare) { Fill(c, new SKRect(divider - 9, y - 10, divider + 9, y + 10), Orange); Text(c, "‹›", divider, y + 4, 13, SKColors.White, SKTextAlign.Center); }
    }
    public static Point Project(Point p, EyePose pose, double cx, double cy, double r, bool inverse = false)
    {
        var a = pose.Rotation * Math.PI / 180; double co = Math.Cos(a), si = Math.Sin(a), s = r * pose.Zoom;
        cx += pose.PanX * r; cy += pose.PanY * r;
        if (!inverse) return new(cx + s * (co * p.X - si * p.Y), cy + s * (si * p.X + co * p.Y));
        double dx = (p.X - cx) / s, dy = (p.Y - cy) / s;
        return new(co * dx + si * dy, -si * dx + co * dy);
    }
    private static void DrawMark(SKCanvas c, Mark m, EyePose pose, float x, float y, float r)
    {
        var a = Project(m.Points[0], pose, x, y, r); var b = Project(m.Points[^1], pose, x, y, r);
        using var p = Paint(Orange, 1.2f);
        if (m.Kind == Tool.Ellipse)
        {
            var start = m.Points[0]; var end = m.Points[^1];
            c.Save(); c.Translate(x + (float)pose.PanX * r, y + (float)pose.PanY * r); c.RotateDegrees((float)pose.Rotation);
            float s = (float)pose.Zoom * r; c.DrawOval(new SKRect((float)Math.Min(start.X, end.X) * s, (float)Math.Min(start.Y, end.Y) * s, (float)Math.Max(start.X, end.X) * s, (float)Math.Max(start.Y, end.Y) * s), p); c.Restore();
        }
        else if (m.Kind is Tool.Distance or Tool.Outline)
        {
            using var path = new SKPath(); path.MoveTo((float)a.X, (float)a.Y);
            foreach (var point in m.Points.Skip(1)) { var v = Project(point, pose, x, y, r); path.LineTo((float)v.X, (float)v.Y); }
            if (m.Kind == Tool.Outline) path.Close(); c.DrawPath(path, p);
        }
        Circle(c, (float)a.X, (float)a.Y, 3, Orange, 1);
        Circle(c, (float)b.X, (float)b.Y, 3, Orange);
        string label = m.Kind switch { Tool.Distance => $"{((Vector)(m.Points[^1] - m.Points[0])).Length * 4.5:F2} mm", Tool.Label or Tool.Point => m.Label, _ => "" };
        if (label.Length > 0) { Line(c, (float)b.X, (float)b.Y, (float)b.X + 9, (float)b.Y - 10, Orange); Text(c, label, (float)b.X + 12, (float)b.Y - 9, 10, SKColors.White); }
    }
    private static void DrawIris(SKCanvas c, MainViewModel vm, int eye, float x, float y, float r, bool small)
    {
        c.Save(); using var clip = new SKPath(); clip.AddCircle(x, y, r); c.ClipPath(clip, SKClipOperation.Intersect, true);
        c.Save(); c.Translate(x, y); c.RotateDegrees((float)vm.Angle * .32f);
        var z = r * (float)vm.IrisZoom; c.DrawImage(Photo("iris", vm.Patient.Index, eye), new SKRect(-z, -z, z, z), new SKSamplingOptions(SKFilterMode.Linear));
        c.Restore();
        if (!small)
        {
            float bx = x + ((float)vm.Beam * 2 - 1) * r;
            c.Save(); c.RotateDegrees((float)vm.Angle, bx, y);
            byte alpha = (byte)(vm.Intensity * 218);
            using var shader = SKShader.CreateLinearGradient(new(bx - 20, y), new(bx + 18, y), [SKColors.Transparent, new SKColor(195, 229, 252, 73), new SKColor(237, 250, 255, alpha), new SKColor(203, 238, 255, 36), SKColors.Transparent], [0, .39f, .51f, .66f, 1], SKShaderTileMode.Clamp);
            using var p = Paint(SKColors.White); p.Shader = shader; c.DrawRect(new SKRect(bx - 20, y - 2 * r, bx + 19, y + 2 * r), p); c.Restore();
        }
        c.Restore(); if (!small) ScaleRing(c, x, y, r, true);
    }
    public static string Encode(Plate kind, MainViewModel vm, int eye, int visit, int w = 520, int h = 360)
    {
        using var surface = SKSurface.Create(new SKImageInfo(w, h));
        Draw(surface.Canvas, kind, vm, eye, visit, w, h);
        using var image = surface.Snapshot(); using var data = image.Encode(SKEncodedImageFormat.Jpeg, 87);
        return "data:image/jpeg;base64," + Convert.ToBase64String(data.ToArray());
    }
}
