using System;
using System.Collections.Generic;
using Avalonia;
using LinneaDental.Models;

namespace LinneaDental.Drawing;

/// <summary>
/// The photographic half of the synthesiser: a frontal view of the closed teeth and two mirror views of
/// the arches from above, in colour. Buffers hold blue, green and red per pixel in the range 0..1.
/// </summary>
public static partial class ImageSynth
{
    private readonly record struct Rgb(float R, float G, float B)
    {
        public Rgb Scale(float f) => new(R * f, G * f, B * f);
        public static Rgb Mix(Rgb a, Rgb b, float t) => new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
    }

    private static readonly Rgb Gingiva = new(0.91f, 0.58f, 0.56f);
    private static readonly Rgb Mucosa = new(0.78f, 0.38f, 0.39f);
    private static readonly Rgb DeepMouth = new(0.2f, 0.06f, 0.06f);
    private static readonly Rgb AmalgamGrey = new(0.44f, 0.445f, 0.46f);
    private static readonly Rgb CariesBrown = new(0.36f, 0.22f, 0.13f);
    private static readonly Rgb Porcelain = new(0.955f, 0.935f, 0.885f);
    private static readonly Rgb Gold = new(0.84f, 0.67f, 0.33f);

    /// <summary>The patient's own tooth shade: everybody's enamel is a slightly different ivory.</summary>
    private static Rgb EnamelShade(int patientId)
    {
        var value = 1f - 0.06f * Hash(patientId * 31 + 7);
        var warmth = 0.05f * Hash(patientId * 31 + 8);
        return new Rgb(0.95f * value, (0.915f - warmth * 0.3f) * value, (0.84f - warmth) * value);
    }

    private static void Put(float[] buf, int i, Rgb c, float a)
    {
        buf[i] += (c.B - buf[i]) * a;
        buf[i + 1] += (c.G - buf[i + 1]) * a;
        buf[i + 2] += (c.R - buf[i + 2]) * a;
    }

    private static void Mul(float[] buf, int i, float f)
    {
        buf[i] *= f;
        buf[i + 1] *= f;
        buf[i + 2] *= f;
    }

    /// <summary>A cheap bell curve of a squared distance: close to exp(-q) and exactly zero beyond q = 3.</summary>
    private static float Bell(float q)
    {
        if (q >= 3f) return 0f;
        var v = 1f - q * (1f / 3f);
        return v * v * v;
    }

    /// <summary>Soft tissue is smooth, so it is shaded on a grid this many pixels apart and enlarged.</summary>
    private const int Coarse = 3;

    /// <summary>Enlarges a coarse three-channel grid (samples every <see cref="Coarse"/> pixels) to full size.</summary>
    private static void Enlarge(float[] src, int cw, float[] dst, int w, int h)
    {
        var xi = new int[w];
        var xt = new float[w];
        for (var x = 0; x < w; x++)
        {
            var fx = (x + 0.5f) / Coarse;
            xi[x] = (int)fx * 3;
            xt[x] = fx - (int)fx;
        }
        for (var y = 0; y < h; y++)
        {
            var fy = (y + 0.5f) / Coarse;
            var iy = (int)fy;
            var ty = fy - iy;
            var r0 = iy * cw * 3;
            var r1 = r0 + cw * 3;
            var o = y * w * 3;
            for (var x = 0; x < w; x++)
            {
                var i = xi[x];
                var t = xt[x];
                for (var c = 0; c < 3; c++)
                {
                    var top = src[r0 + i + c] + (src[r0 + i + 3 + c] - src[r0 + i + c]) * t;
                    var bottom = src[r1 + i + c] + (src[r1 + i + 3 + c] - src[r1 + i + c]) * t;
                    dst[o++] = top + (bottom - top) * ty;
                }
            }
        }
    }

    /// <summary>A running mean over a line, used to take the scallops out of a gum line.</summary>
    private static float[] Mean(float[] a, int radius)
    {
        var n = a.Length;
        var r = new float[n];
        var sum = 0f;
        for (var i = -radius; i <= radius; i++) sum += a[Math.Clamp(i, 0, n - 1)];
        for (var i = 0; i < n; i++)
        {
            r[i] = sum / (2 * radius + 1);
            sum += a[Math.Clamp(i + radius + 1, 0, n - 1)] - a[Math.Clamp(i - radius, 0, n - 1)];
        }
        return r;
    }

    /// <summary>Softens, adds a little sensor noise and converts to bytes.</summary>
    private static byte[] Print(float[] buf, int w, int h, int seed)
    {
        Soften(buf, w, h, 3);
        var px = new byte[buf.Length];
        var n = unchecked((uint)(seed * 2246822519u + 977u)) | 1u;
        for (var i = 0; i < buf.Length; i += 3)
        {
            n ^= n << 13;
            n ^= n >> 17;
            n ^= n << 5;
            var grain = ((n & 0xFFFF) / 65536f - 0.5f) * 0.022f;
            for (var c = 0; c < 3; c++)
            {
                var v = buf[i + c] + grain;
                px[i + c] = (byte)(v <= 0f ? 0 : v >= 1f ? 255 : (int)(v * 255f + 0.5f));
            }
        }
        return px;
    }

    // ───────────────────────────── Frontal view ─────────────────────────────

