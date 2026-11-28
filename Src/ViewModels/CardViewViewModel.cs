using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Reactive;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using DynamicData;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using ReactiveUI.SourceGenerators;
using Tsundoku.Helpers;
using Tsundoku.Models;
using Tsundoku.Models.Enums;
using static Tsundoku.Models.Enums.SeriesFormatModel;
using static Tsundoku.Models.Enums.SeriesStatusModel;
using MsLogger = Microsoft.Extensions.Logging.ILogger;

namespace Tsundoku.ViewModels;

/// <summary>
/// State for the main window's card views: which view is shown, the Covers view size, and the
/// shelves in Shelf view, including the user's own hand-made shelves.
/// </summary>
public sealed partial class CardViewViewModel : ViewModelBase, IDisposable
{
    private static readonly TimeSpan _shelfRebuildThrottle = TimeSpan.FromMilliseconds(80);

    private readonly ReadOnlyObservableCollection<Series> _visibleSeries;
    private readonly ReadOnlyObservableCollection<SavedShelf> _smartShelves;
    private readonly MsLogger _logger;
    private User? _loadedUser;

    [Reactive] public partial CardViewMode CardView { get; set; } = CardViewMode.Standard;
    [Reactive] public partial ShelfGrouping ShelfGrouping { get; set; } = ShelfGrouping.Status;
    [Reactive] public partial double CoverCardWidth { get; set; } = User.DefaultCoverCardWidth;
    [Reactive] public partial double ShelfBookWidth { get; set; } = User.DefaultShelfBookWidth;

    /// <summary>The shelves shown in Shelf view, updated in place so unchanged covers are kept.</summary>
    public ObservableCollection<ShelfGroup> ShelfGroups { get; } = [];

    public double CoverCardHeight => Math.Round(CoverCardWidth * 1.5);

    /// <summary>Height of a Shelf view book's cover, keeping the 2:3 cover shape.</summary>
    public double ShelfBookHeight => Math.Round(ShelfBookWidth * 1.5);

    /// <summary>A Covers view item's full height: the cover plus the volume strip under it.</summary>
    public double CoverItemHeight => CoverCardHeight + Constants.COVER_STRIP_GAP + Constants.COVER_STRIP_HEIGHT;

    /// <summary><see cref="CardView"/> as an index, for the view switcher.</summary>
    public int CardViewIndex
    {
        get => (int)CardView;
        set => CardView = Enum.IsDefined((CardViewMode)value) ? (CardViewMode)value : CardViewMode.Standard;
    }

    /// <summary><see cref="ShelfGrouping"/> as an index, for the group-by switcher.</summary>
    public int ShelfGroupingIndex
    {
        get => (int)ShelfGrouping;
        set => ShelfGrouping = Enum.IsDefined((ShelfGrouping)value) ? (ShelfGrouping)value : ShelfGrouping.Status;
    }

    public bool IsShelfView => CardView == CardViewMode.Shelf;
    public bool IsCoversView => CardView == CardViewMode.Covers;
    public bool IsMyShelvesGrouping => CardView == CardViewMode.Shelf && ShelfGrouping == ShelfGrouping.MyShelves;

    /// <summary>The user's hand-made shelves, in the order they were created.</summary>
    public ObservableCollection<CustomShelf> CustomShelves { get; } = [];

