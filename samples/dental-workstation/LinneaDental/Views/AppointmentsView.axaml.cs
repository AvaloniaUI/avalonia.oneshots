using System;
using Avalonia.Controls;
using Avalonia.Input;
using LinneaDental.Controls;
using LinneaDental.Models;
using LinneaDental.ViewModels;

namespace LinneaDental.Views;

public partial class AppointmentsView : UserControl
{
    public AppointmentsView()
    {
        InitializeComponent();
        Calendar.SlotPicked += OnSlotPicked;
        Calendar.OpenRequested += OnOpenRequested;
        SizeChanged += OnSized;
    }

    private void OnSlotPicked(DateTime start, int practitionerId) =>
        (DataContext as AppointmentsViewModel)?.PickSlot(start, practitionerId);

    /// <summary>Enter on an appointment: bring its details into view and put the keyboard there.</summary>
    private void OnOpenRequested(Appointment appointment)
    {
        Side.BringIntoView();
        TypeBox.Focus(NavigationMethod.Tab);
    }

    /// <summary>A phone opens on the day, where the columns are wide enough to read; anything larger opens on the week.</summary>
    private void OnSized(object? sender, SizeChangedEventArgs e)
    {
        if (DataContext is not AppointmentsViewModel vm || vm.OpeningSpanChosen || e.NewSize.Width <= 0) return;
        vm.OpeningSpanChosen = true;
        if (e.NewSize.Width < 600) vm.View = CalendarSpan.Day;
    }
}
