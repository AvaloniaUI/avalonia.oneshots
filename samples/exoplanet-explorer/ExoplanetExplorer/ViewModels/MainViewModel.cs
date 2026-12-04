using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ExoplanetExplorer.Models;

namespace ExoplanetExplorer.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public const double MinZoom = 0.6;
    public const double MaxZoom = 90;
    private const double ZoomStep = 1.35;

    public MainViewModel()
    {
        var system = StarSystem.CreateVeyra();
        SystemName = system.Name;
        SystemSummary =
            $"A fictional system of {system.Planets.Count} worlds around a {system.SpectralType}, " +
            $"{system.DistanceLightYears.ToString("0", CultureInfo.InvariantCulture)} light-years away";
        Planets = system.Planets.Select((p, i) => new PlanetViewModel(p, system, i)).ToList();
    }

    public string SystemName { get; }
    public string SystemSummary { get; }
    public IReadOnlyList<PlanetViewModel> Planets { get; }

    /// <summary>The world the camera is framing, or null for the full system view.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInspectorOpen))]
    public partial PlanetViewModel? SelectedPlanet { get; set; }

    /// <summary>The last selected world. It outlives the selection so the drawer keeps its content while it slides away.</summary>
    [ObservableProperty]
    public partial PlanetViewModel? InspectedPlanet { get; set; }

    [ObservableProperty]
    public partial PlanetViewModel? HoveredPlanet { get; set; }

    /// <summary>Zoom relative to the view that fits the whole system (1 = full system).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoomText))]
    public partial double Zoom { get; set; } = 1;

    /// <summary>Incremented to ask the scene to recentre on the star.</summary>
    [ObservableProperty]
    public partial int HomeRequest { get; set; }

    public bool IsInspectorOpen => SelectedPlanet is not null;

    public string ZoomText => Zoom < 9.95
        ? Zoom.ToString("0.0", CultureInfo.InvariantCulture) + "×"
        : Zoom.ToString("0", CultureInfo.InvariantCulture) + "×";

    partial void OnSelectedPlanetChanged(PlanetViewModel? oldValue, PlanetViewModel? newValue)
    {
        if (oldValue is not null)
            oldValue.IsSelected = false;

        if (newValue is not null)
        {
            newValue.IsSelected = true;
            InspectedPlanet = newValue;
        }
    }

    partial void OnHoveredPlanetChanged(PlanetViewModel? oldValue, PlanetViewModel? newValue)
    {
        if (oldValue is not null)
            oldValue.IsHovered = false;
        if (newValue is not null)
            newValue.IsHovered = true;
    }

    [RelayCommand]
    private void SelectPlanet(PlanetViewModel? planet) => SelectedPlanet = planet;

    [RelayCommand]
    private void NextPlanet() => Step(+1);

    [RelayCommand]
    private void PreviousPlanet() => Step(-1);

    [RelayCommand]
    private void ShowSystem()
    {
        SelectedPlanet = null;
        Zoom = 1;
        HomeRequest++;
    }

    [RelayCommand]
    private void ZoomIn() => Zoom = Math.Clamp(Zoom * ZoomStep, MinZoom, MaxZoom);

    [RelayCommand]
    private void ZoomOut() => Zoom = Math.Clamp(Zoom / ZoomStep, MinZoom, MaxZoom);

    private void Step(int direction)
    {
        var count = Planets.Count;
        var index = SelectedPlanet is { } current
            ? (current.Index + direction + count) % count
            : direction > 0 ? 0 : count - 1;
        SelectedPlanet = Planets[index];
    }
}
