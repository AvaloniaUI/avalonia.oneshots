using Avalonia.Controls;
using Avalonia.Controls.Templates;
using ChargingKiosk.ViewModels;

namespace ChargingKiosk.Views;

/// <summary>
/// Maps a route to its screen with an explicit switch. No reflection, so the trimmer
/// keeps every view in the published WebAssembly build.
/// </summary>
public sealed class ScreenTemplate : IDataTemplate
{
    public bool Match(object? data) => data is ScreenRoute;

    public Control? Build(object? param)
    {
        if (param is not ScreenRoute route)
            return null;

        Control view = route.Screen switch
        {
            Screen.Connector => new ConnectorView(),
            Screen.Plug => new PlugView(),
            Screen.Preferences => new PreferencesView(),
            Screen.Payment => new PaymentView(),
            Screen.Charging => new ChargingView(),
            Screen.Complete => new CompleteView(),
            Screen.Pricing => new PricingView(),
            Screen.Station => new StationView(),
            Screen.History => new HistoryView(),
            _ => new WelcomeView()
        };
        view.DataContext = route.Vm;
        return view;
    }
}
