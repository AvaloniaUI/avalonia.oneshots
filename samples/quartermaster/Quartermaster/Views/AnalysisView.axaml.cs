using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Layout;
using Avalonia.Media;
using Quartermaster.Drawing;
using Quartermaster.ViewModels;

namespace Quartermaster.Views;

public partial class AnalysisView : UserControl
{
    readonly LineAnnotation[] _cursors = new LineAnnotation[4];
    AnalysisVm? _vm;

    public AnalysisView()
    {
        InitializeComponent();
        // one dashed cursor line per chart, all driven by the same month index
        var charts = new CartesianChart[] { LifecycleChart, CostChart, TurnoverChart, CompletionChart };
        for (int i = 0; i < charts.Length; i++)
        {
            _cursors[i] = new LineAnnotation
            {
                Orientation = Orientation.Vertical,
                Stroke = Ink.Orange,
                StrokeThickness = 1.5,
                DashStyle = new DashStyle(new double[] { 4, 3 }, 0),
            };
            charts[i].Annotations.Add(_cursors[i]);
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = DataContext as AnalysisVm;
        if (_vm != null) _vm.PropertyChanged += OnVmChanged;
        Place();
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AnalysisVm.CursorIx) or nameof(AnalysisVm.CursorMonth) or nameof(AnalysisVm.Revision)) Place();
    }

    void Place()
    {
        if (_vm == null) return;
        bool inRange = _vm.CursorMonth >= _vm.RangeStart && _vm.CursorMonth <= _vm.RangeEnd;
        foreach (var c in _cursors)
        {
            c.IsVisible = inRange;
            c.Value = _vm.CursorIx;
        }
    }
}
