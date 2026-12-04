using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using ColdStorageMonitor.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ColdStorageMonitor.ViewModels;

/// <summary>
/// The Alerts tab. Watches zones, doors, compressors and batches, raises an alert when one of them
/// leaves its normal state, escalates it at once and clears it only after the condition has stayed
/// away for a few seconds, so a reading hovering on a limit does not flood the feed.
/// </summary>
public partial class AlertsViewModel : ViewModelBase
{
    private const int MaxAlerts = 40;
    private static readonly TimeSpan ClearAfter = TimeSpan.FromSeconds(12);

    private readonly List<AlertViewModel> _all = [];
    private readonly Dictionary<string, AlertViewModel> _active = [];
    private readonly IReadOnlyDictionary<string, string> _zoneNames;
    private readonly Action<string> _viewZone;
    private FilterOption _priorityFilter;
    private FilterOption _categoryFilter;
    private bool _dirty;

    public AlertsViewModel(FacilitySpec facility, Action<string> viewZone)
    {
        _viewZone = viewZone;
        _zoneNames = facility.Zones.ToDictionary(z => z.Id, z => z.Name);

        Batches = facility.Batches
            .OrderBy(b => b.ExpiresAt)
            .Select(b => new BatchViewModel(b, _zoneNames[b.ZoneId]))
            .ToArray();

        PriorityFilters =
        [
            new FilterOption("All", null, SelectPriority) { IsSelected = true },
            new FilterOption("P1", Priority.P1, SelectPriority),
            new FilterOption("P2", Priority.P2, SelectPriority),
            new FilterOption("P3", Priority.P3, SelectPriority),
        ];
        _priorityFilter = PriorityFilters[0];

        CategoryFilters =
        [
            new FilterOption("All types", null, SelectCategory) { IsSelected = true },
            .. Enum.GetValues<AlertCategory>().Select(c => new FilterOption(c.ToString(), c, SelectCategory)),
        ];
        _categoryFilter = CategoryFilters[0];
    }

    public ObservableCollection<AlertViewModel> Visible { get; } = [];

    public IReadOnlyList<BatchViewModel> Batches { get; }

    public IReadOnlyList<FilterOption> PriorityFilters { get; }

    public IReadOnlyList<FilterOption> CategoryFilters { get; }

    [ObservableProperty]
    public partial bool ShowCleared { get; set; } = true;

    [ObservableProperty]
    public partial int ActiveCount { get; set; }

    [ObservableProperty]
    public partial int CriticalCount { get; set; }

    [ObservableProperty]
    public partial int UnacknowledgedCount { get; set; }

    [ObservableProperty]
    public partial bool HasUnacknowledged { get; set; }

    [ObservableProperty]
    public partial bool HasNoResults { get; set; }

    [ObservableProperty]
    public partial string SummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string BatchSummaryText { get; set; } = string.Empty;

    /// <summary>Re-checks every rule against the latest state of the site.</summary>
    public void Evaluate(
        DateTime now,
        IReadOnlyList<ZoneViewModel> zones,
        IReadOnlyList<CompressorViewModel> compressors,
        IReadOnlyList<DockDoorViewModel> doors)
    {
        foreach (var zone in zones)
        {
            var limit = zone.Temperature > zone.Setpoint ? zone.HighLimit : zone.LowLimit;
            var title = zone.Priority switch
            {
                Priority.P1 => "Critical temperature excursion",
                Priority.P2 => "Temperature excursion",
                _ => "Temperature near limit",
            };
            var detail = zone.Deviation > 0
                ? $"{Format.Temp(zone.Temperature)}, {zone.ExcursionText}. Limit {Format.Temp(limit)}."
                : $"{Format.Temp(zone.Temperature)}, {zone.ExcursionText} ({Format.Temp(limit)}).";
            Report($"temp:{zone.Id}", zone.Priority, AlertCategory.Temperature,
                $"{zone.Id} · {zone.Name}", zone.Id, title, detail, now);
        }

        foreach (var door in doors)
        {
            var title = door.Priority == Priority.P2 ? "Dock door held open" : "Dock door open over 45 s";
            var detail = $"{door.OpenText}. {door.TrailerText}. {door.LaneText}.";
            Report($"door:{door.Id}", door.Priority, AlertCategory.Door,
                $"{door.Id} · Loading Dock", "DK-01", title, detail, now);
        }

        foreach (var compressor in compressors)
        {
            var tripped = compressor.Status == CompressorStatus.Fault;
            var title = tripped ? "Compressor tripped" : "Compressor health degraded";
            var detail = tripped
                ? $"{compressor.Id} is offline. No cooling for {string.Join(", ", compressor.ZoneIds)}."
                : $"Health {compressor.HealthText}, vibration {compressor.VibrationText}, discharge {compressor.DischargeTempText}.";
            Report($"cmp:{compressor.Id}", compressor.Priority, AlertCategory.Equipment,
                $"{compressor.Id} · {compressor.Model}", compressor.ZoneIds[0], title, detail, now);
        }

        foreach (var batch in Batches)
        {
            batch.Update(now);
            var title = batch.Priority switch
            {
                Priority.P1 => "Batch past expiry",
                Priority.P2 => "Batch expires within 24 h",
                _ => "Batch expires within 72 h",
            };
            Report($"exp:{batch.Lot}", batch.Priority, AlertCategory.Expiry,
                $"{batch.Lot} · {batch.ZoneId}", batch.ZoneId, title,
                $"{batch.Product}. {batch.RemainingText}.", now);
        }

        foreach (var alert in _all)
        {
            if (alert.IsActive)
            {
                alert.AgeText = $"Open {Format.Duration(now - alert.RaisedAt)}";
            }
        }

        if (_dirty)
        {
            Refresh();
        }
    }

