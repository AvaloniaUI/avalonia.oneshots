using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lumenscope.Engine;

namespace Lumenscope.ViewModels;

public enum AppPage { Collection, Microscope, Compare, Report }

public sealed partial class MainViewModel : ViewModelBase
{
    public MainViewModel()
    {
        Specimens = SpecimenCatalogue.All.Select(s => new SpecimenItem(s)).ToArray();
        Scope = new MicroscopeViewModel();
        Compare = new CompareViewModel();
        Report = new ReportViewModel(Scope);
        Scope.SpecimenRequested += s => Open(s, keepPage: true);
        SelectedSpecimen = Specimens[0];
        Specimens[0].IsSelected = true;
    }

    public SpecimenItem[] Specimens { get; }
    public MicroscopeViewModel Scope { get; }
    public CompareViewModel Compare { get; }
    public ReportViewModel Report { get; }

    [ObservableProperty] public partial SpecimenItem SelectedSpecimen { get; set; }
    [ObservableProperty] public partial AppPage Page { get; set; } = AppPage.Collection;
    [ObservableProperty] public partial SideTab Tab { get; set; } = SideTab.Stain;
    [ObservableProperty] public partial bool IsImmersive { get; set; }
    [ObservableProperty] public partial bool IsPanelOpen { get; set; }
    [ObservableProperty] public partial bool IsEdgePaletteOpen { get; set; }
    [ObservableProperty] public partial bool ShowNavigator { get; set; } = true;
    [ObservableProperty] public partial bool ShowAbout { get; set; }

    public bool IsCollection => Page == AppPage.Collection;
    public bool IsMicroscope => Page == AppPage.Microscope;
    public bool IsCompare => Page == AppPage.Compare;
    public bool IsReport => Page == AppPage.Report;
    public bool ShowChrome => !IsImmersive;
    public string Title => Page switch
    {
        AppPage.Collection => "Slide collection",
        AppPage.Microscope => Scope.Specimen.Name,
        AppPage.Compare => "Compare stains",
        _ => "Report preview"
    };

    public bool IsStainTab => Tab == SideTab.Stain;
    public bool IsFocusTab => Tab == SideTab.Focus;
    public bool IsAnnotateTab => Tab == SideTab.Annotate;
    public bool IsAnalysisTab => Tab == SideTab.Analysis;
    public bool IsJournalTab => Tab == SideTab.Journal;
    public bool IsSpecimenTab => Tab == SideTab.Specimen;

    partial void OnPageChanged(AppPage value)
    {
        OnPropertyChanged(nameof(IsCollection)); OnPropertyChanged(nameof(IsMicroscope));
        OnPropertyChanged(nameof(IsCompare)); OnPropertyChanged(nameof(IsReport)); OnPropertyChanged(nameof(Title));
        if (value == AppPage.Compare) Compare.Load(Scope.Specimen, Scope.Viewport);
        if (value != AppPage.Microscope) { IsImmersive = false; EndTour(); }
        TileEngine.Shared.ClearRequests();
    }

    partial void OnTabChanged(SideTab value)
    {
        OnPropertyChanged(nameof(IsStainTab)); OnPropertyChanged(nameof(IsFocusTab)); OnPropertyChanged(nameof(IsAnnotateTab));
        OnPropertyChanged(nameof(IsAnalysisTab)); OnPropertyChanged(nameof(IsJournalTab)); OnPropertyChanged(nameof(IsSpecimenTab));
    }

    partial void OnIsImmersiveChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowChrome));
        IsEdgePaletteOpen = false;
    }

    partial void OnSelectedSpecimenChanged(SpecimenItem value)
    {
        foreach (var s in Specimens) s.IsSelected = s == value;
    }

    [RelayCommand] void Go(AppPage page) => Page = page;
    [RelayCommand] void ShowTab(SideTab tab) { Tab = tab; IsPanelOpen = true; }
    [RelayCommand] void TogglePanel() => IsPanelOpen = !IsPanelOpen;
    [RelayCommand] void ToggleImmersive() { if (Page != AppPage.Microscope) Page = AppPage.Microscope; IsImmersive = !IsImmersive; }
    [RelayCommand] void ToggleNavigator() => ShowNavigator = !ShowNavigator;
    [RelayCommand] void ToggleAbout() => ShowAbout = !ShowAbout;

    [RelayCommand] void Preview(SpecimenItem item) => SelectedSpecimen = item;

    [RelayCommand] void OpenSpecimen(SpecimenItem? item) => Open((item ?? SelectedSpecimen).Specimen, keepPage: false);

    void Open(Specimen s, bool keepPage)
    {
        var item = Specimens.First(i => i.Specimen == s);
        if (Scope.Specimen != s && IsTourActive) EndTour();
        SelectedSpecimen = item;
        Scope.Open(s);
        OnPropertyChanged(nameof(Title));
        if (!keepPage) Page = AppPage.Microscope;
        if (Page == AppPage.Compare) Compare.Load(s, Scope.Viewport);
    }

    // ─────────────────────────────── guided tour ───────────────────────────────

    [ObservableProperty] public partial bool IsTourActive { get; set; }
    [ObservableProperty] public partial int TourIndex { get; set; }

    public TourStop? Stop => IsTourActive && TourIndex < Scope.Specimen.Tour.Count ? Scope.Specimen.Tour[TourIndex] : null;
    public string TourTitle => Stop?.Title ?? "";
    public string TourCaption => Stop?.Caption ?? "";
    public string TourProgress => IsTourActive ? $"Stop {TourIndex + 1} of {Scope.Specimen.Tour.Count} · {Stop?.Magnification:0}×" : "";
    public bool CanTourBack => IsTourActive && TourIndex > 0;
    public bool CanTourNext => IsTourActive && TourIndex < Scope.Specimen.Tour.Count - 1;

    [RelayCommand]
    void StartTour()
    {
        if (Page != AppPage.Microscope) Page = AppPage.Microscope;
        IsTourActive = true;
        TourIndex = 0;
        FlyToStop();
    }

    [RelayCommand] void NextStop() { if (CanTourNext) { TourIndex++; FlyToStop(); } else EndTour(); }
    [RelayCommand] void PreviousStop() { if (CanTourBack) { TourIndex--; FlyToStop(); } }
    [RelayCommand] void EndTour() { IsTourActive = false; NotifyTour(); }

    void FlyToStop()
    {
        NotifyTour();
        if (Stop is not { } stop) return;
        var (x, y) = Scope.Specimen.Locate(stop.Target, stop.HintX, stop.HintY);
        Scope.Viewport.FlyTo(x, y, stop.Magnification, double.NaN, 1.6);
    }

    void NotifyTour()
    {
        OnPropertyChanged(nameof(Stop)); OnPropertyChanged(nameof(TourTitle)); OnPropertyChanged(nameof(TourCaption));
        OnPropertyChanged(nameof(TourProgress)); OnPropertyChanged(nameof(CanTourBack)); OnPropertyChanged(nameof(CanTourNext));
    }
}
