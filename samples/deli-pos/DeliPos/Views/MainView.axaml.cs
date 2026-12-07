using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using DeliPos.Controls;
using DeliPos.Models;
using DeliPos.Services;
using DeliPos.ViewModels;

namespace DeliPos.Views;

public partial class MainView : UserControl
{
    private MainViewModel? _vm;
    private TopLevel? _top;
    private Button? _lastProductButton;
    private int _expandRun;

    public MainView()
    {
        InitializeComponent();
        // Click is raised before the bound command runs, so this always knows where an added item came from.
        AddHandler(Button.ClickEvent, OnAnyClick, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.ItemAdded -= OnItemAdded;
            _vm.PropertyChanged -= OnVmChanged;
        }
        _vm = DataContext as MainViewModel;
        if (_vm is null) return;
        _vm.ItemAdded += OnItemAdded;
        _vm.PropertyChanged += OnVmChanged;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _top?.AddHandler(KeyDownEvent, OnKeyDownTunnel, RoutingStrategies.Tunnel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _top?.RemoveHandler(KeyDownEvent, OnKeyDownTunnel);
        _top = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnAnyClick(object? sender, RoutedEventArgs e)
    {
        if (e.Source is not Visual v) return;
        var button = v as Button ?? v.FindAncestorOfType<Button>();
        if (button?.DataContext is Product) _lastProductButton = button;
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsCheckoutOpen) && _vm!.IsCheckoutOpen) ExpandCheckout();
    }

    // ── keyboard ───────────────────────────────────────────────────────────────

    private void OnKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        if (_vm is null || e.Handled) return;
        var typing = _top?.FocusManager?.GetFocusedElement() is TextBox;

        if (e.Key == Key.Escape)
        {
            if (_vm.AnyOverlayOpen || _vm.IsBasketSheetOpen)
            {
                _vm.CloseTop();
                e.Handled = true;
            }
            else if (typing && _vm.HasSearch)
            {
                _vm.ClearSearchCommand.Execute(null);
                e.Handled = true;
            }
            return;
        }

        if (_vm.IsCheckoutOpen)
        {
            if (typing || !_vm.IsPayStage) return;
            var k = KeypadKey(e);
            if (k is not null && _vm.ShowKeypad)
            {
                _vm.KeyCommand.Execute(k);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && _vm.ShowKeypad)
            {
                _vm.ConfirmEntry();
                e.Handled = true;
            }
            return;
        }

        if (_vm.AnyOverlayOpen) return;

        switch (e.Key)
        {
            case Key.F2:
            case Key.OemQuestion when !typing:
            case Key.Divide when !typing:
                if (!_vm.IsTill) _vm.GoCommand.Execute("till");
                Till.FocusSearch();
                e.Handled = true;
                break;
            case Key.F4 when _vm.IsTill:
                _vm.OpenCheckoutCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.F6 when _vm.IsTill:
                _vm.HoldCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.F8 when _vm.IsTill:
                _vm.OpenLoyaltyCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.F9 when _vm.IsTill:
                _vm.ScanCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private static string? KeypadKey(KeyEventArgs e)
    {
        if (e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift)) return null;
        return e.Key switch
        {
            >= Key.D0 and <= Key.D9 when e.KeyModifiers == KeyModifiers.None => ((int)(e.Key - Key.D0)).ToString(),
            >= Key.NumPad0 and <= Key.NumPad9 => ((int)(e.Key - Key.NumPad0)).ToString(),
            Key.OemPeriod or Key.OemComma or Key.Decimal => ".",
            Key.Back => "back",
            Key.Delete => "clear",
            _ => null
        };
    }

    // ── a product flies from its card to the receipt ───────────────────────────

    private async void OnItemAdded(Product p)
    {
        var target = Till.ReceiptTarget;
        if (target is null || !_vm!.IsTill) return;

        var source = _lastProductButton is { IsEffectivelyVisible: true } b && ReferenceEquals(b.DataContext, p) ? b : null;
        var from = source?.TranslatePoint(new Point(source.Bounds.Width / 2, source.Bounds.Height / 2), Root)
                   ?? new Point(Root.Bounds.Width * 0.38, Root.Bounds.Height * 0.5);
        var to = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), Root);
        if (to is null) return;

        if (source is not null) Pop(source);

        const double size = 92;
        var ghost = new Border
        {
            Width = size,
            Height = size,
            Background = p.TintBrush,
            BorderBrush = p.AccentBrush,
            BorderThickness = new Thickness(1),
            BoxShadow = BoxShadows.Parse("0 8 20 0 #402F3A1F"),
            Child = new ProductArt { Kind = p.Art, C1 = p.C1, C2 = p.C2, Margin = new Thickness(6) },
            RenderTransformOrigin = RelativePoint.Center
        };
        FlyLayer.Children.Add(ghost);

        // A shallow arc: the control point sits above the straight line between the two ends.
        var a = from;
        var c = to.Value;
        var lift = Math.Min(160, 60 + Math.Abs(c.X - a.X) * 0.18);
        var mid = new Point((a.X + c.X) / 2, Math.Min(a.Y, c.Y) - lift);

        await Tween.Run(520, t =>
        {
            var u = 1 - t;
            var x = u * u * a.X + 2 * u * t * mid.X + t * t * c.X;
            var y = u * u * a.Y + 2 * u * t * mid.Y + t * t * c.Y;
            Canvas.SetLeft(ghost, x - size / 2);
            Canvas.SetTop(ghost, y - size / 2);
            var s = 1 - 0.72 * t;
            ghost.RenderTransform = new ScaleTransform(s, s);
            ghost.Opacity = t < 0.75 ? 1 : 1 - (t - 0.75) / 0.25 * 0.85;
        }, Tween.InOutCubic);

        FlyLayer.Children.Remove(ghost);
        Till.PulseTotal();
    }

    private static async void Pop(Control control)
    {
        await Tween.Run(260, t =>
        {
            var s = 1 + 0.045 * Math.Sin(Math.PI * t);
            control.RenderTransform = new ScaleTransform(s, s);
        }, Tween.OutCubic);
        // Back to the theme's own value, so its press animation keeps working.
        control.ClearValue(RenderTransformProperty);
    }

    // ── checkout grows out of the receipt panel ────────────────────────────────

    private async void ExpandCheckout()
    {
        var run = ++_expandRun;
        var full = new Rect(Root.Bounds.Size);
        var panel = Till.ReceiptPanel;
        var origin = panel?.TranslatePoint(default, Root);
        var start = panel is not null && origin is not null
            ? new Rect(origin.Value, panel.Bounds.Size).Intersect(full)
            : new Rect(full.Width * 0.6, full.Height * 0.3, full.Width * 0.4, full.Height * 0.7);
        if (start.Width < 1 || start.Height < 1) start = new Rect(full.Width / 2, full.Height / 2, 1, 1);

        await Tween.Run(420, t =>
        {
            if (run != _expandRun) return;
            var r = new Rect(
                start.X + (full.X - start.X) * t,
                start.Y + (full.Y - start.Y) * t,
                start.Width + (full.Width - start.Width) * t,
                start.Height + (full.Height - start.Height) * t);
            Checkout.Clip = new RectangleGeometry(r);
            Checkout.Opacity = 0.35 + 0.65 * Math.Min(1, t * 1.6);
        }, Tween.InOutCubic);

        if (run != _expandRun) return;
        Checkout.Clip = null;
        Checkout.Opacity = 1;
    }
}
