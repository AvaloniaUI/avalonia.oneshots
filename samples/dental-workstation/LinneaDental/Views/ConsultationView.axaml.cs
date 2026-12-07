using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LinneaDental.Controls;
using LinneaDental.ViewModels;

namespace LinneaDental.Views;

/// <summary>
/// The patient-facing presentation. The shell lays it over the whole application and shows it through
/// IsVisible; this class adds what a presentation needs on top of the bindings: it eases itself in,
/// takes the keyboard, and turns keys and swipes into steps through the screens.
/// </summary>
public partial class ConsultationView : UserControl
{
    private const double OpenSeconds = 0.42;
    private const double SwipeDistance = 64;

    private readonly FrameAnimator _opening;
    private double _openT = 1;
    private Point? _pressAt;
    private ulong _pressTime;

    public ConsultationView()
    {
        InitializeComponent();
        _opening = new FrameAnimator(this, TickOpen);
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, (_, _) => _pressAt = null, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private ConsultationViewModel? ViewModel => DataContext as ConsultationViewModel;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && change.GetNewValue<bool>()) Open();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsVisible) Open();
    }

    // ───────────── Arriving ─────────────

    private void Open()
    {
        _openT = 0;
        ApplyOpen();
        _opening.Start();
        if (!_opening.IsRunning)
        {
            _openT = 1;
            ApplyOpen();
        }
        // The presentation is driven from the keyboard as soon as it is on screen.
        Dispatcher.UIThread.Post(() =>
        {
            if (IsVisible) Focus();
        }, DispatcherPriority.Input);
    }

    private bool TickOpen(double dt)
    {
        _openT = Math.Min(1, _openT + dt / OpenSeconds);
        ApplyOpen();
        return _openT < 1;
    }

    private void ApplyOpen()
    {
        var e = Ease.OutCubic(_openT);
        Root.Opacity = e;
        Stage.RenderTransform = _openT >= 1 ? null : new TranslateTransform(0, 18 * (1 - e));
    }

    // ───────────── Keyboard ─────────────

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm || e.KeyModifiers != KeyModifiers.None) return;
        switch (e.Key)
        {
            case Key.Right or Key.PageDown or Key.Down:
                vm.Advance();
                break;
            case Key.Left or Key.PageUp or Key.Up:
                vm.BackCommand.Execute(null);
                break;
            case Key.Space:
                // Space on a focused button presses that button, as it does everywhere else.
                if (e.Source is Visual v && v.FindAncestorOfType<Button>(true) is not null) return;
                vm.Advance();
                break;
            case Key.Home:
                vm.FirstCommand.Execute(null);
                break;
            case Key.End:
                vm.LastCommand.Execute(null);
                break;
            case Key.Escape:
                vm.Close();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    // ───────────── Swipe ─────────────

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        // A swipe that starts on a button is a press on that button.
        var onButton = e.Source is Visual v && v.FindAncestorOfType<Button>(true) is not null;
        _pressAt = onButton ? null : e.GetPosition(this);
        _pressTime = e.Timestamp;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressAt is not { } start || ViewModel is not { } vm) return;
        _pressAt = null;
        var delta = e.GetPosition(this) - start;
        var quick = e.Timestamp - _pressTime < 900;
        if (!quick || Math.Abs(delta.X) < SwipeDistance || Math.Abs(delta.X) < Math.Abs(delta.Y) * 1.8) return;
        if (delta.X < 0) vm.Advance();
        else vm.BackCommand.Execute(null);
    }
}
