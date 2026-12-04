using System;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpatialGallery.Models;
using SpatialGallery.Services;
using SpatialGallery.Space;

namespace SpatialGallery.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly Catalog _catalog;
    private readonly IBrush[] _accents;
    private CancellationTokenSource? _searchDelay;
    private int _collection = -1;

    public MainViewModel()
    {
        _catalog = CatalogSource.Load();
        Session = new GallerySession(_catalog);

        _accents = new IBrush[_catalog.Collections.Count];
        Collections.Add(new CollectionChipViewModel(-1, "All", "Every collection", Brushes.White, _catalog.Photos.Count)
        {
            IsActive = true,
        });
        foreach (var collection in _catalog.Collections)
        {
            var accent = new SolidColorBrush(Color.FromRgb((byte)(collection.Accent >> 16),
                (byte)(collection.Accent >> 8), (byte)collection.Accent));
            _accents[collection.Index] = accent;
            Collections.Add(new CollectionChipViewModel(collection.Index, collection.Name, collection.Blurb, accent, 0));
        }

        Session.SelectionChanged += OnSelectionChanged;
        Session.HoverChanged += OnHoverChanged;
        Session.NearbyChanged += OnNearbyChanged;
        Session.StatsChanged += OnStatsChanged;

        UpdateSummary();
        Session.RefreshNearby();
    }

    public GallerySession Session { get; }

    public ObservableCollection<CollectionChipViewModel> Collections { get; } = new();

    public ObservableCollection<ClusterItemViewModel> Clusters { get; } = new();

    /// <summary>Opens a web link. Supplied by the view, which owns the platform launcher.</summary>
    public Func<Uri, Task>? OpenUri { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSearchText { get; set; }

    [ObservableProperty]
    public partial string MatchSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasMatches { get; set; } = true;

    [ObservableProperty]
    public partial bool HasClusters { get; set; }

    [ObservableProperty]
    public partial PhotoDetailViewModel? Detail { get; set; }

    [ObservableProperty]
    public partial bool HasDetail { get; set; }

    [ObservableProperty]
    public partial string HoverCaption { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasHover { get; set; }

    /// <summary>The hover caption gives way to the detail card and the filter sheet.</summary>
    [ObservableProperty]
    public partial bool ShowCaption { get; set; }

    [ObservableProperty]
    public partial string Stats { get; set; } = "Starting";

    [ObservableProperty]
    public partial bool IsSheetOpen { get; set; }

    [ObservableProperty]
    public partial bool IsDrifting { get; set; }

    partial void OnSearchTextChanged(string value)
    {
        HasSearchText = value.Length > 0;
        _ = ApplyFilterSoonAsync();
    }

    partial void OnIsDriftingChanged(bool value) => Session.Drift = value;

    partial void OnHasHoverChanged(bool value) => UpdateCaption();

    partial void OnHasDetailChanged(bool value) => UpdateCaption();

    partial void OnIsSheetOpenChanged(bool value) => UpdateCaption();

    private void UpdateCaption() => ShowCaption = HasHover && !HasDetail && !IsSheetOpen;

    [RelayCommand]
    private void SelectCollection(CollectionChipViewModel? chip)
    {
        if (chip is null)
            return;

        foreach (var other in Collections)
            other.IsActive = ReferenceEquals(other, chip);

        _collection = chip.Index;
        ApplyFilter();
    }

    [RelayCommand]
    private void FlyToCluster(ClusterItemViewModel? cluster)
    {
        if (cluster is null)
            return;

        Session.FlyTo(cluster.Info);
        IsSheetOpen = false;
    }

    [RelayCommand]
    private void ResetView()
    {
        Session.ResetView();
        IsSheetOpen = false;
    }

    [RelayCommand]
    private void CloseDetail() => Session.Select(null);

    [RelayCommand]
    private void NextPhoto() => Session.SelectAdjacent(1);

    [RelayCommand]
    private void PreviousPhoto() => Session.SelectAdjacent(-1);

    [RelayCommand]
    private async Task OpenOriginalAsync()
    {
        if (Detail is null || OpenUri is null)
            return;

        await OpenUri(new Uri(Detail.SourceUrl));
    }

    [RelayCommand]
    private void ToggleSheet()
    {
        IsSheetOpen = !IsSheetOpen;
        if (IsSheetOpen)
            Session.Select(null);
    }

    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    [RelayCommand]
    private void ClearFilters()
    {
        SearchText = string.Empty;
        SelectCollection(Collections[0]);
    }

    [RelayCommand]
    private void ToggleDrift() => IsDrifting = !IsDrifting;

    private async Task ApplyFilterSoonAsync()
    {
        // Wait for a pause in typing before rebuilding the space.
        _searchDelay?.Cancel();
        var delay = _searchDelay = new CancellationTokenSource();
        try
        {
            await Task.Delay(180, delay.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        Session.SetFilter(SearchText, _collection);
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        var filter = Session.Filter;
        Collections[0].Count = filter.QueryMatches;
        for (var i = 0; i < filter.MatchesByCollection.Length; i++)
            Collections[i + 1].Count = filter.MatchesByCollection[i];

        var count = filter.MatchCount;
        HasMatches = count > 0;
        var noun = count == 1 ? "photo" : "photos";
        MatchSummary = filter.Query.Length == 0 && filter.Collection < 0
            ? $"{count} {noun} in {_catalog.Collections.Count} collections"
            : count == 0
                ? "No photos match"
                : $"{count} {noun} match";
    }

    private void OnSelectionChanged()
    {
        var tile = Session.Selected;
        Detail = tile is null ? null : new PhotoDetailViewModel(tile, _accents[tile.Photo.Collection.Index]);
        HasDetail = tile is not null;
        if (tile is not null)
            IsSheetOpen = false;
    }

    private void OnHoverChanged()
    {
        var tile = Session.Hovered;
        HasHover = tile is not null;
        if (tile is not null)
            HoverCaption = $"Photo by {tile.Photo.Author} · {tile.Photo.Collection.Name}";
    }

    private void OnNearbyChanged()
    {
        var nearby = Session.Nearby;

        // The list is refreshed several times a second, so only rebuild it when it changes.
        var same = nearby.Count == Clusters.Count;
        for (var i = 0; same && i < nearby.Count; i++)
            same = nearby[i].Info.IsSameCell(Clusters[i].Info);

        if (same)
        {
            for (var i = 0; i < nearby.Count; i++)
                Clusters[i].Update(nearby[i], _accents[nearby[i].Collection.Index]);
        }
        else
        {
            Clusters.Clear();
            foreach (var cluster in nearby)
                Clusters.Add(new ClusterItemViewModel(cluster, _accents[cluster.Collection.Index]));
        }

        HasClusters = Clusters.Count > 0;
    }

    private void OnStatsChanged(GalleryStats stats)
    {
        Stats = $"{stats.FramesPerSecond} fps · {stats.Chunks} chunks · {stats.Tiles} photos · {stats.CachedImages} cached";
    }
}