    private struct FrontPlace
    {
        public int Fdi;
        public float Cx, EdgeY, Sx, Sy, Dim;
        public int Dir, Flip;
    }

    private static byte[] Frontal(int w, int h, ToothState[] teeth, ImageAsset image)
    {
        var buf = new float[w * h * 3];
        var seed = image.Seed;
        var pid = image.PatientId;
        var enamel = EnamelShade(pid);

        // The six front teeth of each jaw sit in their agreed regions; the premolars and first molars
        // recede into the cheeks on either side, narrower and darker as they turn away.
        var list = new List<FrontPlace>();
        var (upperRow, lowerRow) = ImageLayout.Rows(ImageKind.IntraoralFrontal);
        float[] narrow = { 0.76f, 0.58f, 0.44f };
        float[] shrink = { 0.96f, 0.9f, 0.83f };
        float[] dim = { 0.86f, 0.7f, 0.54f };
        foreach (var row in new[] { lowerRow, upperRow })
        {
            var upper = Teeth.IsUpper(row[0]);
            float scale = 0;
            foreach (var fdi in row)
            {
                var r = ImageLayout.ToothRegion(ImageKind.IntraoralFrontal, fdi);
                var g = GeomOf(fdi);
                scale = (float)(r.Width * w) / g.W;
                list.Add(new FrontPlace
                {
                    Fdi = fdi, Cx = (float)(r.Center.X * w), Sx = scale, Sy = scale, Dim = 1f,
                    EdgeY = (float)((upper ? r.Bottom : r.Y) * h), Dir = upper ? -1 : 1,
                    Flip = Teeth.IsPatientRight(fdi) ? -1 : 1
                });
            }
            for (var side = -1; side <= 1; side += 2)
            {
                var edge = side < 0 ? row[0] : row[^1];
                var er = ImageLayout.ToothRegion(ImageKind.IntraoralFrontal, edge);
                var cursor = (float)((side < 0 ? er.X : er.Right) * w);
                var baseY = (float)((upper ? er.Bottom : er.Y) * h);
                var fdi = edge;
                for (var i = 0; i < 3; i++)
                {
                    if (Teeth.Neighbour(fdi, side) is not { } n) break;
                    fdi = n;
                    var g = GeomOf(fdi);
                    var wpx = g.W * scale * narrow[i];
                    list.Add(new FrontPlace
                    {
                        Fdi = fdi, Cx = cursor + side * wpx * 0.5f, Sx = scale * narrow[i], Sy = scale * shrink[i], Dim = dim[i],
                        EdgeY = baseY - (i + 1) * 0.9f * scale * (upper ? 1f : 0.6f), Dir = upper ? -1 : 1,
                        Flip = Teeth.IsPatientRight(fdi) ? -1 : 1
                    });
                    cursor += side * wpx;
                }
            }
        }

        // Behind everything: the dark of the mouth.
        var behind = new Rgb[w];
        for (var x = 0; x < w; x++)
            behind[x] = DeepMouth.Scale(0.5f + 1.2f * Step(0.02f, 0.3f, Math.Min(x, w - 1 - x) / (float)w));
        for (var y = 0; y < h; y++)
        {
            var o = y * w * 3;
            for (var x = 0; x < w; x++)
            {
                var c = behind[x];
                buf[o++] = c.B;
                buf[o++] = c.G;
                buf[o++] = c.R;
            }
        }

        // Lower teeth first; the upper teeth close a little way over them.
        var marginU = new float[w];
        var marginL = new float[w];
        var bulge = new float[w * 2];
        var hasU = new bool[w];
        var hasL = new bool[w];
        foreach (var ft in list)
        {
            var g = GeomOf(ft.Fdi);
            var st = teeth[ft.Fdi];
            var gone = st.Missing && !st.Implant;
            var t = ft;
            if (t.Dir < 0) t.EdgeY += 0.9f * t.Sy;
            if (!gone) FrontTooth(buf, w, h, g, st, t, enamel, pid * 7919 + ft.Fdi * 131);

            // The gum line over this tooth: highest in the middle of the tooth, dipping into a papilla between neighbours.
            var half = g.W * 0.5f * ft.Sx;
            var x0 = Math.Max(0, (int)MathF.Floor(ft.Cx - half));
            var x1 = Math.Min(w - 1, (int)MathF.Ceiling(ft.Cx + half));
            var recession = 0.5f * Hash(pid * 53 + ft.Fdi);
            for (var x = x0; x <= x1; x++)
            {
                var rel = Math.Min(1f, MathF.Abs(x + 0.5f - ft.Cx) / half);
                var ly = gone ? g.Ch - 3.6f - 0.6f * rel * rel : g.Ch - 0.2f + recession - 3.1f * MathF.Pow(rel, 2.6f);
                var y = t.EdgeY + ft.Dir * ly * ft.Sy;
                if (ft.Dir < 0) { marginU[x] = y; hasU[x] = true; }
                else { marginL[x] = y; hasL[x] = true; }
                bulge[(ft.Dir < 0 ? 0 : w) + x] = gone ? 0f : (1f - rel * rel) * ft.Dim;
            }
        }
        var mm = list[0].Sx;
        var closeY = (float)(ImageLayout.ToothRegion(ImageKind.IntraoralFrontal, upperRow[0]).Bottom * h);
        Extend(marginU, hasU, closeY + 1f, 3.5f * mm);
        Extend(marginL, hasL, closeY - 1f, 3.5f * mm);

        // The colour of the gum follows the general line of the margin, not each scallop of it.
        var blur = Math.Max(2, (int)(3.2f * mm));
        var evenU = Mean(Mean(marginU, blur), blur);
        var evenL = Mean(Mean(marginL, blur), blur);
        var cw = w / Coarse + 2;
        var chh = h / Coarse + 2;
        var coarse = new float[cw * chh * 3];
        var shade = Mucosa.Scale(0.62f);
        for (var cy = 0; cy < chh; cy++)
        {
            var y = cy * Coarse;
            for (var cx = 0; cx < cw; cx++)
            {
                var x = Math.Min(w - 1, cx * Coarse);
                var du = evenU[x] - y;
                var dl = y - evenL[x];
                var upper = du > dl;
                var depth = Math.Max(0f, (upper ? du : dl) / mm);
                var soft = Sample(Soft, x * 0.11f + seed % 89, y * 0.11f);
                var c = Rgb.Mix(Gingiva, Mucosa, Step(4.6f, 8.5f, depth + 1.2f * Sample(Soft, x * 0.045f, y * 0.02f + 3f)));
                c = Rgb.Mix(c, shade, Step(9.5f, 16f, depth));
                // Each root raises the gum over it a little, and the raised part catches the light.
                var tone = 1f + 0.035f * soft + 0.085f * bulge[(upper ? 0 : w) + x] * Step(8f, 1.5f, depth);
                var i = (cy * cw + cx) * 3;
                coarse[i] = c.B * tone;
                coarse[i + 1] = c.G * tone;
                coarse[i + 2] = c.R * tone;
            }
        }
        var gum = new float[w * h * 3];
        Enlarge(coarse, cw, gum, w, h);

        // Gingiva over the necks of the teeth, shading into darker mucosa towards the lips.
        var light = 0.5f + (Hash(seed + 3) - 0.5f) * 0.1f;
        var fallX = new float[w];
        var edgeX = new float[w];
        for (var x = 0; x < w; x++)
        {
            var xn = x / (float)w;
            fallX[x] = 1.5f * Sq(xn - light);
            edgeX[x] = 0.35f + 0.65f * Step(0f, 0.16f, Math.Min(xn, 1f - xn));
        }
        var under = 1.3f * mm;
        for (var y = 0; y < h; y++)
        {
            var o = y * w * 3;
            var fallY = 1f - 0.5f * Sq(y / (float)h - 0.5f);
            for (var x = 0; x < w; x++)
            {
                var du = marginU[x] - y;
                var dl = y - marginL[x];
                var d = du > dl ? du : dl;
                var i = o + x * 3;
                float b = buf[i], gr = buf[i + 1], r = buf[i + 2];
                if (d > -under)
                {
                    var cover = d / 1.6f + 0.5f;
                    if (cover < 1f)
                    {
                        // The tooth falls into shadow just under the gum margin.
                        var sh = 0.8f + 0.2f * (d < 0f ? -d / under : 0f);
                        b *= sh;
                        gr *= sh;
                        r *= sh;
                    }
                    if (cover > 0f)
                    {
                        if (cover > 1f) cover = 1f;
                        // The rolled edge of the margin is a little lighter than the gum behind it.
                        var roll = 1f + 0.07f * Bell(Sq((d / mm - 0.7f) / 0.55f));
                        b += (gum[i] * roll - b) * cover;
                        gr += (gum[i + 1] * roll - gr) * cover;
                        r += (gum[i + 2] * roll - r) * cover;
                    }
                }
                // The flash lights the middle; the cheeks fall away into shadow.
                var fall = fallY - fallX[x];
                if (fall < 0.05f) fall = 0.05f;
                fall *= edgeX[x];
                buf[i] = b * fall;
                buf[i + 1] = gr * fall;
                buf[i + 2] = r * fall;
            }
        }
        return Print(buf, w, h, seed);
    }