    public CardViewViewModel(IUserService userService, ISharedSeriesCollectionProvider sharedSeriesProvider, ILogger<CardViewViewModel> logger) : base(userService)
    {
        _visibleSeries = sharedSeriesProvider.DynamicUserCollection;
        _smartShelves = userService.SavedShelves;
        _logger = logger;

        this.WhenAnyValue(x => x.CurrentUser)
            .Where(user => user is not null && !ReferenceEquals(user, _loadedUser))
            .ObserveOn(TsundokuSchedulers.MainThread)
            .Subscribe(LoadFromUser)
            .DisposeWith(_disposables);

        this.WhenAnyValue(x => x.CardView, x => x.ShelfGrouping)
            .Subscribe(_ =>
            {
                this.RaisePropertyChanged(nameof(CardViewIndex));
                this.RaisePropertyChanged(nameof(ShelfGroupingIndex));
                this.RaisePropertyChanged(nameof(IsShelfView));
                this.RaisePropertyChanged(nameof(IsCoversView));
                this.RaisePropertyChanged(nameof(IsMyShelvesGrouping));
            })
            .DisposeWith(_disposables);

        this.WhenAnyValue(x => x.CardView)
            .Skip(1)
            .DistinctUntilChanged()
            .Subscribe(view =>
            {
                _userService.UpdateUser(u => u.CardView = view);
                _logger.CardViewChanged(view.ToString());
            })
            .DisposeWith(_disposables);

        this.WhenAnyValue(x => x.ShelfGrouping)
            .Skip(1)
            .DistinctUntilChanged()
            .Subscribe(grouping =>
            {
                _userService.UpdateUser(u => u.ShelfGrouping = grouping);
                _logger.ShelfGroupingChanged(grouping.ToString());
            })
            .DisposeWith(_disposables);

        this.WhenAnyValue(x => x.CoverCardWidth)
            .Do(_ =>
            {
                this.RaisePropertyChanged(nameof(CoverCardHeight));
                this.RaisePropertyChanged(nameof(CoverItemHeight));
            })
            .Skip(1)
            .Throttle(TimeSpan.FromMilliseconds(400))
            .Subscribe(width => _userService.UpdateUser(u => u.CoverCardWidth = width))
            .DisposeWith(_disposables);

        this.WhenAnyValue(x => x.ShelfBookWidth)
            .Do(_ => this.RaisePropertyChanged(nameof(ShelfBookHeight)))
            .Skip(1)
            .Throttle(TimeSpan.FromMilliseconds(400))
            .Subscribe(width => _userService.UpdateUser(u => u.ShelfBookWidth = width))
            .DisposeWith(_disposables);

        IObservable<Unit> visibleChanges = FromCollectionChanged(_visibleSeries);
        IObservable<Unit> smartShelfChanges = FromCollectionChanged(_smartShelves);
        IObservable<Unit> customShelfChanges = FromCollectionChanged(CustomShelves);
        IObservable<Unit> seriesPropertyChanges = _userService.UserCollectionChanges
            .WhenAnyPropertyChanged(nameof(Series.IsFavorite), nameof(Series.OwnedVolumes), nameof(Series.Status), nameof(Series.Format))
            .Select(_ => Unit.Default);

        Observable.Merge(
                visibleChanges,
                smartShelfChanges,
                customShelfChanges,
                seriesPropertyChanges,
                this.WhenAnyValue(x => x.CardView, x => x.ShelfGrouping, (_, _) => Unit.Default))
            .Where(_ => CardView == CardViewMode.Shelf)
            .Throttle(_shelfRebuildThrottle, TsundokuSchedulers.TaskPool)
            .ObserveOn(TsundokuSchedulers.MainThread)
            .Subscribe(_ => RebuildShelfGroups())
            .DisposeWith(_disposables);
    }

    private static IObservable<Unit> FromCollectionChanged(INotifyCollectionChanged collection) =>
        Observable.FromEventPattern<NotifyCollectionChangedEventHandler, NotifyCollectionChangedEventArgs>(
                h => collection.CollectionChanged += h,
                h => collection.CollectionChanged -= h)
            .Select(_ => Unit.Default);

    private void LoadFromUser(User user)
    {
        _loadedUser = user;
        CardView = user.CardView;
        ShelfGrouping = user.ShelfGrouping;
        CoverCardWidth = User.SnapCoverCardWidth(user.CoverCardWidth);
        ShelfBookWidth = User.SnapShelfBookWidth(user.ShelfBookWidth);

        CustomShelves.Clear();
        foreach (CustomShelf shelf in user.CustomShelves ?? [])
        {
            CustomShelves.Add(shelf);
        }
    }

    /// <summary>Forces Shelf view to regroup now, for changes the view model can't observe itself.</summary>
    public void RefreshShelves()
    {
        if (CardView == CardViewMode.Shelf)
        {
            RebuildShelfGroups();
        }
    }

    private void RebuildShelfGroups()
    {
        IReadOnlyList<ShelfGroup> desired = BuildShelfGroups([.. _visibleSeries]);
        Dictionary<string, ShelfGroup> existing = ShelfGroups.ToDictionary(g => g.Key);
        List<ShelfGroup> merged = [.. desired.Select(group =>
        {
            if (existing.TryGetValue(group.Key, out ShelfGroup? current) && ReferenceEquals(current.CustomShelf, group.CustomShelf))
            {
                current.UpdateFrom(group);
                return current;
            }
            return group;
        })];
        ShelfGroup.SyncInPlace(ShelfGroups, merged);
    }

