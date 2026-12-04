using System;
using System.Collections.Generic;

namespace Windowsill.Mvux;

/// <summary>
/// A single piece of immutable state. The value is never mutated in place:
/// it is replaced through a reducer, and subscribers are told about the new value.
/// </summary>
public sealed class State<T>
{
    private T _value;

    public State(T initial) => _value = initial;

    public T Value => _value;

    public event Action<T>? Changed;

    public void Update(Func<T, T> reducer)
    {
        var next = reducer(_value);
        if (EqualityComparer<T>.Default.Equals(next, _value))
            return;

        _value = next;
        Changed?.Invoke(next);
    }

    public void Set(T value) => Update(_ => value);
}
