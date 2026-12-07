using System.Collections.Generic;
using TheatreOps.Models;

namespace TheatreOps.ViewModels;

public abstract class ScheduleEdit
{
    public abstract string Label { get; }
    public abstract void Apply(Hospital h);
    public abstract void Revert(Hospital h);
}

public sealed class MoveEdit(Procedure p, Theatre fromTheatre, double fromStart, Theatre toTheatre, double toStart) : ScheduleEdit
{
    public override string Label => fromTheatre == toTheatre
        ? $"Moved {p.Id} to {Clock.Format(toStart)}"
        : $"Moved {p.Id} to {toTheatre.Name} at {Clock.Format(toStart)}";

    public override void Apply(Hospital h) => h.MoveCase(p, toTheatre, toStart);
    public override void Revert(Hospital h) => h.MoveCase(p, fromTheatre, fromStart);
}

public sealed class DurationEdit(Procedure p, double from, double to) : ScheduleEdit
{
    public override string Label => $"{p.Id} duration {Clock.Duration(to)}";
    public override void Apply(Hospital h) => h.SetDuration(p, to);
    public override void Revert(Hospital h) => h.SetDuration(p, from);
}

public sealed class EquipmentEdit(Procedure p, EquipmentItem item, bool assign) : ScheduleEdit
{
    public override string Label => assign ? $"{item.Id} reserved for {p.Id}" : $"{item.Id} released from {p.Id}";
    public override void Apply(Hospital h) => h.SetEquipment(p, item, assign);
    public override void Revert(Hospital h) => h.SetEquipment(p, item, !assign);
}

public sealed class OutageEdit(EquipmentItem item, (double, double, string)? add, (double, double, string)? remove) : ScheduleEdit
{
    public override string Label => add != null ? $"{item.Id} marked unavailable" : $"{item.Id} returned to service";
    public override void Apply(Hospital h) => h.SetOutage(item, add, remove);
    public override void Revert(Hospital h) => h.SetOutage(item, remove, add);
}

public sealed class EditHistory
{
    private readonly Stack<ScheduleEdit> _undo = new();
    private readonly Stack<ScheduleEdit> _redo = new();

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string? UndoLabel => _undo.Count > 0 ? _undo.Peek().Label : null;
    public string? RedoLabel => _redo.Count > 0 ? _redo.Peek().Label : null;

    public void Do(Hospital h, ScheduleEdit edit)
    {
        edit.Apply(h);
        _undo.Push(edit);
        _redo.Clear();
    }

    public ScheduleEdit? Undo(Hospital h)
    {
        if (_undo.Count == 0) return null;
        var e = _undo.Pop();
        e.Revert(h);
        _redo.Push(e);
        return e;
    }

    public ScheduleEdit? Redo(Hospital h)
    {
        if (_redo.Count == 0) return null;
        var e = _redo.Pop();
        e.Apply(h);
        _undo.Push(e);
        return e;
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }
}
