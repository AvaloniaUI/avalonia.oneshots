using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Windowsill.Presentation;
using Windowsill.Services;
using Windowsill.ViewModels;
using Windowsill.Views;

namespace Windowsill;

public partial class App : Application
{
    /// <summary>
    /// Font setup shared by every head. A browser has no system fonts, so Inter is both the
    /// default family and the fallback for any glyph the serif or handwritten fonts lack.
    /// </summary>
    public static FontManagerOptions Fonts => new()
    {
        DefaultFamilyName = "fonts:Inter#Inter",
        FontFallbacks =
        [
            new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") }
        ]
    };

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        this.AttachDeveloperTools();
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var viewModel = new MainViewModel(new MainModel(new OpenMeteoWeatherService()));

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = viewModel
            };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
        {
            singleViewPlatform.MainView = new MainView
            {
                DataContext = viewModel
            };
        }

        viewModel.Start();

        base.OnFrameworkInitializationCompleted();
    }
}
