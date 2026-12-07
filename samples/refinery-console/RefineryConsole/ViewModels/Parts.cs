using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RefineryConsole.Controls;
using RefineryConsole.Models;
using RefineryConsole.Rendering;
using RefineryConsole.Simulation;

namespace RefineryConsole.ViewModels;

/// <summary>A selectable choice: a tab, a range, a speed, a filter.</summary>
public partial class Option : ObservableObject
{
    public Option(string label, Action<Option> pick, object? value = null)
    {
        Label = label;
        Value = value;
        Command = new RelayCommand(() => pick(this));
    }

    public string Label { get; }
    public object? Value { get; }
    public IRelayCommand Command { get; }
    [ObservableProperty] public partial bool IsActive { get; set; }
}

/// <summary>One link of the Sankey diagram. The chart reads these properties by name.</summary>
public sealed class FlowLink
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(FlowLink))]
    public FlowLink(string source, string target, double value)
    {
        Source = source;
        Target = target;
        Value = value;
    }

    public string Source { get; }
    public string Target { get; }
    public double Value { get; }
}

/// <summary>One bar of the inventory comparison. The chart reads these properties by name.</summary>
public sealed class BarPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(BarPoint))]
    public BarPoint(string label, double value, IBrush brush)
    {
        Label = label;
        Value = value;
        Brush = brush;
    }

    public string Label { get; }
    public double Value { get; }
    public IBrush Brush { get; }
}

internal static class Fmt
{
    public static string N(double v, string f = "0") => double.IsNaN(v) ? "-----" : v.ToString(f, CultureInfo.InvariantCulture);

    public static string Vol(double v)
    {
        string s = Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
        return s.Length > 3 ? s[..^3] + " " + s[^3..] : s;
    }

    public static string T(DateTime t) => t.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    public static IBrush StateBrush(EqState s) => s switch
    {
        EqState.Running => Pal.Blue, EqState.Standby => Pal.Ink3, EqState.Maintenance => Pal.Amber, _ => Pal.Red
    };

    public static string StateText(EqState s) => s switch
    {
        EqState.Running => "RUNNING", EqState.Standby => "STANDBY", EqState.Maintenance => "MAINTENANCE", _ => "TRIPPED"
    };

    public static IBrush Limit(int lim) => lim switch { 2 => Pal.Red, 1 => Pal.Amber, -1 => Pal.Ink3, _ => Pal.Ink };
}

// ---------------------------------------------------------------------------------------------- navigator

public partial class EqNode : ObservableObject
{
    public EqNode(Equipment e, Action<Equipment> select)
    {
        Equipment = e;
        SelectCommand = new RelayCommand(() => select(e));
    }

    public Equipment Equipment { get; }
    public string Id => Equipment.Id;
    public string Name => Equipment.Name;
    public IRelayCommand SelectCommand { get; }
    [ObservableProperty] public partial IBrush StateBrush { get; set; } = Pal.Blue;
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public partial class AreaNode : ObservableObject
{
    public AreaNode(Area a, Action<Area> go, Action<Equipment> select)
    {
        Area = a;
        GoCommand = new RelayCommand(() => go(a));
        ToggleCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
        foreach (var e in a.Equipment) Items.Add(new EqNode(e, select));
    }

    public Area Area { get; }
    public string Id => Area.Id;
    public string Name => Area.Name;
    public ObservableCollection<EqNode> Items { get; } = new();
    public IRelayCommand GoCommand { get; }
    public IRelayCommand ToggleCommand { get; }
    [ObservableProperty] public partial bool IsExpanded { get; set; }
    [ObservableProperty] public partial IBrush StatusBrush { get; set; } = Pal.Blue;
    [ObservableProperty] public partial string KeyText { get; set; } = "";
    [ObservableProperty] public partial string ExpandText { get; set; } = "+";

    partial void OnIsExpandedChanged(bool value) => ExpandText = value ? "-" : "+";
}

// ---------------------------------------------------------------------------------------------- annunciator

public partial class AreaTile : ObservableObject
{
    public AreaTile(Area a, Action<Area> go)
    {
        Area = a;
        Command = new RelayCommand(() => go(a));
    }

