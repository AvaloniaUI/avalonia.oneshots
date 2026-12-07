using System;

namespace Taktwerk.Sim;

/// <summary>Small hill shaded top views of a workpiece, used for timeline and project thumbnails.</summary>
public static class Preview
{
    public static byte[] Render(HeightField f, MaterialLook look, double floor, int w, int h)
    {
        double sx = (f.Nx - 1) * f.Cell, sy = (f.Ny - 1) * f.Cell;
        return Render(w, h, sx, sy, look, floor,
            (x, y) => f.Sample(x, y),
            (x, y) =>
            {
                int i = (int)Math.Round((x - f.X0) / f.Cell), j = (int)Math.Round((y - f.Y0) / f.Cell);
                return i >= 0 && j >= 0 && i < f.Nx && j < f.Ny && f.Tag[j * f.Nx + i] != 0;
            });
    }

    public static byte[] RenderTarget(ProjectDef p, int w, int h) =>
        Render(w, h, p.SizeX, p.SizeY, p.Look, p.Floor, p.Target, (_, _) => true);

    private static byte[] Render(int w, int h, double sx, double sy, MaterialLook look, double floor,
        Func<double, double, double> height, Func<double, double, bool> cut)
    {
        var px = new byte[w * h * 4];
        double scale = Math.Max(sx / (w - 4), sy / (h - 4));
        double range = Math.Max(1, -floor);
        for (int v = 0; v < h; v++)
        {
            double y = (h / 2.0 - v - 0.5) * scale;
            for (int u = 0; u < w; u++)
            {
                double x = (u + 0.5 - w / 2.0) * scale;
                if (Math.Abs(x) > sx / 2 || Math.Abs(y) > sy / 2) continue;
                double z = height(x, y);
                double zx = height(x + scale, y) - height(x - scale, y);
                double zy = height(x, y + scale) - height(x, y - scale);
                double nx = -zx, ny = -zy, nz = 2 * scale;
                double nl = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                double diff = Math.Max(0, (-0.45 * nx + 0.5 * ny + 0.74 * nz) / nl);
                double depth = Math.Clamp((z - floor) / range, 0, 1);
                double lum = 0.3 + 0.75 * diff;
                double r, g, b;
                int a = 255;
                if (z <= floor + 0.3)
                {
                    r = g = b = 34;
                    lum = 0.7 + 0.5 * diff;
                    a = 190;
                }
                else if (cut(x, y))
                {
                    lum *= 0.62 + 0.38 * depth;
                    r = look.CutR;
                    g = look.CutG;
                    b = look.CutB;
                }
                else
                {
                    r = look.RawR;
                    g = look.RawG;
                    b = look.RawB;
                }

                int o = (v * w + u) * 4;
                double k = lum * a / 255.0;
                px[o] = (byte)Math.Clamp(b * k, 0, 255);
                px[o + 1] = (byte)Math.Clamp(g * k, 0, 255);
                px[o + 2] = (byte)Math.Clamp(r * k, 0, 255);
                px[o + 3] = (byte)a;
            }
        }

        return px;
    }
}