    [RelayCommand]
    private void AcknowledgeAll()
    {
        foreach (var alert in _all)
        {
            if (alert.CanAcknowledge)
            {
                alert.IsAcknowledged = true;
            }
        }

        Refresh();
    }

    partial void OnShowClearedChanged(bool value) => Refresh();

    private void Report(
        string key,
        Priority priority,
        AlertCategory category,
        string source,
        string? zoneId,
        string title,
        string detail,
        DateTime now)
    {
        _active.TryGetValue(key, out var alert);

        if (alert is null)
        {
            if (priority == Priority.None)
            {
                return;
            }

            alert = new AlertViewModel(key, category, source, zoneId, now, _ => Refresh(), _viewZone)
            {
                Priority = priority,
                Title = title,
                Detail = detail,
            };
            _active[key] = alert;
            _all.Add(alert);
            _dirty = true;
            return;
        }

        if (priority >= alert.Priority)
        {
            // Same or worse: update in place, and ask for a fresh acknowledgement if it got worse.
            alert.LowerSince = null;
            if (priority > alert.Priority)
            {
                alert.Priority = priority;
                alert.IsAcknowledged = false;
                _dirty = true;
            }

            alert.Title = title;
            alert.Detail = detail;
            return;
        }

        // Better than before: only believe it once it has lasted.
        alert.LowerSince ??= now;
        if (now - alert.LowerSince < ClearAfter)
        {
            return;
        }

        alert.LowerSince = null;
        _dirty = true;
        if (priority == Priority.None)
        {
            alert.IsCleared = true;
            alert.AgeText = $"Cleared {Format.Clock(now)} after {Format.Duration(now - alert.RaisedAt)}";
            _active.Remove(key);
        }
        else
        {
            alert.Priority = priority;
            alert.Title = title;
            alert.Detail = detail;
        }
    }

    private void SelectPriority(FilterOption option)
    {
        _priorityFilter = option;
        foreach (var filter in PriorityFilters)
        {
            filter.IsSelected = ReferenceEquals(filter, option);
        }

        Refresh();
    }

    private void SelectCategory(FilterOption option)
    {
        _categoryFilter = option;
        foreach (var filter in CategoryFilters)
        {
            filter.IsSelected = ReferenceEquals(filter, option);
        }

        Refresh();
    }

    private void Refresh()
    {
        _dirty = false;

        // Keep the feed bounded: the oldest cleared alerts go first.
        while (_all.Count > MaxAlerts && _all.FirstOrDefault(a => a.IsCleared) is { } oldest)
        {
            _all.Remove(oldest);
        }

        var active = _all.Where(a => a.IsActive).ToArray();
        ActiveCount = active.Length;
        CriticalCount = active.Count(a => a.Priority == Priority.P1);
        UnacknowledgedCount = active.Count(a => !a.IsAcknowledged);
        HasUnacknowledged = UnacknowledgedCount > 0;

        PriorityFilters[0].Count = active.Length;
        foreach (var filter in PriorityFilters.Skip(1))
        {
            filter.Count = active.Count(a => filter.Key is Priority p && a.Priority == p);
        }

        foreach (var filter in CategoryFilters)
        {
            filter.Count = filter.Key is AlertCategory c ? active.Count(a => a.Category == c) : active.Length;
        }

        var wanted = _all
            .Where(a => (ShowCleared || a.IsActive)
                        && (_priorityFilter.Key is not Priority p || a.Priority == p)
                        && (_categoryFilter.Key is not AlertCategory c || a.Category == c))
            .OrderBy(a => a.IsCleared)
            .ThenByDescending(a => a.Priority)
            .ThenByDescending(a => a.RaisedAt)
            .ToArray();

        if (!wanted.SequenceEqual(Visible))
        {
            for (var i = Visible.Count - 1; i >= 0; i--)
            {
                if (!wanted.Contains(Visible[i]))
                {
                    Visible.RemoveAt(i);
                }
            }

            for (var i = 0; i < wanted.Length; i++)
            {
                var current = Visible.IndexOf(wanted[i]);
                if (current < 0)
                {
                    Visible.Insert(i, wanted[i]);
                }
                else if (current != i)
                {
                    Visible.Move(current, i);
                }
            }
        }

        HasNoResults = Visible.Count == 0;
        SummaryText = ActiveCount == 0
            ? "No active alerts"
            : $"{ActiveCount} active, {UnacknowledgedCount} awaiting acknowledgement";

        var expired = Batches.Count(b => b.Priority == Priority.P1);
        var soon = Batches.Count(b => b.Priority is Priority.P2 or Priority.P3);
        BatchSummaryText = $"{expired} expired, {soon} expiring within 72 h";
    }
}
