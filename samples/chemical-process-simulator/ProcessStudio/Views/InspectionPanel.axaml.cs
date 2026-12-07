using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Layout;
using ProcessStudio.Controls;
using ProcessStudio.Model;
using ProcessStudio.Rendering;
using ProcessStudio.ViewModels;

namespace ProcessStudio.Views;

/// <summary>Inspection mode: the enlarged cross-section beside pressure, flow and temperature instruments.</summary>
public partial class InspectionPanel : UserControl
{
    private MainViewModel? _vm;
    private double _gaugeClock;
    private int _nodeId = -1;

    public InspectionPanel()
    {
        InitializeComponent();
        foreach (var g in new[] { PressureGauge, FlowGauge })
        {
            ChartTheme.Apply(g);
            g.StartAngle = 135;
            g.SweepAngle = 270;
            g.TrackBrush = ChartTheme.Track;
            g.NeedleBrush = Bp.Brush(Bp.Ink);
            g.TrackThickness = 7;
            g.ShowValue = true;
            // ValueFormat is a composite format string; a bare "0" would print a literal zero.
            g.ValueFormat = "{0:0}";
            g.MajorTickCount = 5;
        }
        PressureGauge.ValueBrush = Bp.Brush(Bp.Violet);
        FlowGauge.ValueBrush = Bp.Brush(Bp.Turquoise);

        foreach (var g in new[] { TempA, TempB })
        {
            ChartTheme.Apply(g);
            g.Orientation = Orientation.Vertical;
            g.MinValue = 0;
            g.MaxValue = 120;
            g.ShowScale = true;
            g.ShowMajorTicks = true;
            g.ShowMinorTicks = true;
            g.MajorTickInterval = 20;
            g.MinorTickCount = 3;
            g.TrackThickness = 8;
            g.TrackBrush = ChartTheme.Track;
            g.ValueBrush = Bp.Brush(Bp.Amber);
            g.NeedleBrush = Bp.Brush(Bp.Ink);
            g.AxisBrush = ChartTheme.AxisLine;
            g.Ranges = new List<LinearGaugeRange>
            {
                new() { Start = 0, End = 15, Brush = Bp.Brush(Bp.Utility, 0.35) },
                new() { Start = 90, End = 120, Brush = Bp.Brush(Bp.Coral, 0.35) },
            };
        }
    }

    public void Bind(MainViewModel? vm, FlowCanvas canvas)
    {
        _vm = vm;
        Cutaway.Vm = vm;
        Cutaway.Source = canvas;
    }

    /// <summary>Starts the enlarge animation and sets the instruments up for the inspected equipment.</summary>
    public void Open()
    {
        var vm = _vm;
        if (vm == null) return;
        var n = vm.Sheet.FindNode(vm.InspectedNodeId);
        if (n == null) return;
        _nodeId = n.Id;
        Cutaway.Open();

        var info = n.Info;
        SectionCaption.Text = $"INSPECTION · SECTION A–A · {info.Title.ToUpperInvariant()} · LIVE STATE";
        PressureGauge.MinValue = 0;
        PressureGauge.MaxValue = n.Type is EqType.Pump or EqType.Valve ? 500 : 250;
        PressureGauge.MajorTickCount = 5;
        FlowGauge.MinValue = 0;
        var mixer = n.Type is EqType.Mixer or EqType.Reactor;
        FlowCaption.Text = mixer ? "AGITATOR · rpm" : "OUTFLOW · m³/h";
        // Five intervals of a round step, so every scale label is a whole, readable figure.
        FlowGauge.MaxValue = mixer ? 240 : NiceStep(info.NominalFlow * 2.2 / 5) * 5;
        FlowGauge.MajorTickCount = mixer ? 6 : 5;
        PressCaption.Text = n.Type == EqType.Pump ? "DISCHARGE PRESSURE · kPa" : "PRESSURE · kPa";

        var inOut = !info.IsVessel;
        TempACaption.Text = inOut ? "INLET" : "TOP";
        TempBCaption.Text = inOut ? "OUTLET" : "BOTTOM";
        _gaugeClock = 1;
        Update();
    }

    private static double NiceStep(double raw)
    {
        foreach (var s in new double[] { 2, 4, 5, 10, 20, 25, 40, 50, 100, 200, 250, 500 })
        {
            if (s >= raw) return s;
        }
        return 1000;
    }

    public void Advance(double dt)
    {
        Cutaway.Advance(dt);
        _gaugeClock += dt;
        if (_gaugeClock >= 0.16) Update();
    }

    private void Update()
    {
        _gaugeClock = 0;
        var vm = _vm;
        if (vm == null) return;
        var n = vm.Sheet.FindNode(_nodeId);
        if (n == null || !vm.View.TryNode(n.Id, out var s)) return;
        PressureGauge.Value = Math.Clamp(s.Pressure, PressureGauge.MinValue, PressureGauge.MaxValue);
        var mixer = n.Type is EqType.Mixer or EqType.Reactor;
        var flow = mixer ? s.Mixing * s.Active * 220 : s.QOut;
        FlowGauge.Value = Math.Clamp(flow, 0, FlowGauge.MaxValue);
        double a, b;
        if (n.Info.IsVessel)
        {
            a = s.TempTop;
            b = s.TempBottom;
        }
        else
        {
            a = s.TIn;
            b = s.TOut;
        }
        TempA.Value = Math.Clamp(a, 0, 120);
        TempB.Value = Math.Clamp(b, 0, 120);
        TempAValue.Text = $"{a:0.0}";
        TempBValue.Text = $"{b:0.0}";
    }
}
