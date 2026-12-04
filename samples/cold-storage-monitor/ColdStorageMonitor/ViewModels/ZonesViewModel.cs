using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using ColdStorageMonitor.Models;
using ColdStorageMonitor.Presentation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ColdStorageMonitor.ViewModels;

/// <summary>The Zones tab: filterable zone list, the selected zone's detail and rack occupancy.</summary>
public partial class ZonesViewModel : ViewModelBase
{
    private readonly ZoneViewModel[] _all;
    private FilterOption _kindFilter;

    public ZonesViewModel(FacilitySpec facility, int historySamples)
    {
        _all = facility.Zones.Select(z => new ZoneViewModel(z, historySamples)).ToArray();
        Visible = new ObservableCollection<ZoneViewModel>(All);
        Occupancy = new ObservableCollection<OccupancyPoint>(All.Select(z => new OccupancyPoint(z.Id, 0)));

        KindFilters =
        [
            new FilterOption("All", null, SelectKind) { IsSelected = true, Count = All.Count },
            .. Enum.GetValues<ZoneKind>().Select(kind => new FilterOption(
                kind switch
                {
                    ZoneKind.Freezer => "Freezers",
                    ZoneKind.Chiller => "Chillers",
                    ZoneKind.Pharma => "Pharma",
                    _ => "Dock",
                },
                kind,
                SelectKind) { Count = All.Count(z => z.Kind == kind) }),
        ];
        _kindFilter = KindFilters[0];

        SelectedZone = All[0];
        Refilter();
    }

    public IReadOnlyList<ZoneViewModel> All => _all;

    public ObservableCollection<ZoneViewModel> Visible { get; }

    public IReadOnlyList<FilterOption> KindFilters { get; }

    /// <summary>Percentage of rack positions in use, one bar per zone.</summary>
    public ObservableCollection<OccupancyPoint> Occupancy { get; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ExcursionsOnly { get; set; }

    [ObservableProperty]
    public partial ZoneViewModel? SelectedZone { get; set; }

    /// <summary>On narrow screens the detail is an overlay; this says whether it is showing.</summary>
    [ObservableProperty]
    public partial bool IsDetailOpen { get; set; }

    [ObservableProperty]
    public partial string ResultText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasNoResults { get; set; }

    [ObservableProperty]
    public partial string InRangeText { get; set; } = "--";

    [ObservableProperty]
    public partial string SiteOccupancyText { get; set; } = "--";

    public void Apply(TelemetryFrame frame, double sampleSeconds)
    {
        var previousExcursions = ExcursionsOnly ? All.Count(z => z.IsExcursion) : 0;

        foreach (var reading in frame.Zones)
        {
            var zone = Find(reading.ZoneId);
            if (zone is null)
            {
                continue;
            }

            // A zone keeps calling for cooling while its compressor is tripped; say what is really happening.
            var plantOffline = false;
            foreach (var compressor in frame.Compressors)
            {
                if (compressor.Id == zone.CompressorId)
                {
                    plantOffline = compressor.Status == CompressorStatus.Fault;
                    break;
                }
            }

            zone.Apply(reading, frame.Timestamp, sampleSeconds, plantOffline);
        }

        var used = 0;
        var capacity = 0;
        for (var i = 0; i < frame.Racks.Count; i++)
        {
            var zone = Find(frame.Racks[i].ZoneId);
            if (zone is null)
            {
                continue;
            }

            zone.ApplyRacks(frame.Racks[i]);
            used += frame.Racks[i].UsedByAisle.Sum();
            capacity += zone.Aisles.Sum(a => a.Capacity);

            var index = Array.IndexOf(_all, zone);
            if (Math.Abs(Occupancy[index].Value - zone.OccupancyPercent) > 0.05)
            {
                Occupancy[index] = new OccupancyPoint(zone.Id, zone.OccupancyPercent);
            }
        }

        SiteOccupancyText = capacity == 0
            ? "--"
            : $"{Format.Number(100.0 * used / capacity, "0")} % of {capacity} positions in use";
        InRangeText = $"{All.Count(z => !z.IsExcursion)}/{All.Count}";

        // Membership of the "excursions only" view changes as readings move in and out of range.
        if (ExcursionsOnly && previousExcursions != All.Count(z => z.IsExcursion))
        {
            Refilter();
        }
    }

    public void Show(string zoneId)
    {
        var zone = Find(zoneId);
        if (zone is not null)
        {
            SelectZone(zone);
        }
    }

    [RelayCommand]
    private void SelectZone(ZoneViewModel zone)
    {
        SelectedZone = zone;
        IsDetailOpen = true;
    }

    [RelayCommand]
    private void CloseDetail() => IsDetailOpen = false;

    [RelayCommand]
    private void ClearFilters()
    {
        SearchText = string.Empty;
        ExcursionsOnly = false;
        SelectKind(KindFilters[0]);
    }

    partial void OnSearchTextChanged(string value) => Refilter();

    partial void OnExcursionsOnlyChanged(bool value) => Refilter();

    partial void OnSelectedZoneChanged(ZoneViewModel? oldValue, ZoneViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        if (newValue is not null)
        {
            newValue.IsSelected = true;
        }
    }

    private void SelectKind(FilterOption option)
    {
        _kindFilter = option;
        foreach (var filter in KindFilters)
        {
            filter.IsSelected = ReferenceEquals(filter, option);
        }

        Refilter();
    }

    private void Refilter()
    {
        var search = SearchText.Trim();
        var wanted = All.Where(zone =>
                (_kindFilter.Key is not ZoneKind kind || zone.Kind == kind)
                && (!ExcursionsOnly || zone.IsExcursion)
                && (search.Length == 0
                    || zone.Id.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || zone.Name.Contains(search, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        if (!wanted.SequenceEqual(Visible))
        {
            // Change only what differs, so cards that stay keep their place on screen.
            for (var i = Visible.Count - 1; i >= 0; i--)
            {
                if (!wanted.Contains(Visible[i]))
                {
                    Visible.RemoveAt(i);
                }
            }

            for (var i = 0; i < wanted.Length; i++)
            {
                if (i >= Visible.Count || !ReferenceEquals(Visible[i], wanted[i]))
                {
                    Visible.Insert(i, wanted[i]);
                }
            }
        }

        HasNoResults = Visible.Count == 0;
        ResultText = Visible.Count == All.Count
            ? $"{All.Count} zones"
            : $"{Visible.Count} of {All.Count} zones";
    }

    private ZoneViewModel? Find(string id)
    {
        foreach (var zone in All)
        {
            if (zone.Id == id)
            {
                return zone;
            }
        }

        return null;
    }
}