    public Area Area { get; }
    public string Id => Area.Id;
    public IRelayCommand Command { get; }
    [ObservableProperty] public partial IBrush Fill { get; set; } = Brushes.Transparent;
    [ObservableProperty] public partial IBrush Fore { get; set; } = Pal.Ivory;
}

public partial class CommNode : ObservableObject
{
    public CommNode(Area a) => Area = a;
    public Area Area { get; }
    public string Name => Area.Rio;
    [ObservableProperty] public partial IBrush Brush { get; set; } = Pal.Blue;
    [ObservableProperty] public partial string Text { get; set; } = "OK";
}

public sealed class AlarmRow
{
    public AlarmRow(AlarmEvent ev, ConsoleContext ctx, Action<AlarmEvent> ack, Action<AlarmEvent> go)
    {
        Event = ev;
        long step = ctx.ViewStep;
        TimeText = Fmt.T(ctx.Sim.TimeAt(ev.Step));
        SevText = ev.Severity switch { Severity.Critical => "CRIT", Severity.Warning => "WARN", _ => "ADV" };
        SevBrush = Pal.Sev(ev.Severity);
        Source = ev.Source;
        Message = ev.Message;
        bool active = ev.ActiveAt(step);
        bool acked = ev.AckedAt(step);
        StateText = ev.Momentary ? "EVENT" : active ? "ACTIVE" : "CLEARED";
        AckText = ev.Momentary ? "" : acked ? "ACKNOWLEDGED" : "UNACKNOWLEDGED";
        CanAck = !ev.Momentary && ev.AckedStep < 0;
        HasTarget = ev.Equipment != null || ev.Area != null;
        RowBrush = !ev.Momentary && active && !acked ? (ev.Severity == Severity.Critical ? Pal.RedWash : ev.Severity == Severity.Warning ? Pal.AmberWash : Brushes.Transparent) : Brushes.Transparent;
        TextBrush = ev.Momentary || !active ? Pal.Ink2 : Pal.Ink;
        AckCommand = new RelayCommand(() => ack(ev));
        GoCommand = new RelayCommand(() => go(ev));
    }

    public AlarmEvent Event { get; }
    public string TimeText { get; }
    public string SevText { get; }
    public IBrush SevBrush { get; }
    public string Source { get; }
    public string Message { get; }
    public string StateText { get; }
    public string AckText { get; }
    public bool CanAck { get; }
    public bool HasTarget { get; }
    public IBrush RowBrush { get; }
    public IBrush TextBrush { get; }
    public IRelayCommand AckCommand { get; }
    public IRelayCommand GoCommand { get; }
}

// ---------------------------------------------------------------------------------------------- inspector

public partial class MeasureRow : ObservableObject
{
    public MeasureRow(Tag tag, Action<Tag> add)
    {
        Tag = tag;
        AddCommand = new RelayCommand(() => add(tag));
        var parts = new List<string>();
        if (tag.Lo.HasValue) parts.Add("LO " + tag.Text(tag.Lo.Value));
        if (tag.Hi.HasValue) parts.Add("HI " + tag.Text(tag.Hi.Value));
        if (tag.HiHi.HasValue) parts.Add("HH " + tag.Text(tag.HiHi.Value));
        LimitText = parts.Count == 0 ? "NO LIMITS" : string.Join("  ", parts);
    }

