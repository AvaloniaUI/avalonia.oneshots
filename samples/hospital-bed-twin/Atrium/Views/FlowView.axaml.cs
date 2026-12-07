using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Atrium.ViewModels;

namespace Atrium.Views;

/// <summary>Patient flow Sankey. Clicking a department node or a stream selects that department, which the mini model highlights.</summary>
public partial class FlowView : UserControl
{
    public FlowView()
    {
        InitializeComponent();
        Sankey.DataPointClicked += (_, e) =>
        {
            if (DataContext is not FlowViewModel vm) return;
            string? name = e.DataItem switch
            {
                SankeyNode n => n.Name,
                ViewModels.SankeyLink l => Pick(vm, l.Source, l.Target),
                Avalonia.Controls.Charts.SankeyLink cl => Pick(vm, cl.Source, cl.Target),
                _ => e.Category?.ToString(),
            };
            vm.SelectNode(name);
        };
    }

    // a stream touches one department: the one it enters, or the one it leaves
    static string? Pick(FlowViewModel vm, string? source, string? target) =>
        vm.Main.Hospital.Departments.Exists(d => d.Name == target) ? target : source;
}
