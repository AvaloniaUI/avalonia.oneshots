using System;
using Avalonia;
using Avalonia.Controls;
using LinneaDental.ViewModels;

namespace LinneaDental.Views;

public partial class JournalView : UserControl
{
    private bool _attached;
    private JournalViewModel? _active;

    public JournalView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        UpdateActive();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        UpdateActive();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        UpdateActive();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty) UpdateActive();
    }

    /// <summary>The journal is only kept up to date while it is the tab on screen.</summary>
    private void UpdateActive()
    {
        var vm = _attached && IsVisible ? DataContext as JournalViewModel : null;
        if (ReferenceEquals(vm, _active)) return;
        _active?.SetActive(false);
        _active = vm;
        _active?.SetActive(true);
    }
}