    /// <summary>Fills the gaps in a gum line and draws it in to <paramref name="close"/> beyond the last tooth on each side.</summary>
    private static void Extend(float[] a, bool[] has, float close, float run)
    {
        var first = Array.IndexOf(has, true);
        if (first < 0)
        {
            Array.Fill(a, close);
            return;
        }
        var last = Array.LastIndexOf(has, true);
        for (var i = first + 1; i < last; i++)
            if (!has[i]) a[i] = a[i - 1];
        for (var i = 0; i < first; i++) a[i] = Lerp(a[first], close, Step(0f, run, first - i));
        for (var i = last + 1; i < a.Length; i++) a[i] = Lerp(a[last], close, Step(0f, run, i - last));
    }

    /// <summary>One crown seen from the front, with its restorations as they would photograph.</summary>
    private static void FrontTooth(float[] buf, int w, int h, Geom g, ToothState st, FrontPlace p, Rgb enamel, int pseed)
    {
        float tw = g.W, ch = g.Ch;
        var x0 = Math.Max(0, (int)MathF.Floor(p.Cx - (tw * 0.5f + 0.6f) * p.Sx));
        var x1 = Math.Min(w - 1, (int)MathF.Ceiling(p.Cx + (tw * 0.5f + 0.6f) * p.Sx));
        var ya = p.EdgeY - p.Dir * 2.4f * p.Sy;
        var yb = p.EdgeY + p.Dir * (ch + 5f) * p.Sy;
        var y0 = Math.Max(0, (int)MathF.Floor(Math.Min(ya, yb)));
        var y1 = Math.Min(h - 1, (int)MathF.Ceiling(Math.Max(ya, yb)));
        if (x1 < x0 || y1 < y0) return;
        var invAa = Math.Min(p.Sx, p.Sy) / 1.4f;
        var tilt = (Hash(pseed + 2) - 0.5f) * 0.07f;

        var prosthetic = st.Crown || st.Implant;
        var body = enamel;
        if (g.Kind == ToothKind.Canine) body = new Rgb(body.R * 0.985f, body.G * 0.965f, body.B * 0.93f);
        if (!g.Upper) body = body.Scale(0.975f);
        body = body.Scale(0.98f + 0.04f * Hash(pseed + 6));
        if (st.RootCanal && !prosthetic) body = new Rgb(body.R * 0.9f, body.G * 0.87f, body.B * 0.84f);
        if (prosthetic) body = Rgb.Mix(body, Porcelain, 0.7f);
        if (st.Veneer) body = Rgb.Mix(body, new Rgb(0.975f, 0.96f, 0.92f), 0.85f);
        var neck = new Rgb(body.R * 0.955f, body.G * 0.9f, body.B * 0.8f);
        var edgeTint = new Rgb(body.R * 0.93f, body.G * 0.95f, body.B * 0.99f);
        var uniform = prosthetic || st.Veneer;

        var sM = st.Surface[0];
        var sD = st.Surface[1];
        var sO = st.Surface[2];
        var sB = st.Surface[3];
        var marked = !prosthetic && (sM ?? sD ?? sO ?? sB) is not null;
        var lit = p.Flip * (p.Cx < w * 0.5f ? 0.28f : -0.28f) * p.Flip;

        for (var y = y0; y <= y1; y++)
        {
            var ly = (y + 0.5f - p.EdgeY) * p.Dir / p.Sy;
            if (ly < -2.4f) continue;
            var t = ly / ch;
            var hw = t <= 1f ? g.CrownHalf(Sat(t)) : g.Wc * 0.5f * (1f - 0.04f * (ly - ch));
            var off = tilt * (ly - ch * 0.5f);
            var o = y * w * 3;
            for (var x = x0; x <= x1; x++)
            {
                var lx = (x + 0.5f - p.Cx) / p.Sx * p.Flip - off;
                var alx = lx < 0f ? -lx : lx;
                var d1 = hw - alx;
                var d2 = ly - g.Top(lx);
                var d = d1 < d2 ? d1 : d2;
                var cover = d * invAa + 0.5f;
                if (cover <= 0f)
                {
                    // An upper tooth throws a soft shadow on whatever lies just behind its biting edge.
                    if (p.Dir < 0 && d1 > 0f && d2 > -1.8f)
                    {
                        var sh = 1f - 0.4f * (1f + d2 / 1.8f) * Sat(d1 * invAa);
                        var si = o + x * 3;
                        buf[si] *= sh;
                        buf[si + 1] *= sh;
                        buf[si + 2] *= sh;
                    }
                    continue;
                }
                if (cover > 1f) cover = 1f;

                var rel = lx / hw;
                // Colour runs from a translucent biting edge through the body shade to a warmer neck.
                var c = Rgb.Mix(body, neck, Step(0.55f, 1.05f, t));
                if (!uniform) c = Rgb.Mix(c, edgeTint, Step(0.26f, 0.02f, t) * 0.8f);
                var round = MathF.Sqrt(Math.Max(0f, 1f - rel * rel));
                var tone = 0.8f + 0.2f * round;
                tone *= 1f - 0.22f * Sat((MathF.Abs(rel) - 0.82f) / 0.18f);
                // The gloss of a wet surface: a soft band of light and one sharper glint.
                var band = Bell(Sq((rel - lit) / 0.2f)) * Step(0.1f, 0.3f, t) * Step(0.95f, 0.6f, t);
                var glint = Bell(Sq((rel - lit * 1.1f) / 0.09f) + Sq((t - 0.5f) / 0.13f));
                var shine = (0.07f * band + 0.16f * glint) * (st.Veneer ? 1.4f : 1f);

                if (prosthetic && ly > ch - 1.1f) c = Rgb.Mix(c, new Rgb(0.55f, 0.5f, 0.48f), 0.45f * Sat((ly - ch + 1.1f) * 2f));
                if (marked) c = Mark(c, g, lx, ly, d2, hw, sM, sD, sO, sB, enamel);
                if (st.Fracture)
                {
                    var line = MathF.Abs(lx - (-0.2f * tw + t * 0.42f * tw + 0.25f * MathF.Sin(ly * 2.3f)));
                    c = Rgb.Mix(c, new Rgb(0.4f, 0.3f, 0.24f), 0.6f * Sat(1f - line * 5f) * Step(0.92f, 0.8f, t));
                }

                // Teeth further back stand in the shadow of the cheek.
                var dim = p.Dim;
                var back = 1f - dim;
                Put(buf, o + x * 3, new Rgb(
                    Math.Min(1f, (c.R * tone + shine) * dim + 0.13f * back),
                    Math.Min(1f, (c.G * tone + shine) * dim + 0.05f * back),
                    Math.Min(1f, (c.B * tone + shine) * dim + 0.05f * back)), cover);
            }
        }
    }

