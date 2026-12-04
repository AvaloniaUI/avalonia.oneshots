using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SpatialGallery.Controls;
using SpatialGallery.ViewModels;

namespace SpatialGallery.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();

        // Every glass panel below Root mirrors this canvas.
        FrostLayer.SetScene(Root, Gallery);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        // The view model asks for links to be opened; the view owns the platform launcher.
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.OpenUri = async uri =>
            {
                if (TopLevel.GetTopLevel(this) is { } topLevel)
                    await topLevel.Launcher.LaunchUriAsync(uri);
            };
        }
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        Gallery.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // Slash jumps to search from anywhere, unless something is already being typed.
        if (e.Handled || e.Source is TextBox)
            return;

        if (e.Key is Key.Oem2 or Key.Divide)
        {
            SearchBox.Focus();
            e.Handled = true;
        }
    }
}
