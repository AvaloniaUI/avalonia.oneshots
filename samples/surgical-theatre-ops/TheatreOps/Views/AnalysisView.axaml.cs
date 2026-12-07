using System;
using System.ComponentModel;
using System.Linq;
using Avalonia.Controls.Charts;
using Avalonia.Controls;
using TheatreOps.ViewModels;

namespace TheatreOps.Views;

public partial class AnalysisView : UserControl
{
    private MainViewModel? _main;
    private AnalysisViewModel? _analysis;

    public AnalysisView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_main != null) _main.PropertyChanged -= OnMainChanged;
        _main = DataContext as MainViewModel;
        if (_main != null) _main.PropertyChanged += OnMainChanged;
        Attach(_main?.Analysis);
    }

    private void OnMainChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.Analysis)) Attach(_main?.Analysis);
    }

    private void Attach(AnalysisViewModel? a)
    {
        if (_analysis != null) _analysis.Recalculated -= Annotate;
        _analysis = a;
        if (_analysis != null) _analysis.Recalculated += Annotate;
        Annotate();
    }

    // Annotations live outside the binding tree, so their positions are set here whenever
    // the period or the compared specialities change.
    private void Annotate()
    {
        var a = _analysis;
        if (a == null) return;
        TrendASeries.Title = a.SpecialityA.Name;
        TrendBSeries.Title = a.SpecialityB.Name;
        DistASeries.Title = a.SpecialityA.Name;
        DistBSeries.Title = a.SpecialityB.Name;
        var peak = TrendChart.Annotations.OfType<TextAnnotation>().FirstOrDefault();
        var protocol = TrendChart.Annotations.OfType<LineAnnotation>().Skip(1).FirstOrDefault();
        if (peak == null || protocol == null) return;
        var PeakNote = peak;
        var ProtocolLine = protocol;
        PeakNote.X = a.WorstIndex;
        PeakNote.Y = a.WorstValue + 3;
        PeakNote.Text = $"▲ {a.WorstNote}";
        ProtocolLine.Value = Math.Max(0, a.ProtocolIndex);
        ProtocolLine.Opacity = a.ProtocolIndex >= 0 ? 1 : 0;
    }
}
