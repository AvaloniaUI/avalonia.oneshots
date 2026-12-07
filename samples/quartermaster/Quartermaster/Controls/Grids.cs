using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Quartermaster.Drawing;
using Quartermaster.Models;

namespace Quartermaster.Controls;

public sealed record UnitSection(EquipCategory Category, IReadOnlyList<Asset> Assets);

/// <summary>
/// The availability overview: one waffle block per equipment category in which every unit is a single asset,
/// coloured by its administrative condition and selectable.
/// </summary>
public class AssetUnitGrid : Control
{
    public static readonly StyledProperty<IReadOnlyList<UnitSection>?> SectionsProperty =
        AvaloniaProperty.Register<AssetUnitGrid, IReadOnlyList<UnitSection>?>(nameof(Sections));
    public static readonly StyledProperty<bool> ByConditionProperty = AvaloniaProperty.Register<AssetUnitGrid, bool>(nameof(ByCondition));
    public static readonly StyledProperty<bool> SilhouettesProperty = AvaloniaProperty.Register<AssetUnitGrid, bool>(nameof(Silhouettes));
    public static readonly StyledProperty<int> HighlightProperty = AvaloniaProperty.Register<AssetUnitGrid, int>(nameof(Highlight), -1);
    public static readonly StyledProperty<ICommand?> CommandProperty = AvaloniaProperty.Register<AssetUnitGrid, ICommand?>(nameof(Command));

    readonly List<(Rect R, Asset A)> _units = new();
    readonly List<(Rect R, UnitSection S)> _blocks = new();
    Asset? _hover, _pressed;
    double _laidOutFor = -1;

    static AssetUnitGrid()
    {
        AffectsRender<AssetUnitGrid>(SectionsProperty, ByConditionProperty, SilhouettesProperty, HighlightProperty);
        AffectsMeasure<AssetUnitGrid>(SectionsProperty, SilhouettesProperty);
    }

    public IReadOnlyList<UnitSection>? Sections { get => GetValue(SectionsProperty); set => SetValue(SectionsProperty, value); }
    public bool ByCondition { get => GetValue(ByConditionProperty); set => SetValue(ByConditionProperty, value); }
    public bool Silhouettes { get => GetValue(SilhouettesProperty); set => SetValue(SilhouettesProperty, value); }
    public int Highlight { get => GetValue(HighlightProperty); set => SetValue(HighlightProperty, value); }
    public ICommand? Command { get => GetValue(CommandProperty); set => SetValue(CommandProperty, value); }

    const double Head = 64, Gap = 3;

    double Layout(double width)
    {
        _units.Clear();
        _blocks.Clear();
        var secs = Sections;
        if (secs == null || width < 40) return 0;
        bool sil = Silhouettes;
        int cols = sil ? 5 : 10;
        // blocks share the row evenly, so the units grow to use the width that is there
        const double blockGap = 18;
        int perRow = Math.Clamp((int)((width + blockGap) / (sil ? 300 : 280)), 1, Math.Max(1, secs.Count));
        double blockW = Math.Min(430, (width - (perRow - 1) * blockGap) / perRow);
        double uw = (blockW - 8 - (cols - 1) * Gap) / cols, uh = sil ? uw * .5 : uw;
        double x = 0, y = 0, rowH = 0;
        foreach (var s in secs)
        {
            int rows = Math.Max(1, (int)Math.Ceiling(s.Assets.Count / (double)cols));
            double bh = Head + rows * (uh + Gap) + 10;
            if (x > 0 && x + blockW > width + .5) { x = 0; y += rowH + 14; rowH = 0; }
            _blocks.Add((new Rect(x, y, blockW, bh), s));
            for (int i = 0; i < s.Assets.Count; i++)
                _units.Add((new Rect(x + 4 + (i % cols) * (uw + Gap), y + Head + (i / cols) * (uh + Gap), uw, uh), s.Assets[i]));
            rowH = Math.Max(rowH, bh);
            x += blockW + blockGap;
        }
        _laidOutFor = width;
        return y + rowH;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double w = double.IsInfinity(availableSize.Width) ? 900 : availableSize.Width;
        return new Size(w, Layout(w) + 2);
    }

