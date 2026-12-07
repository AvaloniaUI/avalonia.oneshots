using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LinneaDental.Controls;
using LinneaDental.ViewModels;

namespace LinneaDental.Views;

public partial class ImagingView : UserControl
{
    private ImagingViewModel? _vm;
    private bool _attached;

    public ImagingView()
    {
        InitializeComponent();

        Wire(ViewerPrimary, PanePrimary, 0);
        Wire(ViewerSecondary, PaneSecondary, 1);
        EditorBox.KeyDown += OnEditorKeyDown;
    }

    /// <summary>Connects one viewer to the view model: which pane is in use, and requests for text.</summary>
    private void Wire(ImageViewerControl viewer, Border pane, int index)
    {
        pane.AddHandler(PointerPressedEvent, (_, _) => _vm?.Activate(index), RoutingStrategies.Tunnel);
        viewer.GotFocus += (_, _) => _vm?.Activate(index);
        viewer.NoteRequested += at => _vm?.BeginNote(index, at);
        viewer.EditRequested += annotation => _vm?.EditAnnotation(annotation);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Hook(DataContext as ImagingViewModel);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Hook(DataContext as ImagingViewModel);
        _vm?.Attach();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        _vm?.Detach();
    }

    private void Hook(ImagingViewModel? vm)
    {
        if (ReferenceEquals(_vm, vm)) return;
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelChanged;
            if (_attached) _vm.Detach();
        }
        _vm = vm;
        if (_vm is null) return;
        _vm.PropertyChanged += OnViewModelChanged;
        if (_attached) _vm.Attach();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ImagingViewModel.IsEditorOpen) || _vm is null) return;
        if (_vm.IsEditorOpen)
        {
            // The field is enabled by the same change, so focus has to wait for it.
            Dispatcher.UIThread.Post(() =>
            {
                if (_vm is not { IsEditorOpen: true }) return;
                EditorBox.Focus();
                EditorBox.SelectAll();
            }, DispatcherPriority.Input);
        }
        else if (EditorBox.IsFocused)
            ActiveViewer().Focus();
    }

    private ImageViewerControl ActiveViewer() => _vm is { IsCompare: true, ActivePane: 1 } ? ViewerSecondary : ViewerPrimary;

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (_vm is null) return;
        if (e.Key == Key.Enter)
        {
            _vm.SaveNoteCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            _vm.CancelNoteCommand.Execute(null);
            e.Handled = true;
        }
    }
}
