using System;
using Avalonia;
using Avalonia.Controls;

namespace Aubera.Controls;

public enum ConsoleRole { Status, Screen, Exam, Tgc, Modes, Tools, Knobs, Freeze, Mini }

public enum ConsoleMode { Compact, Wide }

/// <summary>
/// Lays the instrument out in one of two forms. Wide: display with the reference panel beside it
/// and the full control surface beneath. Compact: display above a bar of tabs whose control panel
/// slides down out of the way, leaving the display the whole view.
/// </summary>
public sealed class ConsolePanel : Panel
{
    public static readonly AttachedProperty<ConsoleRole> RoleProperty =
        AvaloniaProperty.RegisterAttached<ConsolePanel, Control, ConsoleRole>("Role");
    public static readonly StyledProperty<ConsoleMode> ModeProperty =
        AvaloniaProperty.Register<ConsolePanel, ConsoleMode>(nameof(Mode));
    public static readonly StyledProperty<double> SheetTProperty =
        AvaloniaProperty.Register<ConsolePanel, double>(nameof(SheetT), 1);
    public static readonly StyledProperty<int> SheetTabProperty =
        AvaloniaProperty.Register<ConsolePanel, int>(nameof(SheetTab));

    static ConsolePanel()
    {
        AffectsArrange<ConsolePanel>(ModeProperty, SheetTProperty, SheetTabProperty);
    }

    public static ConsoleRole GetRole(Control c) => c.GetValue(RoleProperty);
    public static void SetRole(Control c, ConsoleRole value) => c.SetValue(RoleProperty, value);

    public ConsoleMode Mode { get => GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    /// <summary>How far the compact control panel is extended: 0 retracted, 1 fully out.</summary>
    public double SheetT { get => GetValue(SheetTProperty); set => SetValue(SheetTProperty, value); }
    public int SheetTab { get => GetValue(SheetTabProperty); set => SetValue(SheetTabProperty, value); }

    readonly Rect[] _r = new Rect[9];

    protected override Size MeasureOverride(Size availableSize)
    {
        var s = new Size(double.IsInfinity(availableSize.Width) ? 1280 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 800 : availableSize.Height);
        foreach (var c in Children) c.Measure(s);
        return s;
    }

    void Set(ConsoleRole role, double x, double y, double w, double h)
        => _r[(int)role] = new Rect(Math.Round(x), Math.Round(y), Math.Max(0, Math.Round(w)), Math.Max(0, Math.Round(h)));

    protected override Size ArrangeOverride(Size finalSize)
    {
        double w = finalSize.Width, h = finalSize.Height;
        Array.Clear(_r);
        if (Mode == ConsoleMode.Wide)
        {
            double st = 38;
            double ch = h < 640 ? Math.Clamp(h * 0.36, 180, 232) : Math.Clamp(h * 0.3, 232, 304);
            double ew = Math.Clamp(w * 0.235, 270, 372);
            double mid = Math.Max(0, h - st - ch), y = h - ch;
            Set(ConsoleRole.Status, 0, 0, w, st);
            Set(ConsoleRole.Screen, 0, st, w - ew, mid);
            Set(ConsoleRole.Exam, w - ew, st, ew, mid);
            double tgcW = Math.Clamp(w * 0.17, 206, 272), frW = Math.Clamp(w * 0.115, 146, 192), mW = Math.Clamp(w * 0.27, 300, 404);
            double mh = Math.Round(ch * 0.53);
            Set(ConsoleRole.Tgc, 0, y, tgcW, ch);
            Set(ConsoleRole.Modes, tgcW, y, mW, mh);
            Set(ConsoleRole.Tools, tgcW, y + mh, mW, ch - mh);
            Set(ConsoleRole.Knobs, tgcW + mW, y, w - tgcW - mW - frW, ch);
            Set(ConsoleRole.Freeze, w - frW, y, frW, ch);
        }
        else
        {
            double st = 34, mb = 56;
            // a landscape tablet gets a shallower panel so the image keeps most of the height
            double sh = Math.Round(w > h * 1.15 ? Math.Clamp(h * 0.34, 150, 250) : Math.Clamp(h * 0.42, 150, 330));
            double sheetY = h - Math.Round(sh * Math.Clamp(SheetT, 0, 1));
            Set(ConsoleRole.Status, 0, 0, w, st);
            Set(ConsoleRole.Mini, 0, sheetY - mb, w, mb);
            Set(ConsoleRole.Screen, 0, st, w, sheetY - mb - st);
            switch (SheetTab)
            {
                case 0:
                    if (w >= 700)
                    {
                        double mw = Math.Round(w * 0.46);
                        Set(ConsoleRole.Modes, 0, sheetY, mw, sh);
                        Set(ConsoleRole.Knobs, mw, sheetY, w - mw, sh);
                    }
                    else
                    {
                        double mh = Math.Round(Math.Clamp(sh * 0.36, 70, 112));
                        Set(ConsoleRole.Modes, 0, sheetY, w, mh);
                        Set(ConsoleRole.Knobs, 0, sheetY + mh, w, sh - mh);
                    }
                    break;
                case 1: Set(ConsoleRole.Tgc, 0, sheetY, w, sh); break;
                case 2: Set(ConsoleRole.Tools, 0, sheetY, w, sh); break;
                default: Set(ConsoleRole.Exam, 0, sheetY, w, sh); break;
            }
        }
        foreach (var c in Children) c.Arrange(_r[(int)GetRole(c)]);
        return finalSize;
    }
}
