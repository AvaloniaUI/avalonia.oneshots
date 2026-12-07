using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LinneaDental.Drawing;

namespace LinneaDental.Controls;

/// <summary>
/// A small illustrated portrait, drawn from a seed so that every fictional patient has a face of their own.
/// Nothing here is a photograph or a likeness of a real person.
/// </summary>
public sealed class Portrait : Control
{
    public static readonly StyledProperty<int> SeedProperty =
        AvaloniaProperty.Register<Portrait, int>(nameof(Seed));

    public static readonly StyledProperty<int> PresentationProperty =
        AvaloniaProperty.Register<Portrait, int>(nameof(Presentation));

    public static readonly StyledProperty<int> AgeProperty =
        AvaloniaProperty.Register<Portrait, int>(nameof(Age), 40);

    private static readonly Color[] Grounds =
    {
        Color.Parse("#E1E8DD"), Color.Parse("#F1DFCB"), Color.Parse("#E6E9EC"), Color.Parse("#EFE3DE"), Color.Parse("#EEE8DB"), Color.Parse("#DDE6E2")
    };

    private static readonly Color[] Skins =
    {
        Color.Parse("#F3D9C4"), Color.Parse("#EBC7AB"), Color.Parse("#DDB08E"), Color.Parse("#C68E69"), Color.Parse("#9F6B4A"), Color.Parse("#F6E0D0")
    };

    private static readonly Color[] Hairs =
    {
        Color.Parse("#3A2A20"), Color.Parse("#5B4030"), Color.Parse("#8A6240"), Color.Parse("#C49A5E"), Color.Parse("#2A2622"), Color.Parse("#A0522D")
    };

    private static readonly Color[] Clothes =
    {
        Color.Parse("#6F8A70"), Color.Parse("#B26B36"), Color.Parse("#7E9FB4"), Color.Parse("#3F5A4B"), Color.Parse("#B59EBB"), Color.Parse("#CDA283"), Color.Parse("#8A96A1")
    };

    static Portrait()
    {
        AffectsRender<Portrait>(SeedProperty, PresentationProperty, AgeProperty);
    }

    public int Seed
    {
        get => GetValue(SeedProperty);
        set => SetValue(SeedProperty, value);
    }

    /// <summary>0 = feminine styling, 1 = masculine styling.</summary>
    public int Presentation
    {
        get => GetValue(PresentationProperty);
        set => SetValue(PresentationProperty, value);
    }

    public int Age
    {
        get => GetValue(AgeProperty);
        set => SetValue(AgeProperty, value);
    }

