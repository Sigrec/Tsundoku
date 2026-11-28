using Tsundoku.Models;

namespace Tsundoku.Controls;

/// <summary>
/// The series under the pointer in any card view, so window-level shortcuts (Ctrl+E, Ctrl+R) know
/// which series to act on. A control clears itself when the pointer leaves or it's detached, so a
/// scrolled-away card can't become a stale target.
/// </summary>
public static class SeriesHover
{
    private static object? _owner;

    public static Series? Current { get; private set; }

    public static void Enter(object owner, Series? series)
    {
        _owner = owner;
        Current = series;
    }

    public static void Exit(object owner)
    {
        if (ReferenceEquals(_owner, owner))
        {
            _owner = null;
            Current = null;
        }
    }
}
