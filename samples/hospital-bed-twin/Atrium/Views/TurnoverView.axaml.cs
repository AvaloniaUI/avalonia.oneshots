using Avalonia.Controls;
using Atrium.ViewModels;

namespace Atrium.Views;

public partial class TurnoverView : UserControl
{
    public TurnoverView()
    {
        InitializeComponent();
        Track.DueBedClicked += b => (DataContext as TurnoverViewModel)?.Main.ShowBed(b);
    }
}
