using System;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using DeliPos.Models;

namespace DeliPos.Controls;

/// <summary>A text block whose number rolls to its new value instead of jumping.</summary>
public class RollingNumber : TextBlock
{
    public static readonly StyledProperty<decimal> ValueProperty =
        AvaloniaProperty.Register<RollingNumber, decimal>(nameof(Value));
    public static readonly StyledProperty<string> KindProperty =
        AvaloniaProperty.Register<RollingNumber, string>(nameof(Kind), "money");

    public decimal Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    /// <summary>"money" (€0.00), "less" (−€0.00), "int" (1,240) or "kg" (0.000).</summary>
    public string Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }


    private decimal _shown;
    private decimal _from;
    private decimal _to;
    private readonly Stopwatch _clock = new();
    private DispatcherTimer? _timer;
    private const double Duration = 420;
    private bool _attached;

    public RollingNumber()
    {
        Show(0);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty)
        {
            var target = change.GetNewValue<decimal>();
            if (!_attached || !IsEffectivelyVisible)
            {
                _timer?.Stop();
                Show(target);
                return;
            }
            _from = _shown;
            _to = target;
            _clock.Restart();
            _timer ??= CreateTimer();
            _timer.Start();
        }
        else if (change.Property == KindProperty)
        {
            Show(_shown);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        _timer?.Stop();
        Show(Value);
    }

    private DispatcherTimer CreateTimer()
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        t.Tick += (_, _) =>
        {
            var p = Math.Min(1, _clock.ElapsedMilliseconds / Duration);
            var eased = 1 - Math.Pow(1 - p, 3);
            Show(p >= 1 ? _to : _from + (_to - _from) * (decimal)eased);
            if (p >= 1) t.Stop();
        };
        return t;
    }

    private void Show(decimal v)
    {
        _shown = v;
        Text = Kind switch
        {
            "int" => Math.Round(v).ToString("#,##0", CultureInfo.InvariantCulture),
            "kg" => v.ToString("0.000", CultureInfo.InvariantCulture),
            "less" => Money.F(-Money.Round(v)),
            _ => Money.F(Money.Round(v))
        };
    }
}