    public Tag Tag { get; }
    public string Id => Tag.Id;
    public string Description => Tag.Description;
    public string Unit => Tag.Unit;
    public string LimitText { get; }
    public IRelayCommand AddCommand { get; }
    [ObservableProperty] public partial string ValueText { get; set; } = "";
    [ObservableProperty] public partial IBrush ValueBrush { get; set; } = Pal.Ink;
    [ObservableProperty] public partial IList<double> Spark { get; set; } = new List<double> { 0, 0 };
    [ObservableProperty] public partial string RangeText { get; set; } = "";
}

public partial class HealthItem : ObservableObject
{
    public HealthItem(string label) => Label = label;
    public string Label { get; }
    [ObservableProperty] public partial double Value { get; set; }
    [ObservableProperty] public partial string Text { get; set; } = "";
    [ObservableProperty] public partial IBrush Brush { get; set; } = Pal.Blue;
}

public sealed class HistoryRow
{
    public required string Time { get; init; }
    public required string Text { get; init; }
    public required IBrush Brush { get; init; }
}

public partial class InspectorViewModel : ObservableObject
{
    private readonly ConsoleContext _ctx;
    private readonly Action<Tag> _add;
    private long _historyVersion = -1, _historyStep = -1;

    public InspectorViewModel(ConsoleContext ctx, Action<Tag> addToHistorian)
    {
        _ctx = ctx;
        _add = addToHistorian;
        Health.Add(new HealthItem("CONDITION INDEX"));
        Health.Add(new HealthItem("SIGNAL QUALITY"));
        Health.Add(new HealthItem("DUTY"));
    }

    public ObservableCollection<MeasureRow> Measures { get; } = new();
    public ObservableCollection<HealthItem> Health { get; } = new();
    public ObservableCollection<SpecItem> Specs { get; } = new();
    public ObservableCollection<MaintenanceRecord> Maintenance { get; } = new();
    public ObservableCollection<HistoryRow> History { get; } = new();

    [ObservableProperty] public partial bool HasSelection { get; set; }
    [ObservableProperty] public partial bool NoSelection { get; set; } = true;
    [ObservableProperty] public partial string Id { get; set; } = "";
    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string AreaText { get; set; } = "";
    [ObservableProperty] public partial string StateText { get; set; } = "";
    [ObservableProperty] public partial IBrush StateBrush { get; set; } = Pal.Blue;
    [ObservableProperty] public partial string RunHoursText { get; set; } = "";
    [ObservableProperty] public partial string AlarmText { get; set; } = "";
    [ObservableProperty] public partial IBrush AlarmBrush { get; set; } = Pal.Ink2;

    public void OnSelection()
    {
        var e = _ctx.Selected;
        HasSelection = e != null;
        NoSelection = e == null;
        Measures.Clear();
        Specs.Clear();
        Maintenance.Clear();
        History.Clear();
        _historyVersion = -1;
        if (e == null) return;
        Id = e.Id;
        Name = e.Name.ToUpperInvariant();
        AreaText = e.Area.Id + "  " + e.Area.Name;
        foreach (var t in e.Tags.Where(t => !t.Hidden)) Measures.Add(new MeasureRow(t, _add));
        foreach (var s in e.Specs) Specs.Add(s);
        foreach (var m in e.Maintenance) Maintenance.Add(m);
        Refresh();
    }