    /// <summary>Restorations and findings on the visible face of a front tooth.</summary>
    private static Rgb Mark(Rgb c, Geom g, float lx, float ly, float below, float hw,
        Condition? mesial, Condition? distal, Condition? incisal, Condition? labial, Rgb enamel)
    {
        var tw = g.W;
        var ch = g.Ch;
        if (incisal is { } ci)
            c = Tint(c, ci, Sat((1f - Quart(lx / (0.34f * tw)) - Quart(below / 1.9f)) * 4f), enamel);
        for (var side = 0; side < 2; side++)
        {
            if ((side == 0 ? mesial : distal) is not { } cs) continue;
            var inward = side == 0 ? lx + hw : hw - lx;
            c = Tint(c, cs, Sat((1f - Sq(inward / (0.33f * tw)) - Sq((ly - 0.45f * ch) / (0.27f * ch))) * 3f), enamel);
        }
        if (labial is { } cl)
            c = Tint(c, cl, Sat((1f - Sq(lx / (0.3f * tw)) - Sq((ly - 0.74f * ch) / (0.15f * ch))) * 3f), enamel);
        return c;
    }

    private static Rgb Tint(Rgb c, Condition material, float mask, Rgb enamel)
    {
        if (mask <= 0f) return c;
        return material switch
        {
            Condition.Amalgam => Rgb.Mix(c, AmalgamGrey, mask * 0.82f),
            Condition.Caries => Rgb.Mix(c, CariesBrown, mask * mask * 0.75f),
            // Composite is matched to the tooth: a touch more opaque and a shade cooler, with a faint outline.
            Condition.Composite => Rgb.Mix(c, new Rgb(enamel.R * 0.97f, enamel.G * 0.955f, enamel.B * 0.955f), mask * 0.75f)
                .Scale(1f - 0.07f * mask * (1f - mask) * 4f),
            Condition.Sealant => Rgb.Mix(c, new Rgb(0.98f, 0.97f, 0.95f), mask * 0.35f),
            _ => c
        };
    }