    Asset? Hit(Point p)
    {
        foreach (var (r, a) in _units)
            if (r.Inflate(1.5).Contains(p)) return a;
        return null;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var h = Hit(e.GetPosition(this));
        if (h == _hover) return;
        _hover = h;
        Cursor = h != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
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
        _pressed = Hit(e.GetPosition(this));
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var a = Hit(e.GetPosition(this));
        if (a != null && a == _pressed && Command?.CanExecute(a) == true) Command.Execute(a);
        _pressed = null;
        InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        if (Math.Abs(_laidOutFor - Bounds.Width) > .5) Layout(Bounds.Width);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        bool sil = Silhouettes, cond = ByCondition;
        int hl = Highlight;
        foreach (var (r, s) in _blocks)
        {
            int avail = s.Assets.Count(a => a.Status == AdminStatus.Available);
            Stencil.Draw(dc, Catalog.CatShort(s.Category), r.X + 4, r.Y, 19, Ink.Charcoal);
            dc.Text($"{Catalog.CatCode(s.Category)} · {s.Assets.Count} UNITS", r.X + 4, r.Y + 25, Ink.MonoReg, 10, Ink.Muted);
            dc.Text($"{(s.Assets.Count == 0 ? 0 : 100.0 * avail / s.Assets.Count):0}%", r.Right - 4, r.Y - 3, Ink.CondSemi, 26, Ink.Olive, 1);
            dc.Text("AVAILABLE", r.Right - 4, r.Y + 25, Ink.MonoReg, 9, Ink.Muted, 1);
            // proportion bar by administrative condition
            double bx = r.X + 4, bw = r.Width - 8;
            foreach (var st in Catalog.Statuses)
            {
                int n = s.Assets.Count(a => a.Status == st);
                double seg = s.Assets.Count == 0 ? 0 : bw * n / s.Assets.Count;
                dc.DrawRectangle(Ink.Status(st), null, new Rect(bx, r.Y + 42, seg, 6));
                bx += seg;
            }
            dc.DrawLine(Ink.Pen(Ink.Olive, 1), new Point(r.X, r.Y + 54.5), new Point(r.Right, r.Y + 54.5));
        }
        foreach (var (r, a) in _units)
        {
            var st = a.Status;
            var fill = cond ? Ink.Grade(a.Grade) : Ink.Status(st);
            bool dim = hl >= 0 && (int)st != hl;
            var rr = a == _pressed ? r.Deflate(1.5) : r;
            using (dc.PushOpacity(dim ? .2 : 1))
            {
                if (sil)
                {
                    double sc = Math.Min(rr.Width / (a.Model.Length + .3), rr.Height / (EquipmentArt.DrawnHeight(a.Model) + .15));
                    EquipmentArt.Draw(new Art(dc, sc, rr.X + (rr.Width - a.Model.Length * sc) / 2, rr.Bottom - 1, ArtMode.Silhouette, a.Category, fill), a.Model);
                }
                else
                {
                    dc.DrawRectangle(fill, null, rr);
                    if (st == AdminStatus.AwaitingParts && !cond)
                        dc.DrawLine(Ink.Pen(Ink.B("#90F6F1DF"), 1.5), new Point(rr.X + 3, rr.Bottom - 3), new Point(rr.Right - 3, rr.Y + 3));
                }
            }
            if (a == _hover) dc.DrawRectangle(null, Ink.Pen(Ink.Charcoal, 2), r.Inflate(1.5));
        }
        if (_hover != null)
        {
            var r = _units.First(u => u.A == _hover).R;
            string l1 = $"{_hover.Id} · {_hover.Model.Code}", l2 = $"{Catalog.StatusShort(_hover.Status)} · GRADE {_hover.Grade} · {_hover.Facility.Code}";
            double tw = Math.Max(Ink.Ft(l1, Ink.MonoSemi, 11, Ink.White).Width, Ink.Ft(l2, Ink.MonoReg, 10, Ink.White).Width) + 14;
            double tx = Math.Clamp(r.X + r.Width / 2 - tw / 2, 0, Math.Max(0, Bounds.Width - tw));
            double ty = r.Y - 38 < 0 ? r.Bottom + 5 : r.Y - 38;
            dc.DrawRectangle(Ink.Charcoal, null, new Rect(tx, ty, tw, 33));
            dc.Text(l1, tx + 7, ty + 3, Ink.MonoSemi, 11, Ink.White);
            dc.Text(l2, tx + 7, ty + 17, Ink.MonoReg, 10, Ink.Sand);
        }
    }
}

