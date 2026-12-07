using CommunityToolkit.Mvvm.ComponentModel;
using RelayDesk.Models;

namespace RelayDesk.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public Workspace Workspace { get; } = new();

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = "Local simulator ready";
}
