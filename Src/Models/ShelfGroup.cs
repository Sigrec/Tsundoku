namespace Tsundoku.Models;

/// <summary>One shelf as shown in Shelf view: a title, an optional note, and the series on it.</summary>
/// <param name="Title">Shelf name.</param>
/// <param name="Subtitle">Extra detail shown after the count, such as a smart shelf's filter; may be empty.</param>
/// <param name="Items">Series on the shelf, in the collection's current sort order.</param>
/// <param name="CustomShelf">The hand-made shelf this group shows, or null for generated shelves.</param>
public sealed record ShelfGroup(string Title, string Subtitle, IReadOnlyList<Series> Items, CustomShelf? CustomShelf)
{
    public int Count => Items.Count;
    public bool IsCustom => CustomShelf is not null;
    public bool IsEmpty => Items.Count == 0;
    public bool HasSubtitle => Subtitle.Length > 0;
}
