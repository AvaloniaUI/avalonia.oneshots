using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ColdStorageMonitor.Services;
using ColdStorageMonitor.ViewModels;
using ColdStorageMonitor.Views;

namespace ColdStorageMonitor;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        this.AttachDeveloperTools();
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // The simulator stands in for the site's telemetry gateway; the view models only see ITelemetryFeed.
        var viewModel = new MainViewModel(new ColdStoreSimulator(DateTime.Now));

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow { DataContext = viewModel };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            singleViewPlatform.MainView = new MainView { DataContext = viewModel };
        }

        viewModel.Start();
        base.OnFrameworkInitializationCompleted();
    }
}
