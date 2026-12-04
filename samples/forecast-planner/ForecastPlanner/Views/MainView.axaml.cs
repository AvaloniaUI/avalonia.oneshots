using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using ForecastPlanner.Models;
using ForecastPlanner.ViewModels;
using ForecastPlanner.Views.Pages;

namespace ForecastPlanner.Views;

public partial class MainView : UserControl
{
    private const double DrawerBreakpoint = 900;

    private MainViewModel? _vm;
    private bool _navigating;
    private bool _pending;
    private bool _started;

    public MainView()
    {
        InitializeComponent();

        Search.ItemFilter = MatchesCity;
        Search.DropDownClosed += (_, _) => CommitSearch();
        Search.SelectionChanged += (_, _) => CommitSearch();
        ActualThemeVariantChanged += (_, _) => SyncTheme();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelChanged;
            _vm.DayDetailRequested -= OnDayDetailRequested;
            _vm.SectionReselected -= OnSectionReselected;
        }

        _vm = DataContext as MainViewModel;
        if (_vm is null)
            return;

        _vm.PropertyChanged += OnViewModelChanged;
        _vm.DayDetailRequested += OnDayDetailRequested;
        _vm.SectionReselected += OnSectionReselected;

        ApplyTheme();
        SyncTheme();
        ApplyMotion();
        ShowSection();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.CurrentSection):
                ShowSection();
                CloseOverlayDrawer();
                break;
            case nameof(MainViewModel.ThemeIndex):
                ApplyTheme();
                break;
            case nameof(MainViewModel.ReduceMotion):
                ApplyMotion();
                break;
        }
    }

    // ----- navigation --------------------------------------------------------------------------

    /// <summary>
    /// Brings the page stack in line with the view model. A request that arrives while a transition is
    /// running is remembered and handled when it ends, so quick clicks never overlap two navigations.
    /// </summary>
    private async void ShowSection()
    {
        if (_vm is null)
            return;

        if (_navigating)
        {
            _pending = true;
            return;
        }

        _navigating = true;
        try
        {
            do
            {
                _pending = false;
                var page = CreatePage(_vm.CurrentSection);
                if (!_started)
                {
                    _started = true;
                    await Nav.PushAsync(page, null);
                }
                else
                {
                    if (Nav.StackDepth > 1)
                        await Nav.PopToRootAsync(null);
                    await Nav.ReplaceAsync(page);
                }

                _vm.IsDetailOpen = false;
            } while (_pending);
        }
        finally
        {
            _navigating = false;
        }
    }

    private Page CreatePage(Section section)
    {
        Page page = section switch
        {
            Section.Today => new TodayPage(),
            Section.Hourly => new HourlyPage(),
            Section.Outlook => new OutlookPage(),
            Section.Planner => new PlannerPage(),
            Section.Week => new WeekPage(),
            Section.Places => new PlacesPage(),
            _ => new SettingsPage()
        };
        page.DataContext = _vm;
        return page;
    }

    private async void OnDayDetailRequested()
    {
        if (_vm is null || _navigating)
            return;

        _navigating = true;
        try
        {
            if (Nav.StackDepth > 1)
                await Nav.PopToRootAsync(null);
            await Nav.PushAsync(new DayDetailPage { DataContext = _vm });
            _vm.IsDetailOpen = true;
        }
        finally
        {
            _navigating = false;
        }

        if (_pending)
            ShowSection();
    }

    private void OnSectionReselected()
    {
        CloseOverlayDrawer();
        _ = CloseDetailAsync();
    }

    private void OnBackClick(object? sender, RoutedEventArgs e) => _ = CloseDetailAsync();

    private async Task CloseDetailAsync()
    {
        if (_vm is null || _navigating || Nav.StackDepth <= 1)
            return;

        _navigating = true;
        try
        {
            await Nav.PopAsync();
            _vm.IsDetailOpen = false;
        }
        finally
        {
            _navigating = false;
        }

        if (_pending)
            ShowSection();
    }

    private void OnMenuClick(object? sender, RoutedEventArgs e) => Drawer.IsOpen = !Drawer.IsOpen;

    private void CloseOverlayDrawer()
    {
        if (Bounds.Width < DrawerBreakpoint)
            Drawer.IsOpen = false;
    }

    // ----- theme and motion --------------------------------------------------------------------

    private void ApplyTheme()
    {
        if (_vm is null || Application.Current is not { } app)
            return;

        app.RequestedThemeVariant = _vm.ThemeIndex switch
        {
            1 => ThemeVariant.Light,
            2 => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }

    private void SyncTheme()
    {
        if (_vm is not null)
            _vm.IsDarkActive = ActualThemeVariant == ThemeVariant.Dark;
    }

    private void ApplyMotion()
    {
        Nav.PageTransition = _vm is { ReduceMotion: false }
            ? new CrossFade(TimeSpan.FromMilliseconds(220))
            : null;
    }

    // ----- location search ---------------------------------------------------------------------

    private static bool MatchesCity(string? search, object? item)
    {
        if (item is not City city || string.IsNullOrWhiteSpace(search))
            return false;

        var query = Fold(search.Trim());
        return StartsWord(Fold(city.Name), query)
               || StartsWord(Fold(city.Country), query)
               || StartsWord(Fold(city.Region), query);
    }

    /// <summary>True when the query starts the text or any word inside it.</summary>
    private static bool StartsWord(string text, string query)
    {
        var index = text.IndexOf(query, StringComparison.Ordinal);
        while (index >= 0)
        {
            if (index == 0 || text[index - 1] is ' ' or '-' or '\'')
                return true;
            index = text.IndexOf(query, index + 1, StringComparison.Ordinal);
        }

        return false;
    }

    /// <summary>Lower-cases and strips the accents used in the city list, so "sao" finds "São Paulo".</summary>
    private static string Fold(string text) => string.Create(text.Length, text, static (span, source) =>
    {
        for (var i = 0; i < source.Length; i++)
        {
            span[i] = char.ToLowerInvariant(source[i]) switch
            {
                'á' or 'à' or 'â' or 'ã' or 'ä' or 'å' => 'a',
                'é' or 'è' or 'ê' or 'ë' => 'e',
                'í' or 'ì' or 'î' or 'ï' => 'i',
                'ó' or 'ò' or 'ô' or 'õ' or 'ö' or 'ø' => 'o',
                'ú' or 'ù' or 'û' or 'ü' => 'u',
                'ç' => 'c',
                'ñ' => 'n',
                var other => other
            };
        }
    });

    /// <summary>
    /// Switches city once a suggestion has been chosen. Moving through the open list with the arrow keys
    /// also changes the selection, so nothing is committed until the list has closed.
    /// </summary>
    private void CommitSearch()
    {
        if (Search.IsDropDownOpen || Search.SelectedItem is not City city)
            return;

        _vm?.SelectCityCommand.Execute(city);

        // Clear after the box has finished committing its own text.
        Dispatcher.UIThread.Post(() =>
        {
            Search.SelectedItem = null;
            Search.Text = string.Empty;
        });
    }
}
