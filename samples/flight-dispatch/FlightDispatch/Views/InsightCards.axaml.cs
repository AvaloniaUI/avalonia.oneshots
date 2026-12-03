using Avalonia.Controls;
using Avalonia.Controls.Charts;
using FlightDispatch.ViewModels;

namespace FlightDispatch.Views;

public partial class InsightCards : UserControl
{
    public InsightCards()
    {
        InitializeComponent();
    }

    // The donut reports the hovered slice, or -1 when the pointer leaves; the view model
    // turns that into the centre label.
    private void OnDelayHovered(object? sender, DataPointHoveredEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.HoverCause(e.DataPointIndex);
        }
    }
}
