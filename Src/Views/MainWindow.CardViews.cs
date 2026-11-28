using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Animations;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsundoku.Controls;
using Tsundoku.Helpers;
using Tsundoku.Models;
using Tsundoku.Models.Enums;

namespace Tsundoku.Views;

/// <summary>Card view switching, Shelf view dialogs, and drag-and-drop onto the user's shelves.</summary>
public sealed partial class MainWindow
{
    private CardViewMode? _appliedCardView;

    /// <summary>The repeater showing the collection in the current view, or null in Shelf view.</summary>
    private ItemsRepeater? ActiveRepeater => _appliedCardView switch
    {
        CardViewMode.Standard => CollectionItems,
        CardViewMode.Compact => CompactItems,
        CardViewMode.Covers => CoverItems,
        CardViewMode.List => ListItems,
        _ => null,
    };

    private static readonly TimeSpan _minimumViewSwitchTime = TimeSpan.FromMilliseconds(220);
    private static readonly TimeSpan _spinnerDelay = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan _coverWaitLimit = TimeSpan.FromMilliseconds(900);
    private static readonly TimeSpan _coverPollInterval = TimeSpan.FromMilliseconds(30);
    private static readonly TimeSpan _shelfRebuildWait = TimeSpan.FromMilliseconds(120);
    private static readonly TimeSpan _cardFadeDuration = TimeSpan.FromMilliseconds(260);
    private static readonly TimeSpan _cardStagger = TimeSpan.FromMilliseconds(22);
    private static readonly TimeSpan _maxStaggerSpread = TimeSpan.FromMilliseconds(450);
    private int _revealVersion;

    /// <summary>
    /// Switches to <paramref name="mode"/> behind a loading spinner, then reveals the new view once its
    /// on-screen covers are loaded, instead of swapping views in a single frame.
    /// </summary>
    private async void SwitchCardView(CardViewMode mode)
    {
        if (_appliedCardView is null || _appliedCardView == mode)
        {
            ApplyCardView(mode);
            return;
        }

        int version = BeginReveal(showSpinner: true);

        // Let the spinner draw before the new view's cards are built.
        await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
        if (version != _revealVersion) return;

        long started = Environment.TickCount64;
        ApplyCardView(mode);
        await RevealWhenReadyAsync(version, mode, started, _minimumViewSwitchTime);
    }

    /// <summary>
    /// Called when the collection is reloaded (a search, filter, or sort that replaces many results).
    /// Keeps the collection hidden until the on-screen covers have loaded, so they don't pop in one by
    /// one. The spinner only appears if that takes longer than <see cref="_spinnerDelay"/>.
    /// </summary>
    private async void RevealAfterCollectionReload()
    {
        if (_appliedCardView is not CardViewMode mode) return;

        int version = BeginReveal(showSpinner: false);
        long started = Environment.TickCount64;
        await RevealWhenReadyAsync(version, mode, started, TimeSpan.Zero);
    }

    /// <summary>Hides the collection for a reveal and returns its version; a newer reveal cancels older ones.</summary>
    private int BeginReveal(bool showSpinner)
    {
        int version = ++_revealVersion;
        SeriesCardDisplay.SuppressFadeIn(_coverWaitLimit + TimeSpan.FromSeconds(1));
        CollectionPane.Opacity = 0;
        ShelfPane.Opacity = 0;
        ViewLoadingOverlay.IsVisible = showSpinner;
        return version;
    }

