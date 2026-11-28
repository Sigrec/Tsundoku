using Avalonia.Input;
using Avalonia.Interactivity;
using Tsundoku.Models;

namespace Tsundoku.Controls;

/// <summary>
/// Shelf view item: a cover standing on a shelf. Click opens the series page, dragging moves it
/// (or the whole selection, if it's selected) onto one of the user's shelves, and on a user's shelf
/// a remove button appears on hover.
/// </summary>
public sealed partial class SeriesShelfBook : SeriesItemControl
{
    public static readonly StyledProperty<CustomShelf?> CustomShelfProperty =
        AvaloniaProperty.Register<SeriesShelfBook, CustomShelf?>(nameof(CustomShelf));

    public static readonly StyledProperty<bool> CanRemoveProperty =
        AvaloniaProperty.Register<SeriesShelfBook, bool>(nameof(CanRemove));

    private PointerPressedEventArgs? _pressArgs;
    private Point _pressPoint;

    /// <summary>The user's shelf this book is shown on, or null on a generated shelf.</summary>
    public CustomShelf? CustomShelf
    {
        get => GetValue(CustomShelfProperty);
        set => SetValue(CustomShelfProperty, value);
    }

    public bool CanRemove
    {
        get => GetValue(CanRemoveProperty);
        private set => SetValue(CanRemoveProperty, value);
    }

    static SeriesShelfBook() =>
        CustomShelfProperty.Changed.AddClassHandler<SeriesShelfBook>((book, e) => book.CanRemove = e.NewValue is not null);

    public SeriesShelfBook()
    {
        InitializeComponent();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _pressArgs = e;
        _pressPoint = e.GetPosition(this);
    }

    protected override async void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_pressArgs is null || Series is null) return;

        Point current = e.GetPosition(this);
        if (Math.Abs(current.X - _pressPoint.X) < ShelfDragData.DragStartDistance
            && Math.Abs(current.Y - _pressPoint.Y) < ShelfDragData.DragStartDistance)
        {
            return;
        }

        PointerPressedEventArgs press = _pressArgs;
        _pressArgs = null;

        Series[] dragged = Series.IsSelected ? [.. MainViewModel.BulkEdit.GetSelectedSeries()] : [Series];
        DataTransfer data = new();
        data.Add(DataTransferItem.Create(ShelfDragData.SeriesFormat, dragged));
        await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Copy);
    }

    protected override async void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        bool wasClick = _pressArgs is not null;
        _pressArgs = null;
        if (wasClick && Series?.Link is not null && e.InitialPressMouseButton == MouseButton.Left)
        {
            await ViewModels.ViewModelBase.OpenSiteLink(Series.Link.ToString());
        }
    }

    private void RemoveFromShelf(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (CustomShelf is null || Series is null) return;
        IEnumerable<Series> series = Series.IsSelected ? MainViewModel.BulkEdit.GetSelectedSeries() : [Series];
        MainViewModel.CardViews.RemoveFromCustomShelf(CustomShelf, series);
    }
}
