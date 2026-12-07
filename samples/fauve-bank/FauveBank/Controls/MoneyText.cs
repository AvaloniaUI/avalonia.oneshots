using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using FauveBank.Services;

namespace FauveBank.Controls;

public enum MoneyPart { Full, Whole, Cents }

/// <summary>
/// A TextBlock that shows a monetary amount. It masks itself when privacy mode is on and can
/// roll from the previous value to the new one like a counter.
/// </summary>
public class MoneyText : TextBlock
{
    public static readonly StyledProperty<decimal> AmountProperty =
        AvaloniaProperty.Register<MoneyText, decimal>(nameof(Amount));

    public static readonly StyledProperty<bool> ShowSignProperty =
        AvaloniaProperty.Register<MoneyText, bool>(nameof(ShowSign));

    public static readonly StyledProperty<bool> ShowCentsProperty =
        AvaloniaProperty.Register<MoneyText, bool>(nameof(ShowCents), true);

    public static readonly StyledProperty<bool> RollProperty =
        AvaloniaProperty.Register<MoneyText, bool>(nameof(Roll));

    public static readonly StyledProperty<MoneyPart> PartProperty =
        AvaloniaProperty.Register<MoneyText, MoneyPart>(nameof(Part));

    private DispatcherTimer? _timer;
    private decimal _shown;
    private decimal _from;
    private decimal _to;
    private DateTime _start;
    private bool _attached;

    public decimal Amount { get => GetValue(AmountProperty); set => SetValue(AmountProperty, value); }
    public bool ShowSign { get => GetValue(ShowSignProperty); set => SetValue(ShowSignProperty, value); }
    public bool ShowCents { get => GetValue(ShowCentsProperty); set => SetValue(ShowCentsProperty, value); }
    public bool Roll { get => GetValue(RollProperty); set => SetValue(RollProperty, value); }
    public MoneyPart Part { get => GetValue(PartProperty); set => SetValue(PartProperty, value); }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Privacy.Changed += Refresh;
        _shown = Amount;
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Privacy.Changed -= Refresh;
        _timer?.Stop();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AmountProperty)
        {
            if (Roll && _attached && !Privacy.Hidden)
            {
                _from = _shown;
                _to = Amount;
                _start = DateTime.UtcNow;
                _timer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, Tick);
                _timer.Start();
            }
            else
            {
                _shown = Amount;
                Refresh();
            }
        }
        else if (change.Property == ShowSignProperty || change.Property == ShowCentsProperty || change.Property == PartProperty)
        {
            Refresh();
        }
    }

    private void Tick(object? sender, EventArgs e)
    {
        var t = Math.Min(1, (DateTime.UtcNow - _start).TotalMilliseconds / 720.0);
        var eased = 1 - Math.Pow(1 - t, 4);
        _shown = t >= 1 ? _to : _from + (_to - _from) * (decimal)eased;
        Refresh();
        if (t >= 1) _timer?.Stop();
    }

    private void Refresh()
    {
        if (Privacy.Hidden)
        {
            Text = Part switch
            {
                MoneyPart.Whole => "••••••",
                MoneyPart.Cents => "",
                _ => "€ " + Money.Mask
            };
            return;
        }

        Text = Part switch
        {
            MoneyPart.Whole => Money.Whole(_shown),
            MoneyPart.Cents => Money.Cents(_shown),
            _ => Money.Format(_shown, ShowSign, ShowCents)
        };
    }
}
