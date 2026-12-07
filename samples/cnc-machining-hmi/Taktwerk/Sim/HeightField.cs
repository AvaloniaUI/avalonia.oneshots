using System;

namespace Taktwerk.Sim;

/// <summary>
/// The workpiece as a grid of heights (work Z, 0 = stock top). Cutting lowers cells
/// under the tool to the tool profile, which is all a three axis simulation needs.
/// </summary>
public sealed class HeightField
{
    public readonly int Nx, Ny;
    public readonly double Cell, X0, Y0;
    public readonly float[] H;

    /// <summary>Operation kind + 1 of the last cut that touched the cell, 0 for raw stock.</summary>
    public readonly byte[] Tag;

    public double MinZ;

    public int Version;
    public int DirtyI0 = int.MaxValue, DirtyJ0 = int.MaxValue, DirtyI1 = -1, DirtyJ1 = -1;

    public HeightField(double sizeX, double sizeY, double cell, double minZ)
    {
        Cell = cell;
        Nx = (int)Math.Round(sizeX / cell) + 1;
        Ny = (int)Math.Round(sizeY / cell) + 1;
        X0 = -sizeX / 2;
        Y0 = -sizeY / 2;
        H = new float[Nx * Ny];
        Tag = new byte[Nx * Ny];
        MinZ = minZ;
    }

    public double XAt(int i) => X0 + i * Cell;
    public double YAt(int j) => Y0 + j * Cell;

    public void Reset()
    {
        Array.Clear(H);
        Array.Clear(Tag);
        MarkAllDirty();
    }

    public void Load(float[] h, byte[] tag)
    {
        Array.Copy(h, H, H.Length);
        Array.Copy(tag, Tag, Tag.Length);
        MarkAllDirty();
    }

    public void MarkAllDirty()
    {
        DirtyI0 = 0;
        DirtyJ0 = 0;
        DirtyI1 = Nx - 1;
        DirtyJ1 = Ny - 1;
        Version++;
    }

    public void ClearDirty()
    {
        DirtyI0 = int.MaxValue;
        DirtyJ0 = int.MaxValue;
        DirtyI1 = -1;
        DirtyJ1 = -1;
    }

    public bool HasDirty => DirtyI1 >= DirtyI0 && DirtyJ1 >= DirtyJ0;

    /// <summary>Height of the nearest cell, or the lowest level outside the stock.</summary>
    public double Sample(double x, double y)
    {
        int i = (int)Math.Round((x - X0) / Cell);
        int j = (int)Math.Round((y - Y0) / Cell);
        if (i < 0 || j < 0 || i >= Nx || j >= Ny) return MinZ;
        return H[j * Nx + i];
    }

    /// <summary>
    /// Lowers the cells under the tool at one position, never below the optional limit surface.
    /// With flatten the whole footprint is taken to the tip height, which lets a finishing pass
    /// settle exactly on the limit instead of leaving cell sized noise from the ball profile.
    /// Returns the removed volume in mm³.
    /// </summary>
    public double Stamp(ToolDef tool, double x, double y, double z, byte tag, float[]? limit = null, bool flatten = false)
    {
        double r = tool.Radius;
        int i0 = Math.Max(0, (int)Math.Ceiling((x - r - X0) / Cell));
        int i1 = Math.Min(Nx - 1, (int)Math.Floor((x + r - X0) / Cell));
        int j0 = Math.Max(0, (int)Math.Ceiling((y - r - Y0) / Cell));
        int j1 = Math.Min(Ny - 1, (int)Math.Floor((y + r - Y0) / Cell));
        if (i1 < i0 || j1 < j0) return 0;

        double r2 = r * r;
        bool flat = flatten || tool.Kind is ToolKind.FaceMill or ToolKind.Rougher or ToolKind.EndMill or ToolKind.Tap;
        double removed = 0;
        bool touched = false;
        for (int j = j0; j <= j1; j++)
        {
            double dy = Y0 + j * Cell - y;
            int row = j * Nx;
            for (int i = i0; i <= i1; i++)
            {
                double dx = X0 + i * Cell - x;
                double d2 = dx * dx + dy * dy;
                if (d2 > r2) continue;
                double zc = flat ? z : z + tool.Profile(Math.Sqrt(d2));
                if (zc < MinZ) zc = MinZ;
                if (limit != null && zc < limit[row + i]) zc = limit[row + i];
                float cur = H[row + i];
                if (zc < cur - 0.0005)
                {
                    removed += cur - zc;
                    H[row + i] = (float)zc;
                    Tag[row + i] = tag;
                    touched = true;
                }
            }
        }

        if (touched)
        {
            if (i0 < DirtyI0) DirtyI0 = i0;
            if (j0 < DirtyJ0) DirtyJ0 = j0;
            if (i1 > DirtyI1) DirtyI1 = i1;
            if (j1 > DirtyJ1) DirtyJ1 = j1;
            Version++;
        }

        return removed * Cell * Cell;
    }

    /// <summary>Stamps the tool along part of a straight move, from fraction f0 to f1.</summary>
    public double StampMove(ToolDef tool, Vec3 a, Vec3 b, double f0, double f1, byte tag, float[]? limit = null,
        bool flatten = false)
    {
        if (f1 <= f0) return 0;
        double len = Vec3.Dist(a, b) * (f1 - f0);
        double step = tool.Kind is ToolKind.Chamfer or ToolKind.SpotDrill ? 0.45 : Math.Clamp(tool.Radius * 0.35, 0.7, 2.4);
        int n = Math.Max(1, (int)Math.Ceiling(len / step));
        double removed = 0;
        for (int k = 1; k <= n; k++)
        {
            double f = f0 + (f1 - f0) * k / n;
            removed += Stamp(tool, a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f, a.Z + (b.Z - a.Z) * f, tag, limit, flatten);
        }

        return removed;
    }
}