    public override void Render(DrawingContext dc)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0) return;
        var rng = new Random(Seed * 7919 + 17);
        var ground = Grounds[rng.Next(Grounds.Length)];
        var skin = Skins[rng.Next(Skins.Length)];
        var hair = Hairs[rng.Next(Hairs.Length)];
        var cloth = Clothes[rng.Next(Clothes.Length)];
        var style = rng.Next(5);
        var glasses = rng.NextDouble() < 0.3;
        var collar = rng.NextDouble() < 0.5;
        if (Age >= 62) hair = Palette.Mix(hair, Color.Parse("#D9D6CE"), 0.82);
        else if (Age >= 50) hair = Palette.Mix(hair, Color.Parse("#B9B4A8"), 0.45);
        var skinShade = Palette.Mix(skin, Color.Parse("#7A4A32"), 0.18);
        var hairBrush = Palette.Brush(hair);
        var skinBrush = Palette.Brush(skin);
        var feminine = Presentation == 0;

        var s = size / 100.0;
        var m = Matrix.CreateScale(s, s) * Matrix.CreateTranslation((Bounds.Width - size) / 2, (Bounds.Height - size) / 2);
        using var t = dc.PushTransform(m);
        using var clip = dc.PushGeometryClip(new EllipseGeometry(new Rect(0, 0, 100, 100)));
        dc.DrawRectangle(Palette.Brush(ground), null, new Rect(0, 0, 100, 100));

        // Hair that falls behind the head.
        if (feminine)
        {
            switch (style)
            {
                case 0: // long
                    dc.DrawGeometry(hairBrush, null, Geometry.Parse("M30 44C28 22 40 16 50 16s22 6 20 28c-.6 12 1.5 24 5 34H25c3.5-10 5.6-22 5-34z"));
                    break;
                case 1: // bob
                    dc.DrawGeometry(hairBrush, null, Geometry.Parse("M30 46C28 24 40 17 50 17s22 7 20 29c-.4 6 .2 10 1 15H29c.8-5 1.4-9 1-15z"));
                    break;
                case 2: // bun
                    dc.DrawEllipse(hairBrush, null, new Point(50, 15), 8.5, 7.5);
                    break;
                case 4: // waves to the shoulder
                    dc.DrawGeometry(hairBrush, null, Geometry.Parse("M29 45C27 23 39 16 50 16s23 7 21 29c2 5-1 9 2 14s0 9-3 11H30c-3-2-6-6-3-11s0-9 2-14z"));
                    break;
            }
        }

        // Shoulders and neck.
        dc.DrawGeometry(Palette.Brush(cloth), null, Geometry.Parse("M12 104C12 82 30 73 50 73s38 9 38 31z"));
        dc.DrawGeometry(Palette.Brush(skinShade), null, Geometry.Parse("M43 58h14v15c0 4-3.2 6.5-7 6.5s-7-2.5-7-6.5z"));
        if (collar)
            dc.DrawGeometry(Palette.Brush(Palette.White, 0.92), null, Geometry.Parse("M41 73.5l9 9 9-9 3.5 1.6L50 90 37.5 75.1z"));

        // Head and ears.
        dc.DrawEllipse(Palette.Brush(skinShade), null, new Point(34.6, 46), 2.6, 4);
        dc.DrawEllipse(Palette.Brush(skinShade), null, new Point(65.4, 46), 2.6, 4);
        dc.DrawGeometry(skinBrush, null, Geometry.Parse("M35 42c0-11 6.5-18 15-18s15 7 15 18c0 12-6.5 22-15 22s-15-10-15-22z"));

        // Hair over the forehead.
        if (feminine)
        {
            var fringe = style switch
            {
                0 => "M34 44C32 28 41 21 50 21s18 7 16 23c-3-8-8-12-13-13-5 3-12 5-19 13z",
                1 => "M34 45C32 28 41 21 50 21s18 7 16 24c-2-7-5-11-9-13-7 1-15 3-23 13z",
                2 => "M34.5 42C33 28 41 21.5 50 21.5S67 28 65.5 42c-3-7-8-11-15.500-11s-12.500 4-15.500 11z",
                3 => "M34 43C32 27 41 20 51 20s17 8 15 22c-4-6-9-9-15-9-6 2-12 4-17 10z",
                _ => "M33.500 45C31.500 28 41 20.500 50 20.500s18.500 7.500 16.500 24.500c-3-9-7-12-11-13.500-6 2-14 4-22 13.500z"
            };
            dc.DrawGeometry(hairBrush, null, Geometry.Parse(fringe));
        }
        else
        {
            switch (style)
            {
                case 0: // short crop
                    dc.DrawGeometry(hairBrush, null, Geometry.Parse("M34.500 41C33 27 41 21 50 21s17 6 15.500 20c-2-6-4-9-7-10.500-6 1.500-12 1.500-17 0-3 1.500-5 4.500-7 10.500z"));
                    break;
                case 1: // side parting
                    dc.DrawGeometry(hairBrush, null, Geometry.Parse("M34 42C32 26 41 19.500 51 19.500S68 27 66 42c-2-6-5-10-9-11.500-8 2-16 2-22 11.500z"));
                    break;
                case 2: // bald with a beard
                    dc.DrawGeometry(hairBrush, null, Geometry.Parse("M35.500 47c1 12 7 18.500 14.500 18.500S63.500 59 64.500 47c-2 6-7 9.500-14.500 9.500S37.500 53 35.500 47z"));
                    break;
                case 3: // curls
                    foreach (var (x, y, r) in new[] { (39.0, 27.0, 6.0), (46.0, 22.5, 6.5), (54.0, 22.5, 6.5), (61.0, 27.0, 6.0), (36.0, 34.0, 4.5), (64.0, 34.0, 4.5), (50.0, 26.0, 7.0) })
                        dc.DrawEllipse(hairBrush, null, new Point(x, y), r, r);
                    break;
                default: // short with a beard
                    dc.DrawGeometry(hairBrush, null, Geometry.Parse("M34.500 41C33 27 41 21 50 21s17 6 15.500 20c-2-6-5-9.500-8-10.500-5 1.500-10 1.500-15 0-3 1-6 4.500-8 10.500z"));
                    dc.DrawGeometry(Palette.Brush(hair, 0.85), null, Geometry.Parse("M36 49c1.500 10 7 16 14 16s12.500-6 14-16c-3 5-7.500 7.500-14 7.500S39 54 36 49z"));
                    break;
            }
        }

        // A quiet face: two eyes, a brow line and a small smile.
        var ink = Palette.Brush(Color.Parse("#2C3A33"));
        dc.DrawEllipse(ink, null, new Point(44, 45.5), 1.25, 1.5);
        dc.DrawEllipse(ink, null, new Point(56, 45.5), 1.25, 1.5);
        var line = new Pen(Palette.Brush(Color.Parse("#2C3A33"), 0.55), 0.9, null, PenLineCap.Round);
        dc.DrawGeometry(null, line, Geometry.Parse("M46.500 54.500c2 1.800 5 1.800 7 0"));
        dc.DrawGeometry(null, new Pen(Palette.Brush(skinShade), 0.9, null, PenLineCap.Round), Geometry.Parse("M50 47.500v3.200c0 .800-.800 1.200-1.600 1"));
        dc.DrawEllipse(Palette.Brush(Color.Parse("#E08A7A"), 0.22), null, new Point(41, 51.5), 2.8, 2);
        dc.DrawEllipse(Palette.Brush(Color.Parse("#E08A7A"), 0.22), null, new Point(59, 51.5), 2.8, 2);
        if (glasses)
        {
            var frame = new Pen(Palette.CopperBrush, 0.9);
            dc.DrawEllipse(null, frame, new Point(44, 45.5), 4.4, 4);
            dc.DrawEllipse(null, frame, new Point(56, 45.5), 4.4, 4);
            dc.DrawLine(frame, new Point(48.4, 45), new Point(51.6, 45));
        }
    }
}
