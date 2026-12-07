using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using TheatreOps.Models;

namespace TheatreOps.Controls;

/// <summary>
/// Availability matrix: one row per device, one 15-minute cell per column from 07:00 to 21:00,
/// grouped by device type. Cells are coloured by state; double bookings and bookings that
/// fall inside a maintenance window are marked as conflicts.
/// </summary>
public sealed class EquipmentMatrix : Control
{
    public static readonly StyledProperty<Hospital?> HospitalProperty = AvaloniaProperty.Register<EquipmentMatrix, Hospital?>(nameof(Hospital));
    public static readonly StyledProperty<double> NowProperty = AvaloniaProperty.Register<EquipmentMatrix, double>(nameof(Now));
    public static readonly StyledProperty<EquipmentKind?> KindFilterProperty = AvaloniaProperty.Register<EquipmentMatrix, EquipmentKind?>(nameof(KindFilter));
    public static readonly StyledProperty<EquipmentItem?> SelectedEquipmentProperty = AvaloniaProperty.Register<EquipmentMatrix, EquipmentItem?>(nameof(SelectedEquipment));
    public static readonly StyledProperty<ICommand?> SelectCommandProperty = AvaloniaProperty.Register<EquipmentMatrix, ICommand?>(nameof(SelectCommand));
    public static readonly StyledProperty<bool> IsLargeProperty = AvaloniaProperty.Register<EquipmentMatrix, bool>(nameof(IsLarge));

    public Hospital? Hospital { get => GetValue(HospitalProperty); set => SetValue(HospitalProperty, value); }
    public double Now { get => GetValue(NowProperty); set => SetValue(NowProperty, value); }
    public EquipmentKind? KindFilter { get => GetValue(KindFilterProperty); set => SetValue(KindFilterProperty, value); }
    public EquipmentItem? SelectedEquipment { get => GetValue(SelectedEquipmentProperty); set => SetValue(SelectedEquipmentProperty, value); }
    public ICommand? SelectCommand { get => GetValue(SelectCommandProperty); set => SetValue(SelectCommandProperty, value); }
    /// <summary>Wallboard mode: larger type, no hover read-out.</summary>
    public bool IsLarge { get => GetValue(IsLargeProperty); set => SetValue(IsLargeProperty, value); }

    static EquipmentMatrix()
    {
        AffectsRender<EquipmentMatrix>(SelectedEquipmentProperty);
        AffectsMeasure<EquipmentMatrix>(KindFilterProperty, HospitalProperty, IsLargeProperty);
        FocusableProperty.OverrideDefaultValue<EquipmentMatrix>(true);
    }

    private const double Slot = 15;
    private const int Slots = (int)((Models.Hospital.DayEnd - Models.Hospital.DayStart) / Slot);
    private const double MinCell = 9;

    private double RowH => IsLarge ? 26 : 22;
    private double GroupH => IsLarge ? 28 : 24;
    private const double HeaderH = 30;

    private readonly List<(EquipmentItem? Item, EquipmentKind Kind, double Y)> _rows = new();
    private double _label = 150;
    private double _cell = 12;
    private Point? _hover;
    private bool _frameRequested;

