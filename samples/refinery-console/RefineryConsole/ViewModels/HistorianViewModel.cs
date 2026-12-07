using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RefineryConsole.Controls;
using RefineryConsole.Models;
using RefineryConsole.Simulation;

namespace RefineryConsole.ViewModels;

public sealed class PickerTag
{
    public PickerTag(Tag tag, Action<Tag> add)
    {
        Tag = tag;
        Command = new RelayCommand(() => add(tag));
    }

    public Tag Tag { get; }
    public string Id => Tag.Id;
    public string Text => Tag.Description + "  [" + Tag.Unit + "]";
    public IRelayCommand Command { get; }
}

public sealed class PickerEquipment
{
    public required string Title { get; init; }
    public required List<PickerTag> Tags { get; init; }
}

public sealed class PaneHost
{
    public PaneHost(TrendPane pane, Action<TrendPane> activate, Action<TrendPane> remove)
    {
        Pane = pane;
        ActivateCommand = new RelayCommand(() => activate(pane));
        RemoveCommand = new RelayCommand(() => remove(pane));
    }

    public TrendPane Pane { get; }
    public IRelayCommand ActivateCommand { get; }
    public IRelayCommand RemoveCommand { get; }
}

/// <summary>The process historian: synchronised trend panes sharing one time window and one pair of cursors.</summary>
public partial class HistorianViewModel : ObservableObject
{
    private readonly ConsoleContext _ctx;
    private int _paneNo;

    public HistorianViewModel(ConsoleContext ctx)
    {
        _ctx = ctx;
        Shared.CursorChanged += RefreshCursors;
        Ranges = new ObservableCollection<Option>
        {
            new("30 MIN", SetRange, 90), new("1 H", SetRange, 180) { IsActive = true }, new("2 H", SetRange, 360),
            new("6 H", SetRange, 1080)
        };
        Presets = new ObservableCollection<Option>
        {
            new("CHARGE PUMPS A / B", Preset, new[] { "PI-101", "PI-102", "II-101", "II-102" }),
            new("FIRED HEATERS", Preset, new[] { "TI-105", "TI-301", "TI-501" }),
            new("COLUMN TOPS", Preset, new[] { "TI-201", "TI-302", "TI-403", "TI-503" }),
            new("COMPRESSORS", Preset, new[] { "VI-401", "VI-501", "TI-405" }),
            new("CRUDE TANKS", Preset, new[] { "LI-701", "LI-702" }),
            new("UNIT BALANCE", Preset, new[] { "FI-101", "FI-205", "FI-302", "FI-203" })
        };
        foreach (var a in ctx.Plant.Areas) PickerAreas.Add(new Option(a.Id, PickArea, a));

        var p1 = NewPane();
        p1.Pane.Set(Tags("FI-101", "FI-205", "FI-302"));
        var p2 = NewPane();
        p2.Pane.Set(Tags("TI-105", "TI-202", "TI-401"));
        Activate(p1.Pane);
        PickArea(PickerAreas[0]);
        Refresh();
    }

    public TrendShared Shared { get; } = new();
    public ObservableCollection<PaneHost> Panes { get; } = new();
    public ObservableCollection<Option> Ranges { get; }
    public ObservableCollection<Option> Presets { get; }
    public ObservableCollection<Option> PickerAreas { get; } = new();
    public ObservableCollection<PickerEquipment> PickerItems { get; } = new();
    public TrendPane DockPane => Panes[0].Pane;
    public TrendPane ActivePane { get; private set; } = null!;
    public event Action<string>? Notify;

    [ObservableProperty] public partial string WindowText { get; set; } = "";
    [ObservableProperty] public partial string CursorText { get; set; } = "";
    [ObservableProperty] public partial bool ComparePeriod { get; set; }
    [ObservableProperty] public partial bool Normalise { get; set; }
    [ObservableProperty] public partial bool PickerOpen { get; set; }
    [ObservableProperty] public partial bool IsHeld { get; set; }
    [ObservableProperty] public partial bool CanAddPane { get; set; } = true;
    [ObservableProperty] public partial string ActiveText { get; set; } = "";

    private IEnumerable<Tag> Tags(params string[] ids) => ids.Select(id => _ctx.Plant.Tag[id]);

    private PaneHost NewPane()
    {
        var host = new PaneHost(new TrendPane(_ctx, Shared, "PANE " + ++_paneNo), Activate, RemovePane);
        Panes.Add(host);
        CanAddPane = Panes.Count < 4;
        return host;
    }

    private void Activate(TrendPane pane)
    {
        ActivePane = pane;
        foreach (var p in Panes) p.Pane.IsActive = p.Pane == pane;
        ActiveText = "ADDING TO " + pane.Title;
    }

