using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using DeliPos.ViewModels;

namespace DeliPos.Views;

public partial class ReportView : UserControl
{
    public ReportView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        // One slice per counter, always in catalogue order, so each slice wears its category's accent.
        if (DataContext is MainViewModel vm)
            CategoryChart.Palette = ChartPalette.FromColors(vm.Store.Categories.Select(c => c.Accent).ToArray());
    }
}