    // ───────────────────────────── Mirror views of the arches ─────────────────────────────

    private static byte[] Occlusal(int w, int h, ToothState[] teeth, ImageAsset image)
    {
        var buf = new float[w * h * 3];
        var kind = image.Kind;
        var upper = kind == ImageKind.IntraoralUpper;
        var seed = image.Seed;
        var pid = image.PatientId;
        var enamel = EnamelShade(pid);
        var row = upper ? Teeth.Upper : Teeth.Lower;

        // Recover the mapping from arch millimetres to pixels from the shared layout.
        var arch = ArchLayout.Arch(upper);
        var first = ImageLayout.OcclusalPlacement(kind, row[0]);
        var scale = (float)first.UnitsPerMm * h;
        var originX = (float)(first.Centre.X * h) - (float)arch[row[0]].Centre.X * scale;
        var originY = (float)(first.Centre.Y * h) - (float)arch[row[0]].Centre.Y * scale;
        var a = upper ? 26.5f : 24.5f;
        var b = upper ? 37f : 33.5f;
        var flare = MathF.Tan(5f * MathF.PI / 180f);
        var palate = new Rgb(0.87f, 0.56f, 0.53f);
        var tongue = new Rgb(0.8f, 0.42f, 0.43f);
        var floor = new Rgb(0.42f, 0.16f, 0.17f);
        var cheek = new Rgb(0.5f, 0.2f, 0.2f);

        var cw = w / Coarse + 2;
        var chh = h / Coarse + 2;
        var coarse = new float[cw * chh * 3];
        for (var cy = 0; cy < chh; cy++)
        {
            var y = cy * Coarse;
            var ay = (y - originY) / scale;
            var yy = upper ? ay : -ay;      // front teeth at negative yy, molars at positive yy
            var back = Step(26f, 44f, yy);
            for (var cx = 0; cx < cw; cx++)
            {
                var x = cx * Coarse;
                var ax = (x - originX) / scale;
                // Distance from the line of the arch, in millimetres: negative inside, positive towards the cheeks.
                float dist;
                if (yy <= 0f) dist = (MathF.Sqrt(Sq(ax / a) + Sq(yy / b)) - 1f) * (a + (b - a) * Sq(yy / b) * 0.6f);
                else dist = MathF.Abs(ax) - (a + yy * flare);
                var mottle = Sample(Soft, x * 0.09f + seed % 71, y * 0.09f + seed % 37);

                Rgb c;
                float inner;
                if (upper)
                {
                    // The vault of the palate: lighter along the middle, ridged behind the front teeth, darkening to the throat.
                    var vault = 0.9f + 0.1f * Sat(-dist / 18f) + 0.03f * mottle;
                    var rugae = MathF.Sin(yy * 1.5f + 1.4f * MathF.Sin(ax * 0.42f) + 2f) * Step(-b + 4f, -b + 9f, yy) * Step(-b + 25f, -b + 15f, yy)
                                * Step(13f, 7f, MathF.Abs(ax)) * Step(0.4f, 2f, MathF.Abs(ax));
                    var raphe = Bell(Sq(ax / 0.8f)) * Step(-b + 8f, -b + 14f, yy);
                    c = palate.Scale(vault * (1f + 0.06f * rugae + 0.05f * raphe));
                    c = Rgb.Mix(c, new Rgb(0.33f, 0.1f, 0.11f), back * 0.9f);
                    inner = Step(-15f, -4f, dist);
                }
                else
                {
                    // The tongue fills the arch; a darker floor of the mouth shows around it.
                    var tip = MathF.Sqrt(Sq(ax / (a - 9f)) + Sq(Math.Min(0f, yy + 2f) / (b - 13f)));
                    var body = yy <= -2f ? tip : MathF.Abs(ax) / (a - 9f + 0.06f * yy);
                    var on = Step(1.06f, 0.9f, body);
                    var groove = Bell(Sq(ax / 1f)) * Step(-b + 16f, -b + 24f, yy);
                    var dome = 0.82f + 0.2f * MathF.Sqrt(Math.Max(0f, 1f - body * body));
                    c = Rgb.Mix(floor.Scale(0.8f + 0.2f * mottle), tongue.Scale(dome * (1f + 0.05f * mottle - 0.12f * groove)), on);
                    c = Rgb.Mix(c, new Rgb(0.25f, 0.08f, 0.09f), back * 0.85f);
                    inner = Step(-8f, -4.5f, dist);
                }

                // Gingiva along both sides of the teeth, then mucosa, then the cheeks and lips in shadow.
                c = Rgb.Mix(c, Rgb.Mix(Gingiva, Mucosa, Step(7.5f, 10.5f, dist)).Scale(1f + 0.035f * mottle), inner);
                c = Rgb.Mix(c, cheek.Scale(0.9f + 0.15f * mottle), Step(10f, 15f, dist));
                c = Rgb.Mix(c, cheek.Scale(0.35f), Step(14f, 24f, dist));
                if (yy > 0f) c = Rgb.Mix(c, c.Scale(0.45f), back * Sat((dist + 12f) / 6f));

                var i = (cy * cw + cx) * 3;
                coarse[i] = c.B;
                coarse[i + 1] = c.G;
                coarse[i + 2] = c.R;
            }
        }
        Enlarge(coarse, cw, buf, w, h);

        foreach (var fdi in row)
        {
            var st = teeth[fdi];
            if (st.Missing && !st.Implant) continue;
            var p = ImageLayout.OcclusalPlacement(kind, fdi);
            OcclusalTooth(buf, w, h, GeomOf(fdi), st, new Point(p.Centre.X * h, p.Centre.Y * h), p.Distal, p.Buccal, scale, enamel, pid * 7919 + fdi * 131);
        }

        // Ring flash: bright in the middle, falling away to the corners.
        var fallX = new float[w];
        for (var x = 0; x < w; x++) fallX[x] = 1.25f * Sq((x / (float)w - 0.5f) * 1.15f);
        for (var y = 0; y < h; y++)
        {
            var o = y * w * 3;
            var fy = 1.04f - 1.25f * Sq((y / (float)h - 0.5f) * 1.15f);
            for (var x = 0; x < w; x++)
            {
                var f = fy - fallX[x];
                if (f < 0.08f) f = 0.08f;
                buf[o++] *= f;
                buf[o++] *= f;
                buf[o++] *= f;
            }
        }
        return Print(buf, w, h, seed);
    }

