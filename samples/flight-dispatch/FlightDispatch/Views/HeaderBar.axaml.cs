using System;
using Avalonia.Controls;

namespace FlightDispatch.Views;

public partial class HeaderBar : UserControl
{
    public HeaderBar()
    {
        InitializeComponent();
    }

    /// <summary>Raised with the index of the navigation item the user picked.</summary>
    public event Action<int>? SectionRequested;

    private void OnNavChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { SelectedIndex: >= 0 } list)
        {
            SectionRequested?.Invoke(list.SelectedIndex);
        }
    }
}
