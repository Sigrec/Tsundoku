using System.Collections.ObjectModel;
using System.Collections.Specialized;
using ReactiveUI;
using ReactiveUI.SourceGenerators;

namespace Tsundoku.Models;

/// <summary>
/// One shelf as shown in Shelf view: a title, an optional note, and the series on it. Shelves are kept
/// and updated in place by <see cref="Key"/>, so a filter change only adds, removes, or moves the
/// covers that changed instead of rebuilding every cover on screen.
/// </summary>
public sealed partial class ShelfGroup : ReactiveObject
{
    /// <summary>Identifies the same shelf across rebuilds, e.g. <c>status:Ongoing</c> or <c>mine:{id}</c>.</summary>
    public string Key { get; }

    [Reactive] public partial string Title { get; set; }

    /// <summary>Extra detail shown after the count, such as a smart shelf's filter; may be empty.</summary>
    [Reactive] public partial string Subtitle { get; set; }

    /// <summary>The hand-made shelf this group shows, or null for generated shelves.</summary>
    public CustomShelf? CustomShelf { get; }

    /// <summary>Series on the shelf, in the collection's current sort order.</summary>
    public ObservableCollection<Series> Items { get; }

    public int Count => Items.Count;
    public bool IsCustom => CustomShelf is not null;
    public bool IsEmpty => Items.Count == 0;
    public bool HasSubtitle => Subtitle.Length > 0;

    public ShelfGroup(string key, string title, string subtitle, IEnumerable<Series> items, CustomShelf? customShelf)
    {
        Key = key;
        Title = title;
        Subtitle = subtitle;
        CustomShelf = customShelf;
        Items = [.. items];
        Items.CollectionChanged += OnItemsChanged;
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        this.RaisePropertyChanged(nameof(Count));
        this.RaisePropertyChanged(nameof(IsEmpty));
    }

    /// <summary>Updates this shelf to match <paramref name="source"/>, touching only the covers that changed.</summary>
    public void UpdateFrom(ShelfGroup source)
    {
        Title = source.Title;
        if (Subtitle != source.Subtitle)
        {
            Subtitle = source.Subtitle;
            this.RaisePropertyChanged(nameof(HasSubtitle));
        }
        SyncInPlace(Items, source.Items);
    }

    /// <summary>
    /// Makes <paramref name="target"/> equal to <paramref name="desired"/> with the fewest removes, moves,
    /// and inserts, so items that stay keep their existing containers.
    /// </summary>
    public static void SyncInPlace<T>(ObservableCollection<T> target, IReadOnlyList<T> desired) where T : class
    {
        HashSet<T> keep = new(desired, ReferenceEqualityComparer.Instance);
        for (int i = target.Count - 1; i >= 0; i--)
        {
            if (!keep.Contains(target[i]))
            {
                target.RemoveAt(i);
            }
        }

        for (int i = 0; i < desired.Count; i++)
        {
            T item = desired[i];
            if (i < target.Count && ReferenceEquals(target[i], item)) continue;

            int existing = -1;
            for (int j = i + 1; j < target.Count; j++)
            {
                if (ReferenceEquals(target[j], item))
                {
                    existing = j;
                    break;
                }
            }

            if (existing >= 0)
            {
                target.Move(existing, i);
            }
            else
            {
                target.Insert(i, item);
            }
        }
    }
}
