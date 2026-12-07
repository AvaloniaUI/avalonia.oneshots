using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Input;
using Avalonia.Threading;
using FauveBank.ViewModels;

namespace FauveBank.Views;

public partial class TransferView : UserControl
{
    private TransferViewModel? _vm;

    public TransferView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Hook(DataContext as TransferViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Hook(null);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this.IsAttachedToVisualTree()) Hook(DataContext as TransferViewModel);
    }

    private void Hook(TransferViewModel? vm)
    {
        if (ReferenceEquals(_vm, vm)) return;
        if (_vm is not null) _vm.Completed -= OnCompleted;
        _vm = vm;
        if (_vm is not null) _vm.Completed += OnCompleted;
    }

    // Restart the shapes and the staggered type each time a transfer completes.
    private void OnCompleted()
    {
        DoneText.Classes.Remove("play");
        Dispatcher.UIThread.Post(() =>
        {
            DoneText.Classes.Add("play");
            Burst.Play();
        }, DispatcherPriority.Background);
    }

    // A hardware keyboard drives the amount pad on the second step.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _vm is not { IsAmount: true } || e.Source is TextBox) return;
        var key = e.Key switch
        {
            >= Key.D0 and <= Key.D9 => ((int)e.Key - (int)Key.D0).ToString(),
            >= Key.NumPad0 and <= Key.NumPad9 => ((int)e.Key - (int)Key.NumPad0).ToString(),
            Key.OemPeriod or Key.OemComma or Key.Decimal => ".",
            Key.Back or Key.Delete => "DEL",
            _ => null
        };
        if (key is null) return;
        _vm.KeyCommand.Execute(key);
        e.Handled = true;
    }
}
