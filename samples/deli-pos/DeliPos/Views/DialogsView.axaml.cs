using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using DeliPos.Services;
using DeliPos.ViewModels;

namespace DeliPos.Views;

public partial class DialogsView : UserControl
{
    private MainViewModel? _vm;
    private int _feedRun;

    public DialogsView()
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
        if (e.PropertyName != nameof(MainViewModel.IsPrinterOpen) || !_vm!.IsPrinterOpen) return;
        PrintPaper.RenderTransform = new TranslateTransform(0, -4000);
        Dispatcher.UIThread.Post(FeedPaper, DispatcherPriority.Loaded);
    }

    private async void FeedPaper()
    {
        var run = ++_feedRun;
        var height = Math.Max(PrintPaper.Bounds.Height, 200);
        await Tween.Run(Math.Clamp(height * 2.4, 900, 2000), t =>
        {
            if (run != _feedRun) return;
            PrintPaper.RenderTransform = new TranslateTransform(0, -height * (1 - t));
        }, Tween.InOutCubic);
        if (run == _feedRun) PrintPaper.RenderTransform = null;
    }
}