    public void Refresh()
    {
        var e = _ctx.Selected;
        if (e == null) return;
        var st = _ctx.State(e);
        StateText = Fmt.StateText(st);
        StateBrush = Fmt.StateBrush(st);
        RunHoursText = Fmt.Vol(e.RunHours) + " h";
        if (_ctx.TryAlarm(e, out var sev, out bool un))
        {
            AlarmText = (sev == Severity.Critical ? "CRITICAL ALARM" : sev == Severity.Warning ? "WARNING" : "ADVISORY") + (un ? "  UNACKNOWLEDGED" : "  ACKNOWLEDGED");
            AlarmBrush = Pal.Sev(sev);
        }
        else
        {
            AlarmText = "NO ACTIVE ALARMS";
            AlarmBrush = Pal.Ink2;
        }

        int good = 0;
        foreach (var m in Measures)
        {
            double v = _ctx.V(m.Tag);
            if (!double.IsNaN(v)) good++;
            m.ValueText = m.Tag.Text(v);
            m.ValueBrush = Fmt.Limit(_ctx.Limit(m.Tag));
            // the last hour, sampled once a minute
            var pts = new List<double>(62);
            double lo = double.MaxValue, hi = double.MinValue;
            for (long s = _ctx.ViewStep - 180; s <= _ctx.ViewStep; s += 3)
            {
                double x = _ctx.Sim.ValueAt(m.Tag, s);
                if (double.IsNaN(x)) continue;
                pts.Add(x);
                lo = Math.Min(lo, x);
                hi = Math.Max(hi, x);
            }
            if (pts.Count < 2) { pts.Clear(); pts.Add(0); pts.Add(0); m.RangeText = "NO DATA"; }
            else m.RangeText = m.Tag.Text(lo) + " .. " + m.Tag.Text(hi);
            m.Spark = pts;
        }

        Health[0].Value = e.Health;
        Health[0].Text = Fmt.N(e.Health) + " %";
        Health[0].Brush = e.Health < 72 ? Pal.Amber : Pal.Blue;
        double q = Measures.Count == 0 ? 100 : 100.0 * good / Measures.Count;
        Health[1].Value = q;
        Health[1].Text = good + " / " + Measures.Count + " GOOD";
        Health[1].Brush = q < 99 ? Pal.Amber : Pal.Blue;
        double duty = e.Tank != null ? Math.Clamp(_ctx.V(e.Tank.LevelTag), 0, 100) : _ctx.Run(e) * 100;
        if (double.IsNaN(duty)) duty = 0;
        Health[2].Value = duty;
        Health[2].Text = e.Tank != null ? Fmt.N(duty, "0.0") + " % FULL" : Fmt.N(duty) + " % LOAD";
        Health[2].Brush = Pal.Ink2;

        if (_historyVersion != _ctx.Sim.EventVersion || _historyStep != _ctx.ViewStep && _ctx.Replay)
        {
            _historyVersion = _ctx.Sim.EventVersion;
            _historyStep = _ctx.ViewStep;
            History.Clear();
            for (int i = _ctx.Sim.Events.Count - 1; i >= 0 && History.Count < 10; i--)
            {
                var ev = _ctx.Sim.Events[i];
                if (ev.Equipment != e || ev.Step > _ctx.ViewStep) continue;
                History.Add(new HistoryRow { Time = Fmt.T(_ctx.Sim.TimeAt(ev.Step)), Text = ev.Message, Brush = Pal.Sev(ev.Severity) });
            }
            if (History.Count == 0)
                History.Add(new HistoryRow { Time = "--:--:--", Text = "No events recorded in the retained history", Brush = Pal.Ink3 });
        }
    }
}

// ---------------------------------------------------------------------------------------------- tank farm

public partial class TankRow : ObservableObject
{
    public TankRow(Equipment e, Action<Equipment> select)
    {
        Equipment = e;
        SelectCommand = new RelayCommand(() => select(e));
    }