    private void RemovePane(TrendPane pane)
    {
        if (Panes.Count <= 1) { pane.Set(Array.Empty<Tag>()); return; }
        var host = Panes.First(p => p.Pane == pane);
        Panes.Remove(host);
        CanAddPane = true;
        if (ActivePane == pane) Activate(Panes[0].Pane);
        OnPropertyChanged(nameof(DockPane));
    }

    [RelayCommand]
    private void AddPane()
    {
        if (Panes.Count >= 4) return;
        Activate(NewPane().Pane);
    }

    public void AddTag(Tag tag, bool toDock = false)
    {
        var pane = toDock ? DockPane : ActivePane;
        if (pane.Series.Any(s => s.Tag == tag)) Notify?.Invoke(tag.Id + " IS ALREADY ON " + pane.Title);
        else if (pane.Add(tag)) Notify?.Invoke(tag.Id + " ADDED TO HISTORIAN " + pane.Title);
        else Notify?.Invoke(pane.Title + " IS FULL (" + TrendPane.MaxSeries + " MEASUREMENTS)");
    }

    private void SetRange(Option o)
    {
        foreach (var r in Ranges) r.IsActive = r == o;
        Shared.RangeSteps = (int)o.Value!;
        Shared.Raise();
        Refresh();
    }

    private void Preset(Option o)
    {
        ActivePane.Set(Tags((string[])o.Value!));
        Notify?.Invoke(o.Label + " LOADED INTO " + ActivePane.Title);
    }

    private void PickArea(Option o)
    {
        foreach (var a in PickerAreas) a.IsActive = a == o;
        PickerItems.Clear();
        foreach (var e in ((Area)o.Value!).Equipment)
        {
            var tags = e.Tags.Where(t => !t.Hidden).Select(t => new PickerTag(t, t2 => AddTag(t2))).ToList();
            if (tags.Count > 0) PickerItems.Add(new PickerEquipment { Title = e.Id + "  " + e.Name.ToUpperInvariant(), Tags = tags });
        }
    }

    [RelayCommand] private void TogglePicker() => PickerOpen = !PickerOpen;

    [RelayCommand]
    private void ShiftBack()
    {
        long max = Math.Max(0, _ctx.ViewStep - _ctx.Sim.Oldest - Shared.RangeSteps);
        Shared.EndOffset = Math.Min(max, Shared.EndOffset + Shared.RangeSteps / 2);
        Shared.Raise();
        Refresh();
    }

    [RelayCommand]
    private void ShiftForward()
    {
        Shared.EndOffset = Math.Max(0, Shared.EndOffset - Shared.RangeSteps / 2);
        Shared.Raise();
        Refresh();
    }

    [RelayCommand]
    private void Follow()
    {
        Shared.EndOffset = 0;
        Shared.Raise();
        Refresh();
    }

    partial void OnComparePeriodChanged(bool value)
    {
        Shared.ComparePeriod = value;
        Shared.Raise();
    }

    partial void OnNormaliseChanged(bool value)
    {
        Shared.Normalise = value;
        Shared.Raise();
        Refresh();
    }

    [RelayCommand] private void ToggleCompare() => ComparePeriod = !ComparePeriod;
    [RelayCommand] private void ToggleNormalise() => Normalise = !Normalise;

    private void RefreshCursors()
    {
        foreach (var p in Panes) p.Pane.Refresh();
        var (start, end) = Shared.Window(_ctx);
        long a = start + (long)Math.Round(Shared.CursorA * (end - start));
        long b = start + (long)Math.Round(Shared.CursorB * (end - start));
        long span = Math.Abs(b - a) * (long)Simulator.StepSeconds;
        CursorText = "A " + Fmt.T(_ctx.Sim.TimeAt(a)) + "   B " + Fmt.T(_ctx.Sim.TimeAt(b)) + "   SPAN " +
                     (span / 60).ToString(CultureInfo.InvariantCulture) + " min " + (span % 60).ToString("00", CultureInfo.InvariantCulture) + " s";
    }

    public void Refresh()
    {
        var (start, end) = Shared.Window(_ctx);
        IsHeld = Shared.EndOffset > 0;
        WindowText = _ctx.Sim.TimeAt(start).ToString("HH:mm", CultureInfo.InvariantCulture) + " - " +
                     _ctx.Sim.TimeAt(end).ToString("HH:mm", CultureInfo.InvariantCulture) +
                     (IsHeld ? "  HELD" : _ctx.Replay ? "  REPLAY" : "  LIVE");
        RefreshCursors();
    }
}
