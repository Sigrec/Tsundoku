using Avalonia.Input;
using Tsundoku.Models;

namespace Tsundoku.Controls;

/// <summary>The in-app drag format for moving series onto a shelf in Shelf view.</summary>
public static class ShelfDragData
{
    public static readonly DataFormat<Series[]> SeriesFormat = DataFormat.CreateInProcessFormat<Series[]>("tsundoku-shelf-series");

    /// <summary>How far the pointer must move, in pixels, before a press turns into a drag.</summary>
    public const double DragStartDistance = 6;
}
