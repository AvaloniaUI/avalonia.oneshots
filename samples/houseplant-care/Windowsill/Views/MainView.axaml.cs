using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Windowsill.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();

        // Put the caret in the search box as soon as the city overlay opens.
        LocationOverlay.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && LocationOverlay.IsVisible)
                Dispatcher.UIThread.Post(() => SearchBox.Focus());
        };
    }
}
