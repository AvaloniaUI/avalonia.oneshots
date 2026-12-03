using Avalonia.Controls;

namespace FlightDispatch.Controls;

/// <summary>
/// Wraps content that swaps in and out. Entrance animations target this type alone: a keyframe
/// animation on a transform gives every control its style could match a local RenderTransform,
/// so those styles must not be written against Border or Panel.
/// </summary>
public class SwapHost : Decorator
{
}
