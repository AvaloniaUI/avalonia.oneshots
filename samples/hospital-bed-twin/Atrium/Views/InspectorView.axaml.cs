using Avalonia.Controls;
using Atrium.ViewModels;

namespace Atrium.Views;

public partial class InspectorView : UserControl
{
    public InspectorView()
    {
        InitializeComponent();
        Illustration.BedClicked += b => (DataContext as InspectorViewModel)?.Main.ShowBed(b, switchToModel: false);
    }
}
