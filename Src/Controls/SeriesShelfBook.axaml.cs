using Avalonia.Interactivity;
using Tsundoku.Models;

namespace Tsundoku.Controls;

/// <summary>
/// Shelf view item: a cover standing on a shelf. Click opens the series page, and on one of the
/// user's own shelves a remove button appears on hover.
/// </summary>
public sealed partial class SeriesShelfBook : SeriesItemControl
{
    public static readonly StyledProperty<CustomShelf?> CustomShelfProperty =
        AvaloniaProperty.Register<SeriesShelfBook, CustomShelf?>(nameof(CustomShelf));

    public static readonly StyledProperty<double> CoverHeightProperty =
        AvaloniaProperty.Register<SeriesShelfBook, double>(nameof(CoverHeight), 150);

    public static readonly StyledProperty<bool> CanRemoveProperty =
        AvaloniaProperty.Register<SeriesShelfBook, bool>(nameof(CanRemove));


    /// <summary>The user's shelf this book is shown on, or null on a generated shelf.</summary>
    public CustomShelf? CustomShelf
    {
        get => GetValue(CustomShelfProperty);
        set => SetValue(CustomShelfProperty, value);
    }

    /// <summary>Height of the cover; the book's width comes from the Shelf view size slider.</summary>
    public double CoverHeight
    {
        get => GetValue(CoverHeightProperty);
        set => SetValue(CoverHeightProperty, value);
    }

    public bool CanRemove
    {
        get => GetValue(CanRemoveProperty);
        private set => SetValue(CanRemoveProperty, value);
    }

    static SeriesShelfBook() =>
        CustomShelfProperty.Changed.AddClassHandler<SeriesShelfBook>((book, e) => book.CanRemove = e.NewValue is not null);

    public SeriesShelfBook() => InitializeComponent();

    private void RemoveFromShelf(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (CustomShelf is null || Series is null) return;
        IEnumerable<Series> series = Series.IsSelected ? MainViewModel.BulkEdit.GetSelectedSeries() : [Series];
        MainViewModel.CardViews.RemoveFromCustomShelf(CustomShelf, series);
    }
}
