using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using DeliPos.Models;
using DeliPos.Services;
using DeliPos.ViewModels;

namespace DeliPos.Views;

public partial class TillView : UserControl
{
    private MainViewModel? _vm;
    private double _indX, _indW;
    private Color _indColor = Color.Parse("#B5532F");
    private int _indRun;
    private int _slideRun;

    public TillView()
    {
        InitializeComponent();
        TabList.LayoutUpdated += (_, _) => SnapIndicatorIfIdle();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnVmChanged;
            _vm.CatalogueSliding -= SlideShelf;
            _vm.ItemAdded -= OnItemAdded;
        }
        _vm = DataContext as MainViewModel;
        if (_vm is null) return;
        _vm.PropertyChanged += OnVmChanged;
        _vm.CatalogueSliding += SlideShelf;
        _vm.ItemAdded += OnItemAdded;
    }

    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    /// <summary>Where a product flying to the basket should land, or null when the panel is not on screen.</summary>
    public Control? ReceiptTarget => ReceiptHost.IsEffectivelyVisible ? TotalNumber : BottomBar.IsEffectivelyVisible ? BottomBar : null;
    public Control? ReceiptPanel => ReceiptHost.IsEffectivelyVisible ? ReceiptHost : BottomBar.IsEffectivelyVisible ? BottomBar : null;

    public async void PulseTotal()
    {
        await Tween.Run(300, t =>
        {
            var s = 1 + 0.13 * Math.Sin(Math.PI * t);
            TotalNumber.RenderTransform = new ScaleTransform(s, s);
        }, Tween.OutCubic);
        TotalNumber.RenderTransform = null;
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || _vm is null) return;
        _vm.SubmitSearchCommand.Execute(null);
        e.Handled = true;
    }

    private void OnItemAdded(Product p) =>
        Dispatcher.UIThread.Post(() => LineScroll.ScrollToEnd(), DispatcherPriority.Background);

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SelectedTab)) MoveIndicator(true);
    }

    // ── the sliding category indicator ─────────────────────────────────────────

    private bool TabBounds(out double x, out double w, out Color color)
    {
        x = w = 0;
        color = _indColor;
        if (_vm is null) return false;
        var container = TabList.ContainerFromItem(_vm.SelectedTab);
        if (container is null || container.Bounds.Width <= 0) return false;
        x = container.Bounds.X;
        w = container.Bounds.Width;
        color = _vm.SelectedTab.Accent;
        return true;
    }

    private void ApplyIndicator(double x, double w, Color c)
    {
        _indX = x;
        _indW = w;
        _indColor = c;
        TabIndicator.Width = Math.Max(0, w);
        TabIndicator.RenderTransform = new TranslateTransform(x, 0);
        TabIndicator.Background = new SolidColorBrush(c);
    }

    private bool _animating;

    private void SnapIndicatorIfIdle()
    {
        if (_animating || !TabBounds(out var x, out var w, out var c)) return;
        if (Math.Abs(x - _indX) > 0.5 || Math.Abs(w - _indW) > 0.5) ApplyIndicator(x, w, c);
    }

    private async void MoveIndicator(bool animate)
    {
        if (!TabBounds(out var x, out var w, out var c)) return;
        var run = ++_indRun;
        double fx = _indX, fw = _indW;
        var fc = _indColor;
        _animating = true;
        await Tween.Run(animate ? 340 : 1, t =>
        {
            if (run != _indRun) return;
            ApplyIndicator(fx + (x - fx) * t, fw + (w - fw) * t, Mix(fc, c, t));
        }, Tween.InOutCubic);
        if (run == _indRun) _animating = false;

        if (TabList.ContainerFromItem(_vm!.SelectedTab) is { } container) container.BringIntoView();
    }

    private static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    }

    // ── the shelf slides in from the side the new category lives on ───────────

    private async void SlideShelf(int direction)
    {
        var run = ++_slideRun;
        CatScroll.Offset = default;
        await Tween.Run(300, t =>
        {
            if (run != _slideRun) return;
            Shelf.RenderTransform = new TranslateTransform((1 - t) * 70 * direction, 0);
            Shelf.Opacity = 0.15 + 0.85 * t;
        });
        if (run != _slideRun) return;
        Shelf.RenderTransform = null;
        Shelf.Opacity = 1;
    }
}
