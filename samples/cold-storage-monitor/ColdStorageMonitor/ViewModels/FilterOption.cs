using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ColdStorageMonitor.ViewModels;

/// <summary>One chip in a filter bar. <see cref="Key"/> is null for the "All" chip.</summary>
public partial class FilterOption : ViewModelBase
{
    private readonly Action<FilterOption> _select;

    public FilterOption(string label, object? key, Action<FilterOption> select)
    {
        Label = label;
        Key = key;
        _select = select;
    }

    public string Label { get; }
    public object? Key { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial int Count { get; set; }

    [RelayCommand]
    private void Select() => _select(this);
}
