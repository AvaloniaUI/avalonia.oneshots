using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using PcbThermal.Rendering;
using PcbThermal.Simulation;
using PcbThermal.ViewModels;
using Ui = PcbThermal.Rendering.Theme;

namespace PcbThermal.Controls;

/// <summary>Side view through the selected part: body, solder joints and board layers tinted by temperature, with animated heat flow.</summary>
public sealed class CrossSectionView : Control
{
    public static readonly StyledProperty<MainViewModel?> ModelProperty =
        AvaloniaProperty.Register<CrossSectionView, MainViewModel?>(nameof(Model));

    public MainViewModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private MainViewModel? _vm;

    public CrossSectionView() => ClipToBounds = true;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ModelProperty) return;
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmChanged;
            _vm.FrameUpdated -= OnFrame;
        }
        _vm = change.GetNewValue<MainViewModel?>();
        if (_vm == null) return;
        _vm.PropertyChanged += OnVmChanged;
        _vm.FrameUpdated += OnFrame;
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.SelectedComponent) or nameof(MainViewModel.PaletteIndex)
            or nameof(MainViewModel.ScaleMin) or nameof(MainViewModel.ScaleMax)) InvalidateVisual();
    }

    private void OnFrame()
    {
        if (IsEffectivelyVisible && _vm?.SelectedComponent != null) InvalidateVisual();
    }

    private IBrush Heat(double temp)
    {
        var vm = _vm!;
        return Ui.B(Palettes.ColorAt(vm.Lut, (temp - vm.ScaleMin) / Math.Max(0.01, vm.ScaleMax - vm.ScaleMin)));
    }

    public override void Render(DrawingContext ctx)
    {
        var vm = _vm;
        var c = vm?.SelectedComponent;
        if (vm == null || c == null || Bounds.Width < 120) return;
        var e = vm.Engine;
        double w = Bounds.Width, h = Bounds.Height;
        double tc = e.TempOf(c), tb = e.BoardTempAt(c), amb = e.A.Cond.Ambient;
        var (qBoard, qAir) = e.HeatSplit(c);
        double total = Math.Max(1e-6, Math.Max(0, qBoard) + Math.Max(0, qAir));
        double fBoard = Math.Max(0, qBoard) / total;
        bool sink = c.HeatsinkCapable && vm.CondA.Heatsink > 0;
        int layers = vm.Design.Stackup.StartsWith('8') ? 8 : vm.Design.Stackup.StartsWith('4') ? 4 : 2;

        const double labelW = 112;
        double x0 = 8, x1 = w - labelW, cx = (x0 + x1) / 2, stackW = x1 - x0;
        double boardTop = h - 58, cu = 4, core = 24;
        double bodyW = Math.Clamp(stackW * 0.46, 46, 150), bodyH = Math.Clamp(10 + c.BodyHeight * 7, 14, 30);
        double jointH = 6, bodyTop = boardTop - jointH - bodyH;
        var line = Ui.P(Ui.DividerStrong, 1);

        // Board layers follow the real temperature profile along a line through the part.
        double span = Math.Max(c.BoundsW * 1.7, 9);
        const int strips = 36;
        double sw = stackW / strips;
        for (int i = 0; i < strips; i++)
        {
            double bx = c.X + ((i + 0.5) / strips - 0.5) * 2 * span;
            double t = e.FrameA.Sample(Math.Clamp(bx, 0, vm.Design.Width), c.Y);
            double x = x0 + i * sw;
            ctx.FillRectangle(Heat(t), new Rect(x, boardTop, sw + 0.6, cu));
            ctx.FillRectangle(Heat(amb + (t - amb) * 0.9), new Rect(x, boardTop + cu, sw + 0.6, core));
            ctx.FillRectangle(Heat(amb + (t - amb) * 0.82), new Rect(x, boardTop + cu + core, sw + 0.6, cu));
        }
        ctx.FillRectangle(Ui.B(Color.FromArgb(70, 243, 245, 247)), new Rect(x0, boardTop + cu, stackW, core));
        for (int i = 1; i < layers - 1; i++)
        {
            double y = Math.Round(boardTop + cu + core * i / (layers - 1)) + 0.5;
            ctx.DrawLine(Ui.P(Color.FromArgb(150, 42, 59, 82), 1), new Point(x0, y), new Point(x1, y));
        }
        ctx.DrawRectangle(null, line, new Rect(x0 + 0.5, Math.Round(boardTop) + 0.5, stackW - 1, cu + core + cu));
        ctx.DrawLine(line, new Point(x0, Math.Round(boardTop + cu) + 0.5), new Point(x1, Math.Round(boardTop + cu) + 0.5));
        ctx.DrawLine(line, new Point(x0, Math.Round(boardTop + cu + core) + 0.5), new Point(x1, Math.Round(boardTop + cu + core) + 0.5));

        // Solder joints.
        int joints = Math.Clamp((int)(bodyW / 12), 3, 9);
        for (int i = 0; i < joints; i++)
        {
            double jx = cx - bodyW / 2 + bodyW * (i + 0.5) / joints;
            ctx.DrawRectangle(Heat((tc + tb) / 2), line, new Rect(Math.Round(jx - 3) + 0.5, Math.Round(boardTop - jointH) + 0.5, 6, jointH), 2, 2);
        }

        // Part body, with a heatsink when one is fitted.
        var body = new Rect(Math.Round(cx - bodyW / 2) + 0.5, Math.Round(bodyTop) + 0.5, Math.Round(bodyW), Math.Round(bodyH));
        ctx.DrawRectangle(Heat(tc), Ui.P(Ui.Ink, 1), body, 1.5, 1.5);
        double topY = body.Y;
        if (sink)
        {
            int mode = vm.CondA.Heatsink;
            double sinkW = bodyW + (mode == 1 ? 0 : 22), baseH = 4, finH = mode == 1 ? 7 : 15;
            double sx = Math.Round(cx - sinkW / 2) + 0.5;
            topY = body.Y - baseH - finH;
            ctx.DrawRectangle(Heat(tc - 1.5), Ui.P(Ui.Ink, 1), new Rect(sx, body.Y - baseH, sinkW, baseH));
            int fins = Math.Max(4, (int)(sinkW / 9));
            for (int i = 0; i < fins; i++)
            {
                double fx = sx + (sinkW - 4) * i / (fins - 1);
                ctx.DrawRectangle(Heat(tc - 3), Ui.P(Ui.Ink, 1), new Rect(Math.Round(fx) + 0.5, topY, 4, finH));
            }
            if (mode == 3)
                ctx.DrawRectangle(Ui.B(Color.Parse("#DDE2E7")), Ui.P(Ui.Ink, 1), new Rect(sx + 3, topY - 7, sinkW - 6, 6), 1, 1);
        }

        // Heat flow: dashes march along the direction of travel.
        double phase = _clock.Elapsed.TotalSeconds * 7 % 7;
        void Flow(Point from, Point to, double share)
        {
            if (share < 0.02) return;
            double width = 1.4 + share * 2.2;
            ctx.DrawLine(Ui.P(Color.FromArgb(215, 255, 255, 255), width + 2.4, 1), from, to);
            ctx.DrawLine(new Avalonia.Media.Immutable.ImmutablePen(Ui.B(Ui.Ink), width,
                new Avalonia.Media.Immutable.ImmutableDashStyle([2.4, 1.8], -phase / width * 1.4), PenLineCap.Flat), from, to);
            var d = to - from;
            double len = Math.Sqrt(d.X * d.X + d.Y * d.Y);
            if (len < 1) return;
            var u = d / len;
            var n = new Vector(-u.Y, u.X);
            var head = new StreamGeometry();
            using (var g = head.Open())
            {
                g.BeginFigure(to + u * 5, true);
                g.LineTo(to - u * 2 + n * (3 + width));
                g.LineTo(to - u * 2 - n * (3 + width));
                g.EndFigure(true);
            }
            ctx.DrawGeometry(Ui.B(Ui.Ink), Ui.P(Colors.White, 1), head);
        }

        double midBoard = boardTop + cu + core / 2;
        Flow(new Point(cx, body.Bottom - 4), new Point(cx, midBoard - 2), fBoard);
        Flow(new Point(cx - 8, midBoard), new Point(x0 + 16, midBoard), fBoard * 0.7);
        Flow(new Point(cx + 8, midBoard), new Point(x1 - 16, midBoard), fBoard * 0.7);
        Flow(new Point(cx, topY - 2), new Point(cx, Math.Max(9, topY - 22)), 1 - fBoard);
        double under = boardTop + cu + core + cu;
        Flow(new Point(x0 + stackW * 0.2, under + 2), new Point(x0 + stackW * 0.2, under + 13), 0.25);
        Flow(new Point(x0 + stackW * 0.8, under + 2), new Point(x0 + stackW * 0.8, under + 13), 0.25);

        // Read-outs.
        var ink = Ui.B(Ui.Ink);
        var soft = Ui.B(Ui.InkSoft);
        // One line per read-out; labels keep a minimum spacing and a short leader runs to the true level.
        void Row(string name, string value, double level, double y)
        {
            ctx.DrawLine(Ui.P(Ui.Divider, 1), new Point(x1 + 2, Math.Round(level) + 0.5), new Point(x1 + 9, Math.Round(y) + 0.5));
            var a = Ui.Text(name, Ui.LabelBold, 10.5, soft);
            var b = Ui.Text(value, Ui.Mono, 10.5, ink);
            ctx.DrawText(a, new Point(x1 + 12, y - a.Height / 2));
            ctx.DrawText(b, new Point(w - b.Width - 1, y - b.Height / 2));
        }

        const double gap = 14;
        double pcbLevel = boardTop + cu + core / 2, jointLevel = boardTop - jointH / 2, caseLevel = body.Y + bodyH / 2;
        double pcbY = pcbLevel, jointY = Math.Min(jointLevel, pcbY - gap), caseY = Math.Min(caseLevel, jointY - gap);
        double airY = Math.Min(14, caseY - gap);
        Row("AIR", string.Format(Inv, "{0:0.0} °C", amb), airY, airY);
        Row(sink ? "CASE+SINK" : "CASE", string.Format(Inv, "{0:0.0} °C", tc), caseLevel, caseY);
        Row("JOINT", string.Format(Inv, "{0:0.0} °C", (tc + tb) / 2), jointLevel, jointY);
        Row($"PCB {layers}L", string.Format(Inv, "{0:0.0} °C", tb), pcbLevel, pcbY);

        var foot = Ui.Text(string.Format(Inv, "TO BOARD {0:0} %   ·   TO AIR {1:0} %", fBoard * 100, (1 - fBoard) * 100), Ui.LabelBold, 11, soft);
        ctx.DrawText(foot, new Point(x0, h - foot.Height - 1));
    }
}