/// <summary>
/// The condition matrix: one row per asset, one cell per subsystem, coloured by its assessed condition.
/// Rows that are plain strings are group headings.
/// </summary>
public class ConditionMatrix : Control
{
    public static readonly StyledProperty<IReadOnlyList<object>?> RowsProperty =
        AvaloniaProperty.Register<ConditionMatrix, IReadOnlyList<object>?>(nameof(Rows));
    public static readonly StyledProperty<ICommand?> CommandProperty = AvaloniaProperty.Register<ConditionMatrix, ICommand?>(nameof(Command));
    public static readonly StyledProperty<ICommand?> PickCommandProperty = AvaloniaProperty.Register<ConditionMatrix, ICommand?>(nameof(PickCommand));
    public static readonly StyledProperty<ICollection<Asset>?> PickedProperty = AvaloniaProperty.Register<ConditionMatrix, ICollection<Asset>?>(nameof(Picked));
    public static readonly StyledProperty<int> RevisionProperty = AvaloniaProperty.Register<ConditionMatrix, int>(nameof(Revision));

    const double RowH = 21, HeadH = 30;
    int _hoverRow = -1, _hoverCol = -1;

    static ConditionMatrix()
    {
        AffectsRender<ConditionMatrix>(RowsProperty, PickedProperty, RevisionProperty);
        AffectsMeasure<ConditionMatrix>(RowsProperty);
    }

    public IReadOnlyList<object>? Rows { get => GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
    public ICommand? Command { get => GetValue(CommandProperty); set => SetValue(CommandProperty, value); }
    public ICommand? PickCommand { get => GetValue(PickCommandProperty); set => SetValue(PickCommandProperty, value); }
    public ICollection<Asset>? Picked { get => GetValue(PickedProperty); set => SetValue(PickedProperty, value); }
    public int Revision { get => GetValue(RevisionProperty); set => SetValue(RevisionProperty, value); }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 900 : availableSize.Width, HeadH + (Rows?.Count ?? 0) * RowH + 2);

    // column geometry depends on the width available
    (double id, double model, double grade, double cells, double cellW, double status) Cols()
    {
        double w = Bounds.Width;
        bool wide = w >= 760, mid = w >= 520;
        double id = 24, model = id + 78, grade = model + (wide ? 190 : mid ? 96 : 0);
        double cells = grade + 62, status = wide ? 116 : 0;
        double cellW = Math.Max(14, (w - cells - status - 2) / 8);
        return (id, model, grade, cells, cellW, status);
    }

