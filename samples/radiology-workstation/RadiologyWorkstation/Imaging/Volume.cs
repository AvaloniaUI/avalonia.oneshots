using System;

namespace RadiologyWorkstation.Imaging;

public enum Orientation
{
    Axial,
    Coronal,
    Sagittal,
    Scout,
}

public readonly record struct PlaneInfo(int Width, int Height, double SpacingU, double SpacingV);

public readonly record struct RoiStats(double Mean, double StdDev, int Min, int Max, int Count);

/// <summary>
/// A CT volume in Hounsfield units. Voxel (x, y, z): x runs patient right to left,
/// y anterior to posterior, z superior to inferior.
/// </summary>
public sealed class Volume
{
    public const int HuOffset = 1024;
    public const int LutSize = 4096;

    public readonly int Nx, Ny, Nz;
    public readonly double Sx, Sy, Sz;
    public readonly short[] Data;
    public short[] Scout = Array.Empty<short>();

    public Volume(int nx, int ny, int nz, double sx, double sy, double sz)
    {
        Nx = nx; Ny = ny; Nz = nz;
        Sx = sx; Sy = sy; Sz = sz;
        Data = new short[nx * ny * nz];
    }

    public int SliceCount(Orientation o) => o switch
    {
        Orientation.Axial => Nz,
        Orientation.Coronal => Ny,
        Orientation.Sagittal => Nx,
        _ => 1,
    };

    public PlaneInfo Plane(Orientation o) => o switch
    {
        Orientation.Axial => new PlaneInfo(Nx, Ny, Sx, Sy),
        Orientation.Sagittal => new PlaneInfo(Ny, Nz, Sy, Sz),
        _ => new PlaneInfo(Nx, Nz, Sx, Sz),
    };

    /// <summary>Spacing between consecutive slices of an orientation, in mm.</summary>
    public double SliceSpacing(Orientation o) => o switch
    {
        Orientation.Axial => Sz,
        Orientation.Coronal => Sy,
        Orientation.Sagittal => Sx,
        _ => 0,
    };

    public int Sample(Orientation o, int slice, int u, int v)
    {
        var p = Plane(o);
        if (u < 0 || v < 0 || u >= p.Width || v >= p.Height) return -1000;
        switch (o)
        {
            case Orientation.Axial: return Data[(slice * Ny + v) * Nx + u];
            case Orientation.Coronal: return Data[(v * Ny + slice) * Nx + u];
            case Orientation.Sagittal: return Data[(v * Ny + u) * Nx + slice];
            default: return Scout.Length == 0 ? -1000 : Scout[v * Nx + u];
        }
    }

    /// <summary>Writes one slice into a 32-bit pixel buffer through a window/level lookup table.</summary>
    public unsafe void FillSlice(Orientation o, int slice, uint* dst, int rowBytes, uint[] lut)
    {
        fixed (short* d = Data)
        fixed (uint* l = lut)
        {
            switch (o)
            {
                case Orientation.Axial:
                {
                    short* src = d + slice * Nx * Ny;
                    for (int y = 0; y < Ny; y++)
                    {
                        uint* row = (uint*)((byte*)dst + y * rowBytes);
                        short* s = src + y * Nx;
                        for (int x = 0; x < Nx; x++)
                        {
                            int v = s[x] + HuOffset;
                            if ((uint)v >= LutSize) v = v < 0 ? 0 : LutSize - 1;
                            row[x] = l[v];
                        }
                    }
                    break;
                }
                case Orientation.Coronal:
                {
                    for (int z = 0; z < Nz; z++)
                    {
                        uint* row = (uint*)((byte*)dst + z * rowBytes);
                        short* s = d + (z * Ny + slice) * Nx;
                        for (int x = 0; x < Nx; x++)
                        {
                            int v = s[x] + HuOffset;
                            if ((uint)v >= LutSize) v = v < 0 ? 0 : LutSize - 1;
                            row[x] = l[v];
                        }
                    }
                    break;
                }
                case Orientation.Sagittal:
                {
                    for (int z = 0; z < Nz; z++)
                    {
                        uint* row = (uint*)((byte*)dst + z * rowBytes);
                        short* s = d + z * Ny * Nx + slice;
                        for (int y = 0; y < Ny; y++)
                        {
                            int v = s[y * Nx] + HuOffset;
                            if ((uint)v >= LutSize) v = v < 0 ? 0 : LutSize - 1;
                            row[y] = l[v];
                        }
                    }
                    break;
                }
                default:
                {
                    if (Scout.Length == 0) return;
                    fixed (short* sc = Scout)
                    {
                        for (int z = 0; z < Nz; z++)
                        {
                            uint* row = (uint*)((byte*)dst + z * rowBytes);
                            short* s = sc + z * Nx;
                            for (int x = 0; x < Nx; x++)
                            {
                                int v = s[x] + HuOffset;
                                if ((uint)v >= LutSize) v = v < 0 ? 0 : LutSize - 1;
                                row[x] = l[v];
                            }
                        }
                    }
                    break;
                }
            }
        }
    }