    /// <summary>
    /// Waits for layout and for the on-screen covers to load (up to <see cref="_coverWaitLimit"/>), shows
    /// the spinner if that runs long, then fades the cards in.
    /// </summary>
    private async Task RevealWhenReadyAsync(int version, CardViewMode mode, long started, TimeSpan minimumTime)
    {
        await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
        if (mode == CardViewMode.Shelf)
        {
            await Task.Delay(_shelfRebuildWait);
            await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
        }

        ScrollViewer pane = mode == CardViewMode.Shelf ? ShelfPane : CollectionPane;
        Dictionary<string, bool> coverFileExists = [];
        while (true)
        {
            if (version != _revealVersion) return;
            long elapsed = Environment.TickCount64 - started;
            bool coversReady = GetOnScreenCards(pane, mode).All(card => IsCoverReady(card, coverFileExists));
            if ((coversReady && elapsed >= minimumTime.TotalMilliseconds) || elapsed >= _coverWaitLimit.TotalMilliseconds)
            {
                break;
            }
            if (elapsed >= _spinnerDelay.TotalMilliseconds)
            {
                ViewLoadingOverlay.IsVisible = true;
            }
            await Task.Delay(_coverPollInterval);
        }

        ViewLoadingOverlay.IsVisible = false;
        pane.Opacity = 1;
        AnimateCardsIn(pane, GetOnScreenCards(pane, mode));
    }

    /// <summary>Whether a card's cover has loaded, or it has no cover file to load.</summary>
    private static bool IsCoverReady(Control card, Dictionary<string, bool> coverFileExists)
    {
        if (card.DataContext is not Series series || series.CoverBitMap is not null) return true;
        if (!coverFileExists.TryGetValue(series.Cover, out bool exists))
        {
            exists = File.Exists(AppFileHelper.GetFullCoverPath(series.Cover));
            coverFileExists[series.Cover] = exists;
        }
        return !exists;
    }

    /// <summary>The cards currently on screen in <paramref name="pane"/>, top to bottom, left to right.</summary>
    private List<Control> GetOnScreenCards(ScrollViewer pane, CardViewMode mode)
    {
        IEnumerable<Control> cards = mode == CardViewMode.Shelf
            ? pane.GetVisualDescendants().OfType<SeriesShelfBook>()
            : ActiveRepeater?.Children ?? (IEnumerable<Control>)[];

        return [.. cards
            .Select(card => (Card: card, Position: card.IsVisible ? card.TranslatePoint(default, pane) : null))
            .Where(x => x.Position is Point p && p.Y < pane.Viewport.Height && p.Y + x.Card.Bounds.Height > 0)
            .OrderBy(x => x.Position!.Value.Y)
            .ThenBy(x => x.Position!.Value.X)
            .Select(x => x.Card)];
    }

