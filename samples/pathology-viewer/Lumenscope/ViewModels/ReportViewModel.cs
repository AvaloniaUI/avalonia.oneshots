using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lumenscope.Engine;
using Lumenscope.Models;

namespace Lumenscope.ViewModels;

/// <summary>A journal-style printable page built from the journal, annotations and analysis.</summary>
public sealed partial class ReportViewModel : ViewModelBase
{
    readonly MicroscopeViewModel _scope;

    public ReportViewModel(MicroscopeViewModel scope)
    {
        _scope = scope;
        scope.Journal.CollectionChanged += OnJournalChanged;
        foreach (var e in scope.Journal) Track(e);
        scope.SpecimenAnnotations.CollectionChanged += (_, _) => Refresh();
        scope.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MicroscopeViewModel.Analysis) or nameof(MicroscopeViewModel.Specimen)) Refresh();
        };
        Refresh();
    }

    public MicroscopeViewModel Scope => _scope;
    public ObservableCollection<JournalEntry> Figures { get; } = new();

    [ObservableProperty] public partial string Title { get; set; } = "Notes from the bench";
    [ObservableProperty] public partial string Author { get; set; } = "Lumenscope reader";
    [ObservableProperty] public partial string Summary { get; set; } =
        "Observations made on a procedurally generated teaching section. Figures were captured at the magnifications shown; measurements are in micrometres on the slide.";
    [ObservableProperty] public partial bool IncludeSpecimen { get; set; } = true;
    [ObservableProperty] public partial bool IncludeFigures { get; set; } = true;
    [ObservableProperty] public partial bool IncludeMeasurements { get; set; } = true;
    [ObservableProperty] public partial bool IncludeAnalysis { get; set; } = true;
    [ObservableProperty] public partial bool IncludeNotes { get; set; } = true;
    [ObservableProperty] public partial bool TwoColumnFigures { get; set; } = true;
    [ObservableProperty] public partial JournalEntry? SelectedFigure { get; set; }

    public string Date => DateTime.Now.ToString("d MMMM yyyy");
    public Specimen Specimen => _scope.Specimen;
    public string SpecimenLine => $"{Specimen.Name} · {Specimen.Latin} · {Specimen.Accession} / {Specimen.Block}";
    public int FigureColumns => TwoColumnFigures ? 2 : 1;
    public bool HasFigures => Figures.Count > 0;
    public bool HasMeasurements => _scope.SpecimenAnnotations.Count > 0;
    public bool HasAnalysisData => _scope.Analysis != null;

    public string AnalysisText => _scope.Analysis is { } r && r.Nuclei.Count > 0
        ? $"{_scope.AnalysisScope}: {r.Nuclei.Count:#,0} nuclei detected in {Annotation.FormatArea(r.TissueAreaUm2)} of tissue " +
          $"({r.NucleiPerMm2:#,0} per mm²). Mean nuclear area {r.Nuclei.Average(n => n.Area):0.0} µm², mean eccentricity " +
          $"{r.Nuclei.Average(n => n.Eccentricity):0.00}. Composition: " +
          string.Join(", ", _scope.Composition.Take(4).Select(c => $"{c.Label.ToLowerInvariant()} {c.Value:0}%")) + "."
        : "No analysis has been run on this slide.";

    partial void OnTwoColumnFiguresChanged(bool value) => OnPropertyChanged(nameof(FigureColumns));

    void OnJournalChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null) foreach (JournalEntry j in e.NewItems) Track(j);
        Refresh();
    }

    void Track(JournalEntry j) => j.PropertyChanged += OnEntryChanged;

    void OnEntryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(JournalEntry.InReport)) Refresh();
    }

    /// <summary>Keeps the user's figure order, adds new included entries for this slide and drops excluded ones.</summary>
    void Refresh()
    {
        var wanted = _scope.Journal.Where(j => j.InReport && j.Specimen == Specimen).ToList();
        for (int i = Figures.Count - 1; i >= 0; i--) if (!wanted.Contains(Figures[i])) Figures.RemoveAt(i);
        foreach (var j in wanted.AsEnumerable().Reverse()) if (!Figures.Contains(j)) Figures.Add(j);
        Number();
        OnPropertyChanged(nameof(HasFigures)); OnPropertyChanged(nameof(HasMeasurements)); OnPropertyChanged(nameof(HasAnalysisData));
        OnPropertyChanged(nameof(AnalysisText)); OnPropertyChanged(nameof(SpecimenLine)); OnPropertyChanged(nameof(Specimen));
    }

    void Number()
    {
        for (int i = 0; i < Figures.Count; i++) Figures[i].FigureNumber = i + 1;
    }

    [RelayCommand]
    void MoveUp(JournalEntry e)
    {
        int i = Figures.IndexOf(e);
        if (i > 0) { Figures.Move(i, i - 1); Number(); }
    }

    [RelayCommand]
    void MoveDown(JournalEntry e)
    {
        int i = Figures.IndexOf(e);
        if (i >= 0 && i < Figures.Count - 1) { Figures.Move(i, i + 1); Number(); }
    }

    [RelayCommand] void Exclude(JournalEntry e) => e.InReport = false;

    [RelayCommand]
    void IncludeAll()
    {
        foreach (var j in _scope.Journal.Where(j => j.Specimen == Specimen)) j.InReport = true;
    }
}
