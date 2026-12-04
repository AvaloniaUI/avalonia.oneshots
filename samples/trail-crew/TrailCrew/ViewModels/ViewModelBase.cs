using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;

namespace TrailCrew.ViewModels;

public abstract class ViewModelBase : ObservableObject
{
    /// <summary>Tells every binding on this object to re-read its value (after a cloud change, a clock tick or a language switch).</summary>
    public void RefreshAll() => OnPropertyChanged(string.Empty);
}

/// <summary>Counts writes that are still on their way to the cloud, for the sync indicator.</summary>
public partial class SyncTracker : ObservableObject
{
    [ObservableProperty]
    public partial int Pending { get; set; }

    public async Task Run(Task write)
    {
        Pending++;
        try
        {
            await write;
        }
        finally
        {
            Pending--;
        }
    }
}
