using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Atrium.ViewModels;

namespace Atrium.Views;

/// <summary>
/// The transfer workspace. Patient cards can be dragged from the list on to the model: the model highlights the
/// bed under the pointer, and a drop on a free bed proposes the move.
/// </summary>
public partial class TransfersView : UserControl
{
    TransfersViewModel? _vm;
    PatientRow? _pressed;
    Point _start;
    bool _dragging;

    public TransfersView()
    {
        InitializeComponent();
        PatientList.AddHandler(PointerPressedEvent, OnCardPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        PatientList.AddHandler(PointerMovedEvent, OnCardMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        PatientList.AddHandler(PointerReleasedEvent, OnCardReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        PatientList.AddHandler(PointerCaptureLostEvent, (_, _) => EndDrag(), RoutingStrategies.Bubble, handledEventsToo: true);

        Model.BedClicked += b => _vm?.PickOnModel(b);
        Model.RoomClicked += r => { if (_vm is null) return; _vm.Main.SelectedBed = null; _vm.Main.SelectedRoom = r; };
        Model.FloorClicked += lv => { if (_vm is not null) _vm.Main.FocusLevel = lv; };
        Model.TransferDropped += (from, to) => _vm?.Dropped(from, to);
    }

    protected override void OnDataContextChanged(System.EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) { _vm.CandidatesChanged -= OnCandidates; _vm.PreviewChanged -= OnPreview; }
        _vm = DataContext as TransfersViewModel;
        if (_vm is not null) { _vm.CandidatesChanged += OnCandidates; _vm.PreviewChanged += OnPreview; }
    }

    void OnCandidates() => Model.HighlightBeds = _vm?.Candidates;
    void OnPreview() => Model.PreviewRoute = _vm?.Preview;

    void OnCardPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _pressed = (e.Source as Control)?.GetSelfAndVisualAncestors().OfType<Control>()
            .Select(c => c.DataContext).OfType<PatientRow>().FirstOrDefault();
        _start = e.GetPosition(this);
        _dragging = false;
    }

    void OnCardMoved(object? sender, PointerEventArgs e)
    {
        if (_pressed?.Patient.Bed is not { } from || !Model.IsEffectivelyVisible) return;
        var p = e.GetPosition(this);
        if (!_dragging && Point.Distance(p, _start) < 8) return;
        _dragging = true;
        var target = Model.UpdateExternalDrag(from, e.GetPosition(Model));
        Ghost.IsVisible = true;
        GhostText.Text = target is null ? $"{_pressed.Name} · drop on a free bed" : $"{_pressed.Name} → {target.Code}";
        Canvas.SetLeft(Ghost, p.X + 14);
        Canvas.SetTop(Ghost, p.Y + 10);
    }

    void OnCardReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragging && _pressed?.Patient.Bed is { } from)
        {
            var to = Model.EndExternalDrag();
            if (to is not null) _vm?.Dropped(from, to);
            e.Handled = true;
        }
        EndDrag();
    }

    void EndDrag()
    {
        if (_dragging) Model.EndExternalDrag();
        _dragging = false;
        _pressed = null;
        Ghost.IsVisible = false;
    }
}