    /// <summary>One crown seen from above (the biting surface), in the tooth's own frame: x distal, y buccal.</summary>
    private static void OcclusalTooth(float[] buf, int w, int h, Geom g, ToothState st, Point centre, Vector distal, Vector buccal,
        float scale, Rgb enamel, int pseed)
    {
        var ha = g.W * 0.5f;
        var hb = g.Depth * 0.5f;
        var reach = Math.Max(ha, hb) + 1f;
        var x0 = Math.Max(0, (int)MathF.Floor((float)centre.X - reach * scale));
        var x1 = Math.Min(w - 1, (int)MathF.Ceiling((float)centre.X + reach * scale));
        var y0 = Math.Max(0, (int)MathF.Floor((float)centre.Y - reach * scale));
        var y1 = Math.Min(h - 1, (int)MathF.Ceiling((float)centre.Y + reach * scale));
        if (x1 < x0 || y1 < y0) return;
        float dxx = (float)distal.X, dxy = (float)distal.Y, bxx = (float)buccal.X, bxy = (float)buccal.Y;

        var n = g.Kind switch
        {
            ToothKind.CentralIncisor or ToothKind.LateralIncisor => 2.7f,
            ToothKind.Canine => 2.2f,
            ToothKind.FirstPremolar or ToothKind.SecondPremolar => 2.5f,
            ToothKind.ThirdMolar => 2.8f,
            _ => g.Upper ? 3.3f : 3.6f
        };
        var squeeze = g.Kind switch
        {
            ToothKind.CentralIncisor or ToothKind.LateralIncisor => 0.44f,
            ToothKind.Canine => 0.3f,
            ToothKind.FirstPremolar or ToothKind.SecondPremolar => g.Upper ? 0.12f : 0.2f,
            _ => 0f
        };
        var invAa = scale / 1.4f;
        var power = PowerTable(n);
        var root = RootTable(n);
        var least = Math.Min(ha, hb);

        var prosthetic = st.Crown || st.Implant;
        var golden = prosthetic && g.Molar && Hash(pseed + 12) < 0.45f;
        var body = enamel.Scale(0.98f + 0.04f * Hash(pseed + 6));
        if (g.Kind == ToothKind.Canine) body = new Rgb(body.R * 0.985f, body.G * 0.965f, body.B * 0.93f);
        if (st.RootCanal && !prosthetic) body = new Rgb(body.R * 0.92f, body.G * 0.89f, body.B * 0.86f);
        if (prosthetic) body = golden ? Gold : Rgb.Mix(body, Porcelain, 0.75f);
        var stain = golden ? new Rgb(0.5f, 0.36f, 0.14f) : new Rgb(0.5f, 0.36f, 0.24f);

        var sM = st.Surface[0];
        var sD = st.Surface[1];
        var sO = st.Surface[2];
        var sB = st.Surface[3];
        var sL = st.Surface[4];
        var marked = !prosthetic && (sM ?? sD ?? sO ?? sB ?? sL) is not null;
        var sealed_ = !prosthetic && sO == Condition.Sealant;
        var access = st.RootCanal || st.Implant;
        // No two fissures run quite the same way.
        var wobble = (Hash(pseed + 9) - 0.5f) * 0.3f;

        for (var y = y0; y <= y1; y++)
        {
            var o = y * w * 3;
            for (var x = x0; x <= x1; x++)
            {
                var px = (x + 0.5f - (float)centre.X) / scale;
                var py = (y + 0.5f - (float)centre.Y) / scale;
                var lx = px * dxx + py * dxy;
                var ly = px * bxx + py * bxy;
                // Front teeth narrow towards the tongue.
                var lingual = ly < 0f ? -ly / hb : 0f;
                var sx = squeeze > 0f ? lx / (1f - squeeze * Math.Min(1f, lingual * (0.6f + 0.4f * lingual))) : lx;
                var u = MathF.Abs(sx) / ha;
                var v = MathF.Abs(ly) / hb;
                if (u > 1.15f || v > 1.15f) continue;
                var sum = power[(int)(u * TableScale)] + power[(int)(v * TableScale)];
                if (sum >= 1.5f) continue;
                var f = root[(int)(sum * TableScale)];
                var d = (1f - f) * least;
                var cover = d * invAa + 0.5f;
                if (cover <= 0f) continue;
                if (cover > 1f) cover = 1f;

                // The crown rounds over towards its outline; cusps catch the light, fissures hold the shadow.
                var tone = 0.8f + 0.2f * MathF.Sqrt(Math.Max(0f, 1f - Sq(Sq(f))));
                float groove = 0f, shine = 0f;
                if (g.Molar)
                {
                    var along = Bell(Sq((ly + wobble * lx * (1f - 0.12f * lx * lx)) / 0.42f)) * Step(0.82f, 0.6f, u);
                    var across = Bell(Sq((lx + 0.16f * ly) / 0.42f)) * Step(0.78f, 0.5f, v);
                    var across2 = g.Upper ? 0f : Bell(Sq((lx - 0.42f * ha) / 0.38f)) * Step(0.7f, 0.35f, v) * Step(-0.05f, 0.2f, ly / hb) * 0.6f;
                    groove = Math.Max(along, Math.Max(across, across2));
                    var cu = MathF.Abs(MathF.Abs(lx) - 0.5f * ha) / (0.36f * ha);
                    var cv = MathF.Abs(MathF.Abs(ly) - 0.5f * hb) / (0.36f * hb);
                    tone += 0.07f * Sat(1f - cu * cu - cv * cv);
                    shine = 0.13f * Bell(Sq((MathF.Abs(lx) - 0.46f * ha) / 0.75f) + Sq((MathF.Abs(ly) - 0.44f * hb) / 0.75f));
                }
                else if (g.Premolar)
                {
                    groove = Bell(Sq((ly + wobble * lx) / 0.4f)) * Step(0.72f, 0.45f, u);
                    var cv = MathF.Abs(MathF.Abs(ly) - 0.52f * hb) / (0.4f * hb);
                    tone += 0.07f * Sat(1f - Sq(lx / (0.7f * ha)) - cv * cv);
                    shine = 0.12f * Bell(Sq(lx / 0.9f) + Sq((MathF.Abs(ly) - 0.5f * hb) / 0.7f));
                }
                else
                {
                    // Front teeth from above: the biting edge towards the lip, a shallow hollow behind it.
                    var edge = Bell(Sq((ly - 0.42f * hb) / (0.24f * hb)));
                    var hollow = Bell(Sq(lx / (0.55f * ha)) + Sq((ly + 0.2f * hb) / (0.42f * hb)));
                    tone += 0.08f * edge - 0.1f * hollow;
                    shine = 0.1f * Bell(Sq(lx / (0.5f * ha)) + Sq((ly - 0.45f * hb) / (0.13f * hb)));
                    if (g.Kind == ToothKind.Canine) shine += 0.08f * Bell(Sq(lx / 0.8f) + Sq((ly - 0.2f * hb) / 0.8f));
                }

                var c = body;
                if (golden) shine *= 2.4f;
                if (sealed_) c = Rgb.Mix(c, new Rgb(0.985f, 0.98f, 0.965f), groove * 0.9f);
                else c = Rgb.Mix(c, stain, groove * (prosthetic ? 0.3f : 0.5f));

                if (marked)
                {
                    // The five surfaces as they lie on the crown: a middle, and four margins.
                    if (sO is { } co && co != Condition.Sealant)
                        c = Patch(c, co, Sat((1f - Math.Max(Sq(u / 0.56f) + Sq(v / 0.3f), Sq(u / 0.3f) + Sq(v / 0.5f)) * 0.8f) * 3f), enamel, ref shine, ref tone);
                    if (sM is { } cm && cm != Condition.Sealant)
                        c = Patch(c, cm, Sat((1f - Sq((sx + ha) / (0.62f * ha)) - Sq(ly / (0.42f * hb))) * 3.5f), enamel, ref shine, ref tone);
                    if (sD is { } cd && cd != Condition.Sealant)
                        c = Patch(c, cd, Sat((1f - Sq((ha - sx) / (0.62f * ha)) - Sq(ly / (0.42f * hb))) * 3.5f), enamel, ref shine, ref tone);
                    if (sB is { } cb && cb != Condition.Sealant)
                        c = Patch(c, cb, Sat((1f - Sq(sx / (0.38f * ha)) - Sq((hb - ly) / (0.42f * hb))) * 3.5f), enamel, ref shine, ref tone);
                    if (sL is { } cl && cl != Condition.Sealant)
                        c = Patch(c, cl, Sat((1f - Sq(sx / (0.38f * ha)) - Sq((hb + ly) / (0.42f * hb))) * 3.5f), enamel, ref shine, ref tone);
                }
                if (access)
                {
                    // The filled access cavity of a root filling, or the plugged screw channel of an implant crown.
                    var ay = g.Anterior ? -0.25f * hb : 0f;
                    var plug = Sat((1f - (Sq(lx) + Sq(ly - ay)) / Sq(st.Implant ? 1.15f : 1.6f)) * 4f);
                    c = Rgb.Mix(c, new Rgb(0.9f, 0.88f, 0.84f), plug * 0.85f).Scale(1f - 0.1f * plug * (1f - plug) * 4f);
                }
                if (st.Veneer && ly > 0.55f * hb) c = Rgb.Mix(c, new Rgb(0.975f, 0.96f, 0.92f), 0.7f);
                if (st.Fracture)
                {
                    var line = MathF.Abs(ly - wobble * 0.8f * lx * (1f - 0.1f * lx * lx) - 0.6f);
                    c = Rgb.Mix(c, new Rgb(0.35f, 0.25f, 0.2f), 0.6f * Sat(1f - line * 5f));
                }

                // A soft shadow where neighbouring crowns meet.
                tone *= 1f - 0.24f * Sat((f - 0.88f) / 0.12f);
                Put(buf, o + x * 3, new Rgb(Math.Min(1f, c.R * tone + shine), Math.Min(1f, c.G * tone + shine), Math.Min(1f, c.B * tone + shine)), cover);
            }
        }
    }