    public Equipment Equipment { get; }
    public string Id => Equipment.Id;
    public string Product => Equipment.Tank!.Product;
    public IBrush ProductBrush => Pal.Product(Equipment.Tank!.Fluid);
    public string CapacityText => Fmt.Vol(Equipment.Tank!.Capacity);
    public IRelayCommand SelectCommand { get; }
    [ObservableProperty] public partial double Level { get; set; }
    [ObservableProperty] public partial string LevelText { get; set; } = "";
    [ObservableProperty] public partial IBrush LevelBrush { get; set; } = Pal.Ink;
    [ObservableProperty] public partial string VolumeText { get; set; } = "";
    [ObservableProperty] public partial string UllageText { get; set; } = "";
    [ObservableProperty] public partial string FlowText { get; set; } = "";
    [ObservableProperty] public partial string StatusText { get; set; } = "";
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public partial class TankFarmViewModel : ObservableObject
{
    private readonly ConsoleContext _ctx;

    public TankFarmViewModel(ConsoleContext ctx, Action<Equipment> select)
    {
        _ctx = ctx;
        foreach (var e in ctx.Plant.Equipment.Where(e => e.Tank != null).OrderBy(e => e.Id))
            Rows.Add(new TankRow(e, select));
        TrendShared = new TrendShared { RangeSteps = 540, ShowCursors = false };
        Trend = new TrendPane(ctx, TrendShared, "STORAGE LEVEL TRENDS");
        Trend.Set(new[] { "LI-701", "LI-702", "LI-706", "LI-707", "LI-708" }.Select(id => ctx.Plant.Tag[id]));
        Views = new ObservableCollection<Option>
        {
            new("ILLUSTRATED", o => SetView(o)) { IsActive = true },
            new("COMPARATIVE", o => SetView(o))
        };
    }

    public ObservableCollection<TankRow> Rows { get; } = new();
    public ObservableCollection<Option> Views { get; }
    public TrendShared TrendShared { get; }
    public TrendPane Trend { get; }

    [ObservableProperty] public partial bool Illustrated { get; set; } = true;
    [ObservableProperty] public partial bool Comparative { get; set; }
    [ObservableProperty] public partial string TotalText { get; set; } = "";
    [ObservableProperty] public partial string MovementText { get; set; } = "";
    [ObservableProperty] public partial IList<BarPoint> Bars { get; set; } = new List<BarPoint>();
    [ObservableProperty] public partial string TrendTitle { get; set; } = "LEVEL TRENDS  3 H";

    private void SetView(Option o)
    {
        foreach (var v in Views) v.IsActive = v == o;
        Illustrated = o == Views[0];
        Comparative = !Illustrated;
    }

    public void OnSelection()
    {
        var e = _ctx.Selected;
        foreach (var r in Rows) r.IsSelected = r.Equipment == e;
        if (e?.Tank == null) return;
        // trend the selected tank with the others holding the same product class
        var same = Rows.Where(r => r.Equipment.Tank!.Fluid == e.Tank.Fluid).Select(r => r.Equipment.Tank!.LevelTag).ToList();
        var tags = new List<Tag> { e.Tank.LevelTag };
        tags.AddRange(same.Where(t => t != e.Tank.LevelTag));
        if (tags.Count < 2)
            tags.AddRange(new[] { "LI-701", "LI-707" }.Select(id => _ctx.Plant.Tag[id]).Where(t => !tags.Contains(t)));
        Trend.Set(tags);
    }

    public void Refresh()
    {
        double total = 0, cap = 0, tin = 0, tout = 0;
        var byProduct = new Dictionary<string, (double V, IBrush B)>();
        foreach (var r in Rows)
        {
            var k = r.Equipment.Tank!;
            double lv = _ctx.V(k.LevelTag);
            bool stale = double.IsNaN(lv);
            if (stale) lv = k.Level * 100;
            double vol = k.Capacity * lv / 100;
            double fin = _ctx.V(k.InTag), fout = _ctx.V(k.OutTag);
            if (double.IsNaN(fin)) fin = 0;
            if (double.IsNaN(fout)) fout = 0;
            r.Level = lv;
            r.LevelText = stale ? "-----" : Fmt.N(lv, "0.0");
            r.LevelBrush = stale ? Pal.Ink3 : Fmt.Limit(_ctx.Limit(k.LevelTag));
            r.VolumeText = Fmt.Vol(vol);
            r.UllageText = Fmt.Vol(k.Capacity - vol);
            r.FlowText = (fin >= 0.5 ? "+" + Fmt.N(fin) : "0") + " / " + (fout >= 0.5 ? "-" + Fmt.N(fout) : "0");
            r.StatusText = fin > 1 && fout > 1 ? "RECV + FEED" : fin > 1 ? "FILLING" : fout > 1 ? "DISPATCH" : "STATIC";
            total += vol; cap += k.Capacity; tin += fin; tout += fout;
            byProduct[k.Product] = byProduct.TryGetValue(k.Product, out var cur) ? (cur.V + vol, cur.B) : (vol, Pal.Product(k.Fluid));
        }
        TotalText = Fmt.Vol(total) + " m³ OF " + Fmt.Vol(cap) + " m³  (" + Fmt.N(total / cap * 100, "0.0") + " %)";
        MovementText = "RECEIPTS " + Fmt.Vol(tin) + "   DISPATCH " + Fmt.Vol(tout) + " m³/h";
        Bars = byProduct.Select(p => new BarPoint(p.Key, Math.Round(p.Value.V), p.Value.B)).ToList();
        Trend.Refresh();
    }
}

// ---------------------------------------------------------------------------------------------- flows

public partial class FlowRow : ObservableObject
{
    public FlowRow(string stream) => Stream = stream;
    public string Stream { get; }
    [ObservableProperty] public partial string ValueText { get; set; } = "";
    [ObservableProperty] public partial double Share { get; set; }
}

public partial class FlowsViewModel : ObservableObject
{
    private readonly ConsoleContext _ctx;
    private readonly Dictionary<string, double> _smooth = new();

