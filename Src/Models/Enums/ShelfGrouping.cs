namespace Tsundoku.Models.Enums;

/// <summary>What the shelves in <see cref="CardViewMode.Shelf"/> view are made from.</summary>
public enum ShelfGrouping
{
    /// <summary>One shelf per publication status.</summary>
    Status,

    /// <summary>One shelf per format (manga, light novel, ...).</summary>
    Format,

    /// <summary>Favorites, Has Gaps, and one shelf per saved smart shelf filter.</summary>
    SmartShelves,

    /// <summary>Shelves the user creates and fills by hand.</summary>
    MyShelves,
}
