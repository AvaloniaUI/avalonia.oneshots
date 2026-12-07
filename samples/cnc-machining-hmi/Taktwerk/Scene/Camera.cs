using System;
using SkiaSharp;
using Taktwerk.Sim;

namespace Taktwerk.Scene;

/// <summary>Orbit camera parameters. Ortho blends between perspective (0) and orthographic (1).</summary>
public struct CameraPose
{
    public double Yaw, Pitch, Zoom, Ortho, Tx, Ty, Tz;

    public static CameraPose Lerp(in CameraPose a, in CameraPose b, double t)
    {
        double dyaw = b.Yaw - a.Yaw;
        while (dyaw > Math.PI) dyaw -= 2 * Math.PI;
        while (dyaw < -Math.PI) dyaw += 2 * Math.PI;
        return new CameraPose
        {
            Yaw = a.Yaw + dyaw * t,
            Pitch = a.Pitch + (b.Pitch - a.Pitch) * t,
            Zoom = a.Zoom * Math.Pow(b.Zoom / a.Zoom, t),
            Ortho = a.Ortho + (b.Ortho - a.Ortho) * t,
            Tx = a.Tx + (b.Tx - a.Tx) * t,
            Ty = a.Ty + (b.Ty - a.Ty) * t,
            Tz = a.Tz + (b.Tz - a.Tz) * t
        };
    }

    public static CameraPose Preset(string name, in CameraPose current)
    {
        var p = current;
        p.Zoom = 1;
        p.Tx = 0;
        p.Ty = 0;
        p.Tz = 0;
        switch (name)
        {
            case "ORTHO":
                p = current;
                p.Ortho = current.Ortho > 0.5 ? 0 : 1;
                break;
            case "ISO":
                p.Yaw = -Math.PI / 4;
                p.Pitch = 35.264 * Math.PI / 180;
                p.Ortho = 1;
                break;
            case "TOP":
                p.Yaw = 0;
                p.Pitch = 89.5 * Math.PI / 180;
                p.Ortho = 1;
                break;
            case "SIDE":
                p.Yaw = -Math.PI / 2;
                p.Pitch = 4 * Math.PI / 180;
                p.Ortho = 1;
                break;
            case "FRONT":
                p.Yaw = 0;
                p.Pitch = 4 * Math.PI / 180;
                p.Ortho = 1;
                break;
            default:
                p.Yaw = -32 * Math.PI / 180;
                p.Pitch = 30 * Math.PI / 180;
                p.Ortho = 0;
                break;
        }

        return p;
    }
}

/// <summary>Turns work coordinates (millimetres) into screen points for one camera pose and viewport size.</summary>
public sealed class Projector
{
    public readonly float Cx, Cy, Focal, Dist, Ortho, Width, Height;
    public readonly float Rx, Ry, Rz, Ux, Uy, Uz, Fx, Fy, Fz;
    public readonly float Ex, Ey, Ez;

    /// <summary>Unit vector from the scene towards the eye.</summary>
    public readonly float Vx, Vy, Vz;

    public readonly CameraPose Pose;

    public Projector(in CameraPose c, double w, double h, double extent)
    {
        Pose = c;
        Width = (float)w;
        Height = (float)h;
        Cx = (float)(w / 2);
        Cy = (float)(h / 2);
        double fov = 30 * Math.PI / 180;
        double focal = 0.5 * Math.Max(h, 1) / Math.Tan(fov / 2);
        double fit = focal * extent / (0.9 * Math.Max(40, Math.Min(w, h * 1.3)));
        double dist = fit / Math.Max(0.05, c.Zoom);
        double cp = Math.Cos(c.Pitch), sp = Math.Sin(c.Pitch), cy = Math.Cos(c.Yaw), sy = Math.Sin(c.Yaw);
        double vx = sy * cp, vy = -cy * cp, vz = sp;
        Vx = (float)vx;
        Vy = (float)vy;
        Vz = (float)vz;
        Fx = -Vx;
        Fy = -Vy;
        Fz = -Vz;
        Rx = (float)cy;
        Ry = (float)sy;
        Rz = 0;
        Ux = Ry * Fz - Rz * Fy;
        Uy = Rz * Fx - Rx * Fz;
        Uz = Rx * Fy - Ry * Fx;
        Ex = (float)(c.Tx + vx * dist);
        Ey = (float)(c.Ty + vy * dist);
        Ez = (float)(c.Tz + vz * dist);
        Focal = (float)focal;
        Dist = (float)dist;
        Ortho = (float)c.Ortho;
    }

    public bool SameView(Projector? o) =>
        o != null && o.Width == Width && o.Height == Height && o.Pose.Yaw == Pose.Yaw && o.Pose.Pitch == Pose.Pitch &&
        o.Pose.Zoom == Pose.Zoom && o.Pose.Ortho == Pose.Ortho && o.Pose.Tx == Pose.Tx && o.Pose.Ty == Pose.Ty &&
        o.Pose.Tz == Pose.Tz;

    public SKPoint P(float x, float y, float z)
    {
        float dx = x - Ex, dy = y - Ey, dz = z - Ez;
        float zc = dx * Fx + dy * Fy + dz * Fz;
        if (zc < 30) zc = 30;
        float s = Focal / (zc + (Dist - zc) * Ortho);
        return new SKPoint(Cx + (dx * Rx + dy * Ry + dz * Rz) * s, Cy - (dx * Ux + dy * Uy + dz * Uz) * s);
    }

    public SKPoint P(in Vec3 v) => P((float)v.X, (float)v.Y, (float)v.Z);

    public float Depth(float x, float y, float z) => (x - Ex) * Fx + (y - Ey) * Fy + (z - Ez) * Fz;

    /// <summary>Screen pixels per millimetre at a point.</summary>
    public float ScaleAt(float x, float y, float z)
    {
        float zc = Depth(x, y, z);
        if (zc < 30) zc = 30;
        return Focal / (zc + (Dist - zc) * Ortho);
    }

    public bool Facing(float nx, float ny, float nz, float px, float py, float pz) =>
        Ortho > 0.5f
            ? nx * Vx + ny * Vy + nz * Vz > 0
            : nx * (Ex - px) + ny * (Ey - py) + nz * (Ez - pz) > 0;
}

public enum SceneMode
{
    Machining,
    Inspection
}

/// <summary>Everything the renderer needs for one frame, captured on the UI thread.</summary>
public sealed class SceneState
{
    public Projector Projector = null!;
    public SceneMode Mode;
    public ProjectDef Project = null!;
    public Programme Prog = null!;
    public HeightField Field = null!;
    public int Revision;
    public MaterialLook Look = MaterialLook.Aluminium;

    public Vec3 ToolPos;
    public double NoseZ;
    public int Tool;
    public int ChangeFrom, ChangeTo;
    public double ChangePhase = -1;
    public int MoveIndex;
    public double MoveFrac;
    public int OpIndex;
    public double Rpm;
    public bool Cutting;
    public bool Coolant;
    public bool Halted;

    public int PathMode = 1;
    public bool ShowCoolant = true;
    public bool ShowChips = true;
    public bool RemovalMap;
    public bool GhostMachine;
    public bool ShowEnclosure = true;
    public bool ShowStockGhost = true;
    public int HighlightOp = -1;

    public int InspectColour;
    public int SelectedFeature = -1;
    public double Clock;
}