    public FlowsViewModel(ConsoleContext ctx)
    {
        _ctx = ctx;
        Modes = new ObservableCollection<Option>
        {
            new("MATERIAL  m³/h", o => SetMode(o)) { IsActive = true },
            new("ENERGY  MW", o => SetMode(o))
        };
    }

    public ObservableCollection<Option> Modes { get; }
    public ObservableCollection<FlowRow> Rows { get; } = new();
    [ObservableProperty] public partial bool Material { get; set; } = true;
    [ObservableProperty] public partial IList<FlowLink> Links { get; set; } = new List<FlowLink>();
    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string TotalText { get; set; } = "";

    private void SetMode(Option o)
    {
        foreach (var m in Modes) m.IsActive = m == o;
        Material = o == Modes[0];
        _smooth.Clear();
        Refresh();
    }

    private double V(string id)
    {
        double v = _ctx.V(_ctx.Plant.Tag[id]);
        if (double.IsNaN(v)) v = _ctx.Plant.Tag[id].Base;
        return Math.Max(0, v);
    }

    public void Refresh()
    {
        var raw = new List<(string S, string T, double V)>();
        string unit;
        if (Material)
        {
            unit = "m³/h";
            double crude = V("FI-101"), nap = V("FI-202"), ker = V("FI-203"), dsl = V("FI-204"), res = V("FI-205");
            double vgo = V("FI-302"), vres = V("FI-303"), cgas = V("FI-403"), lpg = V("FI-404"), slurry = V("FI-405");
            double hfeed = Math.Min(V("FI-207"), nap), g95 = Math.Min(V("FI-502"), hfeed);
            raw.Add(("CRUDE STORAGE", "CRUDE DISTILLATION", crude));
            raw.Add(("CRUDE DISTILLATION", "NAPHTHA", nap));
            raw.Add(("CRUDE DISTILLATION", "JET KEROSENE", ker));
            raw.Add(("CRUDE DISTILLATION", "DIESEL", dsl));
            raw.Add(("CRUDE DISTILLATION", "ATM RESIDUE", res));
            raw.Add(("CRUDE DISTILLATION", "GAS + LOSS", Math.Max(1, crude - nap - ker - dsl - res)));
            raw.Add(("ATM RESIDUE", "VACUUM DISTILLATION", res));
            raw.Add(("VACUUM DISTILLATION", "VACUUM GAS OIL", vgo));
            raw.Add(("VACUUM DISTILLATION", "FUEL OIL", vres));
            raw.Add(("VACUUM DISTILLATION", "GAS + LOSS", Math.Max(1, res - vgo - vres)));
            raw.Add(("VACUUM GAS OIL", "CAT CRACKER", vgo));
            raw.Add(("CAT CRACKER", "GASOLINE BLENDSTOCK", cgas));
            raw.Add(("CAT CRACKER", "LPG", lpg));
            raw.Add(("CAT CRACKER", "FUEL OIL", slurry));
            raw.Add(("CAT CRACKER", "COKE + FUEL GAS", Math.Max(1, vgo - cgas - lpg - slurry)));
            raw.Add(("NAPHTHA", "HYDROTREATER", hfeed));
            raw.Add(("NAPHTHA", "NAPHTHA STORAGE", Math.Max(1, nap - hfeed)));
            raw.Add(("HYDROTREATER", "GASOLINE 95", g95));
            raw.Add(("HYDROTREATER", "COKE + FUEL GAS", Math.Max(1, hfeed - g95)));
            Title = "MATERIAL BALANCE  VOLUMETRIC";
        }
        else
        {
            unit = "MW";
            double h1 = V("FI-105") * 0.0105, h3 = V("FI-301") * 0.0105, h5 = V("FI-503") * 0.0105, bl = V("FI-602") * 0.78;
            double power = 6.5 + V("FI-101") * 0.012 + V("FI-601") * 0.0011;
            raw.Add(("FUEL GAS", "CRUDE HEATER H-101", h1));
            raw.Add(("FUEL GAS", "VACUUM HEATER H-301", h3));
            raw.Add(("FUEL GAS", "HYDROTREATER HEATER H-501", h5));
            raw.Add(("FUEL GAS", "BOILER B-601", bl));
            raw.Add(("CRUDE HEATER H-101", "PROCESS HEAT", h1 * 0.86));
            raw.Add(("CRUDE HEATER H-101", "STACK LOSS", h1 * 0.14));
            raw.Add(("VACUUM HEATER H-301", "PROCESS HEAT", h3 * 0.85));
            raw.Add(("VACUUM HEATER H-301", "STACK LOSS", h3 * 0.15));
            raw.Add(("HYDROTREATER HEATER H-501", "PROCESS HEAT", h5 * 0.84));
            raw.Add(("HYDROTREATER HEATER H-501", "STACK LOSS", h5 * 0.16));
            raw.Add(("BOILER B-601", "HP STEAM", bl * 0.89));
            raw.Add(("BOILER B-601", "STACK LOSS", bl * 0.11));
            raw.Add(("HP STEAM", "TURBINE DRIVES", bl * 0.89 * 0.46));
            raw.Add(("HP STEAM", "PROCESS HEAT", bl * 0.89 * 0.38));
            raw.Add(("HP STEAM", "VACUUM EJECTORS", bl * 0.89 * 0.16));
            raw.Add(("POWER IMPORT", "PUMPS + FANS", power * 0.62));
            raw.Add(("POWER IMPORT", "INSTRUMENT AIR + LIGHTING", power * 0.38));
            Title = "ENERGY BALANCE  THERMAL + ELECTRICAL";
        }

        // widths ease towards the new values, so the diagram moves instead of jumping
        var links = new List<FlowLink>(raw.Count);
        foreach (var (s, t, v) in raw)
        {
            string key = s + ">" + t;
            double cur = _smooth.TryGetValue(key, out var old) ? old + (v - old) * 0.3 : v;
            _smooth[key] = cur;
            links.Add(new FlowLink(s, t, Math.Max(0.1, Math.Round(cur, 1))));
        }
        double total = Material ? links[0].Value : links.Where(l => l.Source is "FUEL GAS" or "POWER IMPORT").Sum(l => l.Value);

        bool same = links.Count == Links.Count;
        for (int i = 0; same && i < links.Count; i++)
            same = links[i].Value == Links[i].Value && links[i].Source == Links[i].Source && links[i].Target == Links[i].Target;
        if (same && Rows.Count == links.Count) return;

        if (Rows.Count != links.Count || Rows.Count > 0 && Rows[0].Stream != links[0].Source + "  >  " + links[0].Target)
        {
            Rows.Clear();
            foreach (var l in links) Rows.Add(new FlowRow(l.Source + "  >  " + l.Target));
        }
        for (int i = 0; i < links.Count; i++)
        {
            Rows[i].ValueText = Fmt.N(links[i].Value, "0.0") + " " + unit;
            Rows[i].Share = total <= 0 ? 0 : Math.Clamp(links[i].Value / total * 100, 0, 100);
        }
        Links = links;
        TotalText = (Material ? "CRUDE CHARGE " : "TOTAL INPUT ") + Fmt.N(total, "0.0") + " " + unit;
    }
}
