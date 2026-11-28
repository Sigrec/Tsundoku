namespace Tsundoku.Models.Enums;

/// <summary>How the main window lays out the series in the collection.</summary>
public enum CardViewMode
{
    /// <summary>The full card with cover, details, description, and volume controls.</summary>
    Standard,

    /// <summary>A smaller card with cover, title, staff, tags, and the volume count.</summary>
    Compact,

    /// <summary>Cover art only, with details on hover.</summary>
    Covers,

    /// <summary>One row per series in a table.</summary>
    List,

    /// <summary>Covers grouped onto shelves by <see cref="ShelfGrouping"/>.</summary>
    Shelf,
}
