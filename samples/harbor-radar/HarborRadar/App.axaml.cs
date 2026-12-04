using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using HarborRadar.Services;
using HarborRadar.ViewModels;
using HarborRadar.Views;

namespace HarborRadar;

public partial class App : Application
{
    /// <summary>
    /// Where the harbour backend keeps its data. Each platform head sets this before the app starts;
    /// without one, the data lasts only as long as the process.
    /// </summary>
    public static IKeyValueStore Store { get; set; } = new InMemoryStore();

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        this.AttachDeveloperTools();
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // The simulator stands in for the harbour's traffic service; the view models only see IHarborBackend.
        var viewModel = new MainViewModel(new SimulatedHarborBackend(Store), new PhosphorTheme(this));

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow { DataContext = viewModel };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            singleViewPlatform.MainView = new MainView { DataContext = viewModel };
        }

        _ = viewModel.StartAsync();
        base.OnFrameworkInitializationCompleted();
    }
}
