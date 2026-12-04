using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;

namespace BedsideMonitor.Controls;

/// <summary>
/// Stacks its visible children vertically, sharing the height in proportion
/// to each child's Weight and placing them by Order. This is what lets a
/// monitoring channel be expanded, reordered or hidden without rebuilding
/// the view. Inside a ScrollViewer it falls back to MinUnitHeight per unit
/// of weight so very short windows scroll instead of crushing the channels.
/// </summary>
public sealed class ProportionalPanel : Panel
{
    public static readonly AttachedProperty<double> WeightProperty =
        AvaloniaProperty.RegisterAttached<ProportionalPanel, Control, double>("Weight", 1);

    public static readonly AttachedProperty<int> OrderProperty =
        AvaloniaProperty.RegisterAttached<ProportionalPanel, Control, int>("Order");

    public static readonly StyledProperty<double> MinUnitHeightProperty =
        AvaloniaProperty.Register<ProportionalPanel, double>(nameof(MinUnitHeight), 60);

    public static readonly StyledProperty<double> ViewportHeightProperty =
        AvaloniaProperty.Register<ProportionalPanel, double>(nameof(ViewportHeight), double.NaN);

    static ProportionalPanel()
    {
        AffectsParentMeasure<ProportionalPanel>(WeightProperty, OrderProperty);
        AffectsMeasure<ProportionalPanel>(MinUnitHeightProperty, ViewportHeightProperty);
    }

    public static double GetWeight(Control control) => control.GetValue(WeightProperty);
    public static void SetWeight(Control control, double value) => control.SetValue(WeightProperty, value);
    public static int GetOrder(Control control) => control.GetValue(OrderProperty);
    public static void SetOrder(Control control, int value) => control.SetValue(OrderProperty, value);

    public double MinUnitHeight
    {
        get => GetValue(MinUnitHeightProperty);
        set => SetValue(MinUnitHeightProperty, value);
    }

    /// <summary>Height of the surrounding scroll viewport, used when measured with infinite height.</summary>
    public double ViewportHeight
    {
        get => GetValue(ViewportHeightProperty);
        set => SetValue(ViewportHeightProperty, value);
    }

    private List<Control> Ordered() => Children
        .Where(c => c.IsVisible)
        .OrderBy(GetOrder)
        .ToList();

    private double[] _heights = [];

    /// <summary>
    /// Shares <paramref name="height"/> between the items by weight, without
    /// letting any item fall under its own MinHeight: items that would are
    /// pinned to their minimum and the rest is divided again. When the
    /// minimums alone do not fit, every item takes the larger of its minimum
    /// and its weight at <see cref="MinUnitHeight"/>, and the panel scrolls.
    /// </summary>
    private double[] Distribute(List<Control> items, double height)
    {
        var n = items.Count;
        var result = new double[n];
        var weights = new double[n];
        var pinned = new bool[n];
        for (var i = 0; i < n; i++) weights[i] = Math.Max(0.05, GetWeight(items[i]));

        var remaining = height;
        var fits = true;
        while (true)
        {
            double free = 0;
            for (var i = 0; i < n; i++)
                if (!pinned[i]) free += weights[i];
            if (free <= 0) break;
            if (remaining <= 0)
            {
                fits = false;
                break;
            }

            var unit = remaining / free;
            var changed = false;
            for (var i = 0; i < n; i++)
            {
                if (pinned[i]) continue;
                var min = items[i].MinHeight;
                if (weights[i] * unit >= min)
                {
                    result[i] = weights[i] * unit;
                    continue;
                }

                pinned[i] = true;
                result[i] = min;
                remaining -= min;
                changed = true;
            }

            if (!changed) break;
        }

        if (fits && result.Sum() <= height + 0.5) return result;

        for (var i = 0; i < n; i++)
            result[i] = Math.Max(items[i].MinHeight, weights[i] * MinUnitHeight);
        return result;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var items = Ordered();
        if (items.Count == 0)
        {
            _heights = [];
            return default;
        }

        var height = availableSize.Height;
        if (double.IsInfinity(height))
            height = double.IsNaN(ViewportHeight) || ViewportHeight <= 0 ? 600 : ViewportHeight;

        _heights = Distribute(items, height);

        var width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
        for (var i = 0; i < items.Count; i++)
        {
            items[i].Measure(new Size(availableSize.Width, _heights[i]));
            if (double.IsInfinity(availableSize.Width)) width = Math.Max(width, items[i].DesiredSize.Width);
        }

        return new Size(width, Math.Max(height, _heights.Sum()));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var items = Ordered();
        if (items.Count == 0) return finalSize;

        var heights = _heights;
        if (heights.Length != items.Count || Math.Abs(heights.Sum() - finalSize.Height) > 0.5)
            heights = Distribute(items, finalSize.Height);

        double y = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var h = heights[i];
            items[i].Arrange(new Rect(0, Math.Round(y), finalSize.Width, Math.Round(y + h) - Math.Round(y)));
            y += h;
        }

        return finalSize;
    }
}
