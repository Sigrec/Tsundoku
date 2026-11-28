namespace Tsundoku.Models;

/// <summary>
/// A shelf the user names and fills by hand in Shelf view, as opposed to a <see cref="SavedShelf"/>,
/// which is a saved filter. A series can be on any number of custom shelves.
/// </summary>
public sealed class CustomShelf
{
    public const int MaxNameLength = 40;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public List<Guid> SeriesIds { get; set; } = [];
}