    /// <summary>
    /// Slides <paramref name="pane"/> up slightly and fades in every one of <paramref name="cards"/>, one
    /// after another. With many cards the gap between them shrinks so the last starts within
    /// <see cref="_maxStaggerSpread"/>.
    /// </summary>
    private void AnimateCardsIn(ScrollViewer pane, List<Control> cards)
    {
        Animation slide = new()
        {
            Duration = _cardFadeDuration,
            Easing = new CubicEaseOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(TranslateTransform.YProperty, 14d) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(TranslateTransform.YProperty, 0d) } },
            },
        };
        pane.RenderTransform ??= new TranslateTransform();
        _ = slide.RunAsync(pane);

        TimeSpan stagger = cards.Count > 1
            ? TimeSpan.FromTicks(Math.Min(_cardStagger.Ticks, _maxStaggerSpread.Ticks / (cards.Count - 1)))
            : TimeSpan.Zero;
        // Composition animations run on the render thread, so dozens of cards can fade at once
        // without the per-frame UI work that made large reveals stutter.
        CubicEaseOut easing = new();
        for (int i = 0; i < cards.Count; i++)
        {
            CompositionVisual? visual = ElementComposition.GetElementVisual(cards[i]);
            if (visual is null) continue;

            ScalarKeyFrameAnimation fade = visual.Compositor.CreateScalarKeyFrameAnimation();
            fade.Target = "Opacity";
            fade.InsertKeyFrame(0f, 0f);
            fade.InsertKeyFrame(1f, 1f, easing);
            fade.Duration = _cardFadeDuration;
            fade.DelayTime = stagger * i;
            fade.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            visual.StartAnimation("Opacity", fade);
        }
    }

    /// <summary>
    /// Shows the repeater for <paramref name="mode"/>. Each view has its own repeater. Only the shown one
    /// is connected to the collection: a hidden repeater that kept receiving collection changes could
    /// be left with stale layout state and crash when shown again. Disconnecting recycles its cards
    /// into its own pool, so switching back rebinds existing cards instead of creating new ones.
    /// </summary>
    private void ApplyCardView(CardViewMode mode)
    {
        if (_appliedCardView == mode) return;
        bool firstApply = _appliedCardView is null;
        _appliedCardView = mode;

        ShowRepeater(CollectionItems, mode == CardViewMode.Standard, CardViewMode.Standard);
        ShowRepeater(CompactItems, mode == CardViewMode.Compact, CardViewMode.Compact);
        ShowRepeater(CoverItems, mode == CardViewMode.Covers, CardViewMode.Covers);
        ShowRepeater(ListItems, mode == CardViewMode.List, CardViewMode.List);
        if (mode == CardViewMode.Shelf) return;

        bool isList = mode == CardViewMode.List;
        ListHeader.IsVisible = isList;
        CollectionFrame.MaxWidth = isList ? Constants.LIST_MAX_WIDTH : double.PositiveInfinity;
        CollectionFrame.BorderThickness = new Thickness(isList ? 2 : 0);
        CollectionFrame.CornerRadius = new CornerRadius(isList ? 12 : 0);
        CollectionClip.CornerRadius = new CornerRadius(isList ? 10 : 0);
        ApplyCoverSize();

        if (!firstApply)
        {
            CollectionPane.Offset = default;
        }
    }

    /// <summary>
    /// Connects and shows <paramref name="repeater"/>, or hides and disconnects it. A shown repeater also
    /// gets a fresh layout, so no layout state from before it was hidden (realized item positions for a
    /// collection that has since changed) can carry over.
    /// </summary>
    private void ShowRepeater(ItemsRepeater repeater, bool show, CardViewMode mode)
    {
        if (show)
        {
            repeater.Layout = CreateLayout(mode);
            repeater.ItemsSource = ViewModel!.UserCollection;
            repeater.IsVisible = true;
        }
        else
        {
            repeater.IsVisible = false;
            repeater.ItemsSource = null;
        }
    }

    private AttachedLayout CreateLayout(CardViewMode mode) => mode switch
    {
        CardViewMode.List => new StackLayout { Orientation = Orientation.Vertical },
        CardViewMode.Compact => CreateGridLayout(Constants.COMPACT_CELL_WIDTH, Constants.COMPACT_CELL_HEIGHT),
        CardViewMode.Covers => CreateGridLayout(
            ViewModel!.CardViews.CoverCardWidth + (Constants.COVER_CARD_MARGIN * 2),
            ViewModel.CardViews.CoverItemHeight + (Constants.COVER_CARD_MARGIN * 2)),
        _ => CreateGridLayout(Constants.CARD_CELL_WIDTH, Constants.CARD_CELL_HEIGHT),
    };

    private static UniformGridLayout CreateGridLayout(double cellWidth, double cellHeight) => new()
    {
        Orientation = Orientation.Horizontal,
        ItemsJustification = UniformGridLayoutItemsJustification.Center,
        MinItemWidth = cellWidth,
        MinItemHeight = cellHeight,
    };

    /// <summary>Sizes the Covers view grid cells to the cover size slider.</summary>
    private void ApplyCoverSize()
    {
        if (CoverItems.Layout is UniformGridLayout layout)
        {
            layout.MinItemWidth = ViewModel!.CardViews.CoverCardWidth + (Constants.COVER_CARD_MARGIN * 2);
            layout.MinItemHeight = ViewModel.CardViews.CoverItemHeight + (Constants.COVER_CARD_MARGIN * 2);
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

}
