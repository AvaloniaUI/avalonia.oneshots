using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using LinneaDental.ViewModels;

namespace LinneaDental.Views;

public partial class PracticeView : UserControl
{
    private PracticeViewModel? _vm;

    public PracticeView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelChanged;
        _vm = DataContext as PracticeViewModel;
        if (_vm is not null) _vm.PropertyChanged += OnViewModelChanged;
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelChanged;
        _vm = null;
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_vm is null && DataContext is PracticeViewModel vm)
        {
            _vm = vm;
            vm.PropertyChanged += OnViewModelChanged;
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PracticeViewModel.IsResetOpen) || _vm is null) return;
        // The safe answer has the focus when the question appears, and the focus goes back where it came from afterwards.
        var open = _vm.IsResetOpen;
        Dispatcher.UIThread.Post(() =>
        {
            if (open) KeepButton.Focus(NavigationMethod.Tab);
            else ResetButton.Focus();
        }, DispatcherPriority.Input);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && _vm is { IsResetOpen: true })
        {
            _vm.CancelResetCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        _vm?.CancelResetCommand.Execute(null);
        e.Handled = true;
    }

    /// <summary>Enter keeps a new room name: the edit is committed when the text box gives up the focus.</summary>
    private void OnRoomKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter && e.Key != Key.Escape) return;
        if (e.Key == Key.Escape && sender is TextBox { DataContext: TeamMember member } box) box.Text = member.Practitioner.Room;
        Focus();
        e.Handled = true;
    }
}