    private ScrollViewer? _viewport;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _viewport = this.FindAncestorOfType<ScrollViewer>();
        if (_viewport != null) _viewport.SizeChanged += OnViewportSizeChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_viewport != null) _viewport.SizeChanged -= OnViewportSizeChanged;
        _viewport = null;
    }

    private void OnViewportSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 0.5) InvalidateMeasure();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == NowProperty)
        {
            if (_frameRequested || !IsEffectivelyVisible) return;
            var top = TopLevel.GetTopLevel(this);
            if (top == null) { InvalidateVisual(); return; }
            _frameRequested = true;
            top.RequestAnimationFrame(_ => { _frameRequested = false; InvalidateVisual(); });
        }
    }

    private IEnumerable<EquipmentItem> Items()
    {
        var h = Hospital;
        if (h == null) return Array.Empty<EquipmentItem>();
        return h.Equipment.Where(e => KindFilter == null || e.Kind == KindFilter).OrderBy(e => e.Kind).ThenBy(e => e.Id);
    }

    private double _measuredAvail;

    private double LabelWidth(double width) => width < 560 ? 96 : IsLarge ? 210 : 160;

    protected override Size MeasureOverride(Size availableSize)
    {
        _rows.Clear();
        var y = HeaderH;
        EquipmentKind? last = null;
        foreach (var e in Items())
        {
            if (last != e.Kind)
            {
                _rows.Add((null, e.Kind, y));
                y += GroupH;
                last = e.Kind;
            }
            _rows.Add((e, e.Kind, y));
            y += RowH;
        }
        var avail = availableSize.Width;
        if (double.IsInfinity(avail)) avail = _viewport?.Bounds.Width is > 0 and var vw ? vw : 1100;
        _measuredAvail = avail;
        var label = LabelWidth(avail);
        var width = Math.Max(avail, label + Slots * MinCell);
        return new Size(width, y + 8);
    }

    public override void Render(DrawingContext dc)
    {
        var h = Hospital;
        var size = Bounds.Size;
        if (h == null || size.Width < 50) return;
        _label = LabelWidth(_measuredAvail > 0 ? _measuredAvail : size.Width);
        _cell = Math.Max(MinCell, (size.Width - _label - 4) / Slots);
        var now = Now;
        var large = IsLarge;
        var fs = large ? 13 : 11;

        dc.FillRectangle(Palette.PaperBrush, new Rect(size));

        // Hour ruler
        for (var i = 0; i <= Slots; i++)
        {
            var x = _label + i * _cell;
            var minute = Models.Hospital.DayStart + i * Slot;
            var isHour = Math.Abs(minute % 60) < 0.01;
            if (isHour && i < Slots)
            {
                var every = _cell < 11 ? 2 : 1;
                if (((int)(minute / 60)) % every == 0)
                    Draw.TextAt(dc, Clock.Format(minute), x + 2, 8, fs, Palette.Muted, FontWeight.SemiBold, display: true);
            }
            dc.DrawLine(Draw.Pen(isHour ? Palette.Rule : Palette.RuleFaint, isHour ? 1 : 0.5), new Point(x, HeaderH - (isHour ? 6 : 2)), new Point(x, size.Height));
        }
        dc.DrawLine(Draw.Pen(Palette.Cobalt, 1.4), new Point(0, HeaderH - 0.5), new Point(size.Width, HeaderH - 0.5));

        EquipmentItem? hoverItem = null;
        var hoverSlot = -1;
        if (_hover is { } hp)
        {
            var row = _rows.FirstOrDefault(r => r.Item != null && hp.Y >= r.Y && hp.Y < r.Y + RowH);
            hoverItem = row.Item;
            if (hp.X >= _label) hoverSlot = (int)((hp.X - _label) / _cell);
        }

        foreach (var (item, kind, y) in _rows)
        {
            if (item == null)
            {
                Draw.Fill(dc, new Rect(0, y, size.Width, GroupH), Palette.CornflowerLight);
                var count = h.Equipment.Count(e => e.Kind == kind);
                var avail = h.Equipment.Count(e => e.Kind == kind && h.EquipmentStateAt(e, now, now) == EquipmentState.Available);
                Draw.TextAt(dc, EquipmentCatalog.Label(kind).ToUpperInvariant(), 10, y + (GroupH - fs - 4) / 2, fs, Palette.Cobalt, FontWeight.Bold, maxWidth: _label + 200);
                Draw.TextAt(dc, $"{avail} of {count} free now", size.Width - 10, y + (GroupH - fs - 4) / 2, fs, Palette.Muted, FontWeight.Normal, align: TextAlignment.Right);
                continue;
            }

            var selected = item == SelectedEquipment;
            var hovered = item == hoverItem;
            if (selected) Draw.Fill(dc, new Rect(0, y, size.Width, RowH), Palette.Cornflower);
            else if (hovered) Draw.Fill(dc, new Rect(0, y, size.Width, RowH), Palette.WithAlpha(Palette.Cornflower, 0.5));

            var conflicted = h.EquipmentConflicted(item);
            Draw.TextAt(dc, item.Id, 10, y + (RowH - fs - 3) / 2, fs + 1, conflicted ? Palette.Alert : Palette.Ink, FontWeight.Bold, display: true);
            if (_label > 120)
                Draw.TextAt(dc, item.Model, 68, y + (RowH - fs - 2) / 2, fs - 1, Palette.Muted, maxWidth: _label - 74);

            // Cells
            for (var i = 0; i < Slots; i++)
            {
                var t = Models.Hospital.DayStart + i * Slot + Slot / 2;
                var state = h.EquipmentStateAt(item, t, now);
                var r = new Rect(_label + i * _cell + 0.5, y + 3, _cell - 1, RowH - 6);
                var c = Palette.EquipmentStateColor(state);
                if (state == EquipmentState.Available)
                    Draw.Fill(dc, r, t < now ? Palette.Paper : Palette.WithAlpha(Palette.Cornflower, 0.35));
                else
                    Draw.Fill(dc, r, t < now ? Palette.Mix(c, Palette.Paper, 0.35) : c);
                if (state == EquipmentState.Maintenance) Draw.Hatch(dc, r, Palette.WithAlpha(Palette.Paper, 0.8), 4, 1);
                if (state == EquipmentState.Cleaning) Draw.Dots(dc, r, Palette.WithAlpha(Palette.Paper, 0.9), 4);

                var bookings = item.Reservations.Count(p => t >= p.EffectiveStart && t < p.SurgeryEnd + item.ReprocessMinutes);
                var outage = item.Outages.Any(o => t >= o.Start && t < o.End);
                if (bookings > 1 || (bookings > 0 && outage))
                {
                    dc.DrawRectangle(null, Draw.Pen(Palette.Alert, 1.6), r.Deflate(0.6));
                    dc.DrawLine(Draw.Pen(Palette.Alert, 1.2), r.TopLeft, r.BottomRight);
                }
            }

            // Booking labels (procedure IDs) when cells are wide enough.
            if (_cell >= 14)
                foreach (var p in item.Reservations)
                {
                    var x0 = _label + (p.EffectiveStart - Models.Hospital.DayStart) / Slot * _cell;
                    var x1 = _label + (p.SurgeryEnd - Models.Hospital.DayStart) / Slot * _cell;
                    if (x1 - x0 > 46)
                        Draw.TextAt(dc, $"T{p.Theatre.Code}", x0 + 4, y + (RowH - fs) / 2 - 1, fs - 1, Palette.Paper, FontWeight.Bold, maxWidth: x1 - x0 - 6);
                }

            dc.DrawLine(Draw.Pen(Palette.RuleFaint, 0.6), new Point(0, y + RowH), new Point(size.Width, y + RowH));
            if (selected) Draw.Fill(dc, new Rect(0, y, 4, RowH), Palette.Cobalt);
        }

        // Now line
        var nx = _label + (now - Models.Hospital.DayStart) / Slot * _cell;
        if (nx >= _label && nx <= size.Width)
        {
            dc.DrawLine(Draw.Pen(Palette.Apricot, 2), new Point(nx, HeaderH - 4), new Point(nx, size.Height));
            var label = Clock.Format(now);
            var ft = Draw.Text(label, fs, Palette.Paper, FontWeight.Bold, true);
            var pill = new Rect(nx - ft.Width / 2 - 6, 4, ft.Width + 12, fs + 8);
            if (pill.Right > size.Width) pill = pill.Translate(new Vector(size.Width - pill.Right, 0));
            dc.DrawRectangle(Palette.ApricotBrush, null, pill, 3, 3);
            dc.DrawText(ft, new Point(pill.X + 6, pill.Y + 3));
        }

        // Hover read-out
        if (!large && hoverItem != null && hoverSlot >= 0 && hoverSlot < Slots)
        {
            var t = Models.Hospital.DayStart + hoverSlot * Slot + Slot / 2;
            var state = h.EquipmentStateAt(hoverItem, t, now);
            var p = hoverItem.Reservations.FirstOrDefault(r => t >= r.EffectiveStart && t < r.SurgeryEnd + hoverItem.ReprocessMinutes);
            var o = hoverItem.Outages.FirstOrDefault(x => t >= x.Start && t < x.End);
            var text = $"{hoverItem.Id} · {Clock.Format(t - Slot / 2)} · {Palette.EquipmentStateLabel(state)}"
                       + (p != null ? $" · {p.Id} {p.Theatre.Name}" : "")
                       + (o != default ? $" · {o.Reason}" : "");
            var ft = Draw.Text(text, 11, Palette.Paper, FontWeight.Bold);
            var row = _rows.First(r => r.Item == hoverItem);
            var x = Math.Clamp(_label + hoverSlot * _cell, 4, Math.Max(4, size.Width - ft.Width - 20));
            var yy = row.Y - 24 < HeaderH ? row.Y + RowH + 2 : row.Y - 24;
            dc.DrawRectangle(Palette.InkBrush, null, new Rect(x, yy, ft.Width + 14, 22), 3, 3);
            dc.DrawText(ft, new Point(x + 7, yy + 4));
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _hover = e.GetPosition(this);
        Cursor = new Cursor(StandardCursorType.Hand);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = null;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pt = e.GetPosition(this);
        var row = _rows.FirstOrDefault(r => r.Item != null && pt.Y >= r.Y && pt.Y < r.Y + RowH);
        if (row.Item != null && SelectCommand?.CanExecute(row.Item) == true)
        {
            SelectCommand.Execute(row.Item);
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var items = _rows.Where(r => r.Item != null).Select(r => r.Item!).ToList();
        if (items.Count == 0) return;
        var i = SelectedEquipment == null ? -1 : items.IndexOf(SelectedEquipment);
        var next = e.Key switch { Key.Down => Math.Min(items.Count - 1, i + 1), Key.Up => Math.Max(0, i - 1), _ => -2 };
        if (next >= 0 && SelectCommand?.CanExecute(items[next]) == true)
        {
            SelectCommand.Execute(items[next]);
            e.Handled = true;
        }
    }
}