    /// <summary>Renders a square, aspect-correct thumbnail of a slice.</summary>
    public unsafe void FillThumbnail(Orientation o, int slice, uint* dst, int rowBytes, int size, uint[] lut)
    {
        var p = Plane(o);
        double physW = p.Width * p.SpacingU, physH = p.Height * p.SpacingV;
        double mmPerPx = Math.Max(physW, physH) / size;
        double offU = (size * mmPerPx - physW) / 2, offV = (size * mmPerPx - physH) / 2;
        for (int py = 0; py < size; py++)
        {
            uint* row = (uint*)((byte*)dst + py * rowBytes);
            double fv = ((py + 0.5) * mmPerPx - offV) / p.SpacingV - 0.5;
            int v0 = (int)Math.Floor(fv);
            double tv = fv - v0;
            for (int px = 0; px < size; px++)
            {
                double fu = ((px + 0.5) * mmPerPx - offU) / p.SpacingU - 0.5;
                int u0 = (int)Math.Floor(fu);
                if (u0 < -1 || v0 < -1 || u0 >= p.Width || v0 >= p.Height)
                {
                    row[px] = 0xFF000000u;
                    continue;
                }
                double tu = fu - u0;
                double a = Sample(o, slice, u0, v0), b = Sample(o, slice, u0 + 1, v0);
                double c = Sample(o, slice, u0, v0 + 1), e = Sample(o, slice, u0 + 1, v0 + 1);
                int hu = (int)(a + (b - a) * tu + ((c + (e - c) * tu) - (a + (b - a) * tu)) * tv) + HuOffset;
                if ((uint)hu >= LutSize) hu = hu < 0 ? 0 : LutSize - 1;
                row[px] = lut[hu];
            }
        }
    }

    public void SliceHistogram(Orientation o, int slice, int[] bins, int min, int binWidth)
    {
        Array.Clear(bins);
        var p = Plane(o);
        int n = bins.Length;
        for (int v = 0; v < p.Height; v++)
        {
            for (int u = 0; u < p.Width; u++)
            {
                int b = (Sample(o, slice, u, v) - min) / binWidth;
                if (b < 0) b = 0; else if (b >= n) b = n - 1;
                bins[b]++;
            }
        }
    }

    /// <summary>Statistics over the pixels inside an axis-aligned ellipse, in slice pixel coordinates.</summary>
    public RoiStats EllipseStats(Orientation o, int slice, double cu, double cv, double ru, double rv)
    {
        var p = Plane(o);
        if (ru < 0.5) ru = 0.5;
        if (rv < 0.5) rv = 0.5;
        int u0 = Math.Max(0, (int)Math.Floor(cu - ru)), u1 = Math.Min(p.Width - 1, (int)Math.Ceiling(cu + ru));
        int v0 = Math.Max(0, (int)Math.Floor(cv - rv)), v1 = Math.Min(p.Height - 1, (int)Math.Ceiling(cv + rv));
        double sum = 0, sum2 = 0;
        int n = 0, min = int.MaxValue, max = int.MinValue;
        for (int v = v0; v <= v1; v++)
        {
            double dv = (v + 0.5 - cv) / rv;
            for (int u = u0; u <= u1; u++)
            {
                double du = (u + 0.5 - cu) / ru;
                if (du * du + dv * dv > 1) continue;
                int hu = Sample(o, slice, u, v);
                sum += hu; sum2 += (double)hu * hu; n++;
                if (hu < min) min = hu;
                if (hu > max) max = hu;
            }
        }
        if (n == 0) return new RoiStats(0, 0, 0, 0, 0);
        double mean = sum / n;
        double var = Math.Max(0, sum2 / n - mean * mean);
        return new RoiStats(mean, Math.Sqrt(var), min, max, n);
    }

    /// <summary>Builds a window/level lookup table of opaque grey pixels.</summary>
    public static void BuildLut(uint[] lut, double width, double center, bool invert)
    {
        if (width < 1) width = 1;
        double lo = center - width / 2;
        for (int i = 0; i < LutSize; i++)
        {
            double t = (i - HuOffset - lo) / width;
            int g = t <= 0 ? 0 : t >= 1 ? 255 : (int)(t * 255 + 0.5);
            if (invert) g = 255 - g;
            lut[i] = 0xFF000000u | (uint)(g << 16) | (uint)(g << 8) | (uint)g;
        }
    }
}
