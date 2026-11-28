using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Tsundoku.Controls;
using Tsundoku.Models;
using Tsundoku.Models.Enums;

namespace Tsundoku.Views;

/// <summary>Card view switching, Shelf view dialogs, and drag-and-drop onto the user's shelves.</summary>
public sealed partial class MainWindow
{
    private CardViewMode? _appliedCardView;

    /// <summary>Swaps the collection's item template and layout to match <paramref name="mode"/>.</summary>
    private void ApplyCardView(CardViewMode mode)
    {
        if (_appliedCardView == mode) return;
        bool firstApply = _appliedCardView is null;
        _appliedCardView = mode;
        if (mode == CardViewMode.Shelf) return;

        string templateKey = mode switch
        {
            CardViewMode.Compact => "CompactItemTemplate",
            CardViewMode.Covers => "CoverItemTemplate",
            CardViewMode.List => "ListItemTemplate",
            _ => "StandardItemTemplate",
        };

        CollectionItems.ItemTemplate = (IDataTemplate)this.FindResource(templateKey)!;
        CollectionItems.Layout = CreateLayout(mode);
        bool isList = mode == CardViewMode.List;
        ListHeader.IsVisible = isList;
        CollectionStack.MaxWidth = isList ? Constants.LIST_MAX_WIDTH : double.PositiveInfinity;

        if (!firstApply)
        {
            CollectionPane.Offset = default;
        }
    }

    private AttachedLayout CreateLayout(CardViewMode mode) => mode switch
    {
        CardViewMode.Compact => new UniformGridLayout
        {
            Orientation = Orientation.Horizontal,
            ItemsJustification = UniformGridLayoutItemsJustification.Center,
            MinItemWidth = Constants.COMPACT_CELL_WIDTH,
            MinItemHeight = Constants.COMPACT_CELL_HEIGHT,
        },
        CardViewMode.Covers => CreateCoversLayout(),
        CardViewMode.List => new StackLayout { Orientation = Orientation.Vertical },
        _ => new UniformGridLayout
        {
            Orientation = Orientation.Horizontal,
            ItemsJustification = UniformGridLayoutItemsJustification.Center,
            MinItemWidth = Constants.CARD_CELL_WIDTH,
            MinItemHeight = Constants.CARD_CELL_HEIGHT,
        },
    };

    private UniformGridLayout CreateCoversLayout() => new()
    {
        Orientation = Orientation.Horizontal,
        ItemsJustification = UniformGridLayoutItemsJustification.Center,
        MinItemWidth = ViewModel!.CardViews.CoverCardWidth + (Constants.COVER_CARD_MARGIN * 2),
        MinItemHeight = ViewModel.CardViews.CoverCardHeight + (Constants.COVER_CARD_MARGIN * 2),
    };

    /// <summary>Resizes the Covers view grid cells when the cover size slider moves.</summary>
    private void ApplyCoverSize()
    {
        if (_appliedCardView == CardViewMode.Covers && CollectionItems.Layout is UniformGridLayout layout)
        {
            layout.MinItemWidth = ViewModel!.CardViews.CoverCardWidth + (Constants.COVER_CARD_MARGIN * 2);
            layout.MinItemHeight = ViewModel.CardViews.CoverCardHeight + (Constants.COVER_CARD_MARGIN * 2);
        }
    }

    #region My shelves

    private async Task<string?> PromptShelfNameAsync(string title, string prompt, CustomShelf? renaming = null)
    {
        string? name = await _popupDialogService.InputAsync(title, "fa7-solid fa7-book-bookmark", prompt, this);
        if (name is null) return null;

        string? error = ViewModel!.CardViews.ValidateShelfName(name, renaming);
        if (error is not null)
        {
            await _popupDialogService.ShowAsync("Invalid Name", "fa7-solid fa7-triangle-exclamation", error, this);
            return null;
        }
        return name;
    }

    private async void NewCustomShelf(object? sender, RoutedEventArgs e)
    {
        string? name = await PromptShelfNameAsync("New Shelf", "Name for the new shelf:");
        if (name is not null)
        {
            ViewModel!.CardViews.CreateCustomShelf(name);
        }
    }

    /// <summary>Creates a shelf holding the series selected for bulk edit.</summary>
    private async Task NewCustomShelfFromSelectionAsync()
    {
        List<Series> selected = ViewModel!.BulkEdit.GetSelectedSeries();
        string? name = await PromptShelfNameAsync("New Shelf", $"Name for a new shelf with the {selected.Count} selected series:");
        if (name is not null)
        {
            ViewModel.CardViews.CreateCustomShelf(name, selected);
            await ToggleNotificationPopup($"Added {selected.Count} series to \"{name.Trim()}\"");
        }
    }

    private async void RenameCustomShelf(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { Tag: CustomShelf shelf }) return;
        string? name = await PromptShelfNameAsync("Rename Shelf", $"New name for '{shelf.Name}':", shelf);
        if (name is not null)
        {
            ViewModel!.CardViews.RenameCustomShelf(shelf, name);
        }
    }

    private async void DeleteCustomShelf(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { Tag: CustomShelf shelf }) return;
        bool confirmed = await _popupDialogService.ConfirmAsync(
            "Delete Shelf",
            "fa7-solid fa7-trash-can",
            $"Delete shelf '{shelf.Name}'? The series stay in your collection.",
            this);
        if (confirmed)
        {
            ViewModel!.CardViews.DeleteCustomShelf(shelf);
        }
    }

    #endregion

    #region Drag and drop

    private Border? _dropTarget;

    private static Border? FindShelfBoard(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>()
            .FirstOrDefault(b => b.Classes.Contains("shelf-board") && b.Tag is ShelfGroup { IsCustom: true });

    private void SetDropTarget(Border? board)
    {
        if (ReferenceEquals(_dropTarget, board)) return;
        _dropTarget?.Classes.Remove("drop-target");
        _dropTarget = board;
        _dropTarget?.Classes.Add("drop-target");
    }

    private void OnShelfDragOver(object? sender, DragEventArgs e)
    {
        Border? board = e.DataTransfer.Contains(ShelfDragData.SeriesFormat) ? FindShelfBoard(e.Source) : null;
        e.DragEffects = board is null ? DragDropEffects.None : DragDropEffects.Copy;
        SetDropTarget(board);
    }

    private void OnShelfDragLeave(object? sender, DragEventArgs e) => SetDropTarget(FindShelfBoard(e.Source));

    private async void OnShelfDrop(object? sender, DragEventArgs e)
    {
        SetDropTarget(null);
        if (FindShelfBoard(e.Source) is not { Tag: ShelfGroup { CustomShelf: CustomShelf shelf } }
            || e.DataTransfer.TryGetValue(ShelfDragData.SeriesFormat) is not { Length: > 0 } series)
        {
            return;
        }

        e.DragEffects = DragDropEffects.Copy;
        int added = ViewModel!.CardViews.AddToCustomShelf(shelf, series);
        await ToggleNotificationPopup(added == 0
            ? $"Already on \"{shelf.Name}\""
            : $"Added {added} series to \"{shelf.Name}\"");
    }

    #endregion
}