    /// <summary>Groups <paramref name="series"/> into shelves for the current <see cref="ShelfGrouping"/>, keeping their order on each shelf.</summary>
    internal IReadOnlyList<ShelfGroup> BuildShelfGroups(IReadOnlyList<Series> series)
    {
        switch (ShelfGrouping)
        {
            case ShelfGrouping.Status:
                return [.. Enum.GetValues<SeriesStatus>()
                    .Select(status => new ShelfGroup($"status:{status}", status.ToString(), string.Empty, series.Where(s => s.Status == status), null))
                    .Where(group => !group.IsEmpty)];

            case ShelfGrouping.Format:
                return [.. Enum.GetValues<SeriesFormat>()
                    .Select(format => new ShelfGroup($"format:{format}", format.ToString(), string.Empty, series.Where(s => s.Format == format), null))
                    .Where(group => !group.IsEmpty)];

            case ShelfGrouping.SmartShelves:
            {
                List<ShelfGroup> groups =
                [
                    new("smart:favorites", "Favorites", string.Empty, series.Where(s => s.IsFavorite), null),
                    new("smart:gaps", "Has Gaps", string.Empty, series.Where(s => s.HasGaps), null),
                ];
                foreach (SavedShelf smart in _smartShelves)
                {
                    Func<Series, bool>? predicate = SharedSeriesCollectionProvider.BuildAdvancedPredicate(smart.Query);
                    if (predicate is null)
                    {
                        _logger.SmartShelfQueryInvalid(smart.Name, smart.Query);
                        continue;
                    }
                    groups.Add(new ShelfGroup($"smart:{smart.Id}", smart.Name, smart.Query, series.Where(predicate), null));
                }
                return groups;
            }

            default:
            {
                List<ShelfGroup> groups = [.. CustomShelves.Select(shelf =>
                {
                    HashSet<Guid> ids = [.. shelf.SeriesIds];
                    return new ShelfGroup($"mine:{shelf.Id}", shelf.Name, string.Empty, series.Where(s => ids.Contains(s.Id)), shelf);
                })];
                HashSet<Guid> shelved = [.. CustomShelves.SelectMany(shelf => shelf.SeriesIds)];
                groups.Add(new ShelfGroup("mine:none", "Not on a shelf", string.Empty, series.Where(s => !shelved.Contains(s.Id)), null));
                return groups;
            }
        }
    }

    #region Custom shelves

    /// <summary>Validates a shelf name, returning an error message or null when it's fine.</summary>
    public string? ValidateShelfName(string? name, CustomShelf? renaming = null)
    {
        string trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0) return "Enter a shelf name.";
        if (trimmed.Length > CustomShelf.MaxNameLength) return $"Shelf names can be up to {CustomShelf.MaxNameLength} characters.";
        bool taken = CustomShelves.Any(s => !ReferenceEquals(s, renaming) && s.Name.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
        return taken ? $"You already have a shelf named \"{trimmed}\"." : null;
    }

    /// <summary>Creates a shelf with the given series on it. The name must pass <see cref="ValidateShelfName"/>.</summary>
    public CustomShelf CreateCustomShelf(string name, IEnumerable<Series>? series = null)
    {
        CustomShelf shelf = new() { Name = name.Trim(), SeriesIds = [.. (series ?? []).Select(s => s.Id).Distinct()] };
        CustomShelves.Add(shelf);
        Persist();
        _logger.CustomShelfCreated(shelf.Name, shelf.SeriesIds.Count);
        return shelf;
    }

    public void RenameCustomShelf(CustomShelf shelf, string newName)
    {
        string oldName = shelf.Name;
        shelf.Name = newName.Trim();
        Persist();
        _logger.CustomShelfRenamed(oldName, shelf.Name);
        RefreshShelves();
    }

    public void DeleteCustomShelf(CustomShelf shelf)
    {
        if (CustomShelves.Remove(shelf))
        {
            Persist();
            _logger.CustomShelfDeleted(shelf.Name);
        }
    }

    /// <summary>Adds series to a shelf, skipping any already on it. Returns how many were added.</summary>
    public int AddToCustomShelf(CustomShelf shelf, IEnumerable<Series> series)
    {
        int added = 0;
        foreach (Series s in series)
        {
            if (!shelf.SeriesIds.Contains(s.Id))
            {
                shelf.SeriesIds.Add(s.Id);
                added++;
            }
        }

        if (added > 0)
        {
            Persist();
            _logger.CustomShelfSeriesAdded(shelf.Name, added);
            RefreshShelves();
        }
        return added;
    }

    public void RemoveFromCustomShelf(CustomShelf shelf, IEnumerable<Series> series)
    {
        HashSet<Guid> ids = [.. series.Select(s => s.Id)];
        int removed = shelf.SeriesIds.RemoveAll(ids.Contains);
        if (removed > 0)
        {
            Persist();
            _logger.CustomShelfSeriesRemoved(shelf.Name, removed);
            RefreshShelves();
        }
    }

    private void Persist()
    {
        List<CustomShelf> snapshot = [.. CustomShelves];
        _userService.UpdateUser(u => u.CustomShelves = snapshot);
    }

    #endregion

    public void Dispose() => _disposables.Dispose();
}
