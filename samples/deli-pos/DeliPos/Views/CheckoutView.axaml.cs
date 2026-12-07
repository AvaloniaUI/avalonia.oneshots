using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using DeliPos.Services;
using DeliPos.ViewModels;

namespace DeliPos.Views;

public partial class CheckoutView : UserControl
{
    private MainViewModel? _vm;
    private int _feedRun;

    public CheckoutView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.PropertyChanged -= OnVmChanged;
        _vm = DataContext as MainViewModel;
        if (_vm is not null) _vm.PropertyChanged += OnVmChanged;
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.Stage) || !_vm!.IsDoneStage) return;
        // Keep the slip inside the printer until it has been measured, then feed it out.
        DonePaper.RenderTransform = new TranslateTransform(0, -4000);
        Dispatcher.UIThread.Post(FeedReceipt, DispatcherPriority.Loaded);
    }

    private async void FeedReceipt()
    {
        var run = ++_feedRun;
        var height = Math.Max(DonePaper.Bounds.Height, 200);
        await Tween.Run(Math.Clamp(height * 2.6, 900, 2200), t =>
        {
            if (run != _feedRun) return;
            DonePaper.RenderTransform = new TranslateTransform(0, -height * (1 - t));
        }, Tween.InOutCubic);
        if (run == _feedRun) DonePaper.RenderTransform = null;
    }
}