    private const float TableScale = 800f;
    private static readonly Dictionary<float, float[]> PowerTables = new();
    private static readonly Dictionary<float, float[]> RootTables = new();

    /// <summary>t to the power n for t in 0..1.2, so that crown outlines need no Pow per pixel.</summary>
    private static float[] PowerTable(float n)
    {
        if (PowerTables.TryGetValue(n, out var t)) return t;
        t = new float[(int)(1.2f * TableScale) + 2];
        for (var i = 0; i < t.Length; i++) t[i] = MathF.Pow((i + 0.5f) / TableScale, n);
        return PowerTables[n] = t;
    }

    /// <summary>The n-th root of s for s in 0..1.5.</summary>
    private static float[] RootTable(float n)
    {
        if (RootTables.TryGetValue(n, out var t)) return t;
        t = new float[(int)(1.5f * TableScale) + 2];
        for (var i = 0; i < t.Length; i++) t[i] = MathF.Pow((i + 0.5f) / TableScale, 1f / n);
        return RootTables[n] = t;
    }

    private static Rgb Patch(Rgb c, Condition material, float mask, Rgb enamel, ref float shine, ref float tone)
    {
        if (mask <= 0f) return c;
        switch (material)
        {
            case Condition.Amalgam:
                shine *= 1f - 0.5f * mask;
                tone += 0.05f * mask;
                // Tarnished at the margin, brighter where it is polished by chewing.
                return Rgb.Mix(c, AmalgamGrey.Scale(0.8f + 0.35f * mask), Sat(mask * 1.6f));
            case Condition.Caries:
                return Rgb.Mix(c, CariesBrown.Scale(0.75f), mask * mask * 0.85f);
            case Condition.Composite:
                shine *= 1f - 0.4f * mask;
                return Rgb.Mix(c, new Rgb(enamel.R * 0.985f, enamel.G * 0.97f, enamel.B * 0.965f), Sat(mask * 1.4f) * 0.85f)
                    .Scale(1f - 0.08f * mask * (1f - mask) * 4f);
            default:
                return c;
        }
    }
}