    (int row, int col) Locate(Point p)
    {
        if (p.Y < HeadH) return (-1, -1);
        int row = (int)((p.Y - HeadH) / RowH);
        var c = Cols();
        int col = p.X < c.id ? -2 : p.X >= c.cells && p.X < c.cells + c.cellW * 8 ? (int)((p.X - c.cells) / c.cellW) : -1;
        return (row, col);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var (r, c) = Locate(e.GetPosition(this));
        if (r == _hoverRow && c == _hoverCol) return;
        _hoverRow = r; _hoverCol = c;
        Cursor = Rows != null && r >= 0 && r < Rows.Count && Rows[r] is Asset ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverRow = -1;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var (r, c) = Locate(e.GetPosition(this));
        if (Rows == null || r < 0 || r >= Rows.Count || Rows[r] is not Asset a) return;
        var cmd = c == -2 ? PickCommand : Command;
        if (cmd?.CanExecute(a) == true) cmd.Execute(a);
        InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        var rows = Rows;
        double w = Bounds.Width;
        dc.DrawRectangle(Ink.Paper, null, new Rect(Bounds.Size));
        if (rows == null) return;
        var c = Cols();
        dc.DrawRectangle(Ink.Olive, null, new Rect(0, 0, w, HeadH));
        dc.Text("ASSET", c.id + 2, 9, Ink.CondSemi, 13, Ink.White);
        if (c.grade > c.model) dc.Text("MODEL", c.model + 2, 9, Ink.CondSemi, 13, Ink.White);
        dc.Text("GR", c.grade + 2, 9, Ink.CondSemi, 13, Ink.White);
        dc.Text("IDX", c.grade + 26, 9, Ink.CondSemi, 13, Ink.White);
        for (int i = 0; i < 8; i++)
        {
            dc.Text($"{i + 1:D2}", c.cells + (i + .5) * c.cellW, 3, Ink.MonoSemi, 10.5, Ink.White, 0);
            dc.Text(c.cellW > 44 ? "SUBSYS" : "REF", c.cells + (i + .5) * c.cellW, 16, Ink.MonoReg, 8, Ink.OlivePale, 0);
        }
        if (c.status > 0) dc.Text("ADMIN STATUS", w - c.status + 6, 9, Ink.CondSemi, 13, Ink.White);

        var picked = Picked;
        var rule = Ink.Pen(Ink.B("#30404A2A"), 1);
        // only the rows inside the clip are worth drawing
        for (int r = 0; r < rows.Count; r++)
        {
            double y = HeadH + r * RowH;
            if (rows[r] is string title)
            {
                dc.DrawRectangle(Ink.PaperDeep, null, new Rect(0, y, w, RowH));
                dc.Text(title, 8, y + 3, Ink.CondSemi, 13.5, Ink.OliveDark);
                continue;
            }
            if (rows[r] is not Asset a) continue;
            if (r == _hoverRow) dc.DrawRectangle(Ink.B("#30C2551B"), null, new Rect(0, y, w, RowH));
            bool on = picked?.Contains(a) == true;
            var box = new Rect(6.5, y + 4.5, 12, 12);
            dc.DrawRectangle(on ? Ink.Olive : Ink.White, Ink.Pen(Ink.Olive, 1), box);
            if (on)
            {
                dc.DrawLine(Ink.Pen(Ink.White, 1.6), new Point(box.X + 2.5, box.Y + 6), new Point(box.X + 5, box.Y + 9));
                dc.DrawLine(Ink.Pen(Ink.White, 1.6), new Point(box.X + 5, box.Y + 9), new Point(box.X + 10, box.Y + 3));
            }
            dc.Text(a.Id, c.id + 2, y + 4, Ink.MonoMed, 11, Ink.Charcoal);
            if (c.grade > c.model) dc.Text(Ink.Trim(a.Model.Name, Ink.CondReg, 13, c.grade - c.model - 8), c.model + 2, y + 2.5, Ink.CondReg, 13, Ink.Charcoal);
            dc.DrawRectangle(Ink.Grade(a.Grade), null, new Rect(c.grade + 1, y + 3, 17, RowH - 6));
            dc.Text(a.Grade, c.grade + 9.5, y + 3.5, Ink.MonoSemi, 11, Ink.White, 0);
            dc.Text($"{a.Score:0}", c.grade + 54, y + 4, Ink.MonoReg, 11, Ink.Charcoal, 1);
            for (int i = 0; i < 8 && i < a.SubCond.Length; i++)
            {
                var cell = new Rect(c.cells + i * c.cellW + 1, y + 2, c.cellW - 2, RowH - 4);
                double v = a.SubCond[i];
                using (dc.PushOpacity(.35 + .65 * Math.Clamp((100 - v) / 60 + .25, 0, 1)))
                    dc.DrawRectangle(Ink.Score(v), null, cell);
                if (c.cellW >= 30) dc.Text($"{v:0}", cell.Center.X, y + 4.5, Ink.MonoReg, 10, Ink.Charcoal, 0);
                if (r == _hoverRow && i == _hoverCol) dc.DrawRectangle(null, Ink.Pen(Ink.Charcoal, 1.5), cell);
            }
            if (c.status > 0)
            {
                dc.DrawRectangle(Ink.Status(a.Status), null, new Rect(w - c.status + 6, y + 6, 8, 8));
                dc.Text(Catalog.StatusShort(a.Status), w - c.status + 19, y + 4, Ink.MonoReg, 10, Ink.Charcoal);
            }
            dc.DrawLine(rule, new Point(0, y + RowH - .5), new Point(w, y + RowH - .5));
        }
        if (_hoverRow >= 0 && _hoverRow < rows.Count && rows[_hoverRow] is Asset ha && _hoverCol >= 0)
        {
            var sub = Catalog.SubsOf(ha.Category)[_hoverCol];
            string t = $"{ha.Id} · {_hoverCol + 1:D2} {sub.Name.ToUpperInvariant()} · {ha.SubCond[_hoverCol]:0}%";
            double tw = Ink.Ft(t, Ink.MonoMed, 10.5, Ink.White).Width + 14;
            double tx = Math.Clamp(c.cells + (_hoverCol + .5) * c.cellW - tw / 2, 0, Math.Max(0, w - tw));
            double ty = HeadH + _hoverRow * RowH - 21;
            dc.DrawRectangle(Ink.Charcoal, null, new Rect(tx, ty, tw, 19));
            dc.Text(t, tx + 7, ty + 3, Ink.MonoMed, 10.5, Ink.White);
        }
    }
}
