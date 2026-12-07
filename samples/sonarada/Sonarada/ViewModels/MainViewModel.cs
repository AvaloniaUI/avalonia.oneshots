using Sonarada.Learning;
namespace Sonarada.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public Journal Journal { get; private set; } = LocalJournal.Open();
    public void Save() => LocalJournal.Store(Journal);
    public void StartJournal(string name, int goal)
    {
        Journal = new Journal { Name = name, Goal = goal, IsExample = false };
        Save();
    }
}
