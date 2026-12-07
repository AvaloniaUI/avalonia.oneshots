using System;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using FauveBank.ViewModels;

namespace FauveBank.Views;

public partial class SpendingView : UserControl
{
    public SpendingView()
    {
        InitializeComponent();
    }

    private void OnSliceClicked(object? sender, DataPointClickedEventArgs e)
    {
        if (DataContext is SpendingViewModel vm) vm.PickIndex(e.DataPointIndex);
    }

    private void OnDayClicked(object? sender, DataPointClickedEventArgs e)
    {
        if (DataContext is not SpendingViewModel vm) return;
        if (e.DataItem is DayDatum day) vm.PickDay(day.Date);
        else if (e.Category is DateTime date) vm.PickDay(date);
        else if (e.DataPointIndex >= 0 && e.DataPointIndex < vm.Heat.Count) vm.PickDay(vm.Heat[e.DataPointIndex].Date);
    }
}
