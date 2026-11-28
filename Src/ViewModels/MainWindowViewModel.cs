using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Reactive;
using System.Reactive.Disposables.Fluent;

using System.Reactive.Linq;
using Avalonia.Media.Imaging;
using ReactiveUI.SourceGenerators;
using Tsundoku.Clients;
using Tsundoku.Helpers;
using Tsundoku.Models;
using static Tsundoku.Models.Enums.TsundokuFilterModel;
using static Tsundoku.Models.Enums.TsundokuLanguageModel;
using static Tsundoku.Models.Enums.TsundokuSortModel;

namespace Tsundoku.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase, IDisposable
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

    // --- Injected Dependencies (Readonly Fields) ---
    private readonly ISharedSeriesCollectionProvider _sharedSeriesProvider;
    private readonly BitmapHelper _bitmapHelper;
    private readonly MangaDex _mangaDex;
    private readonly AniList _aniList;
    private readonly IUserBackupService _userBackupService;
    private bool _disposedValue;

    // --- Reactive Properties (Public) ---
    [Reactive] public partial string AdvancedSearchQuery { get; set; } = string.Empty;
    [Reactive] public partial string SeriesFilterText { get; set; } = string.Empty;
    [Reactive] public partial TsundokuFilter SelectedFilter { get; set; } = TsundokuFilter.None;
    [Reactive] public partial int SelectedFilterIndex { get; set; } = -1;
    [Reactive] public partial TsundokuSort SelectedSort { get; set; } = TsundokuSort.TitleAZ;
    [Reactive] public partial int SelectedSortIndex { get; set; } = 0;
    [Reactive] public partial int SelectedLangIndex { get; set; }
    [Reactive] public partial string NotificationText { get; set; } = string.Empty;
    [Reactive] public partial string AdvancedSearchQueryErrorMessage { get; set; } = string.Empty;
    [Reactive] public partial TsundokuLanguage SelectedLanguage { get; set; }
    [Reactive] public partial string SelectedPublisher { get; set; } = string.Empty;
    [Reactive] public partial bool IsFilteredEmpty { get; set; }

    public ReadOnlyObservableCollection<Series> UserCollection { get; }
    public ReadOnlyObservableCollection<string> AvailablePublishers => _sharedSeriesProvider.AvailablePublishers;
    public ReadOnlyObservableCollection<TsundokuTheme> SavedThemes => _userService.SavedThemes;
    public ReadOnlyObservableCollection<SavedShelf> Shelves => _userService.SavedShelves;
    public FilterBuilderViewModel FilterBuilder { get; } = new();
    public BulkEditViewModel BulkEdit { get; }
    public CardViewViewModel CardViews { get; }
    [Reactive] public partial SavedShelf? SelectedShelf { get; set; }

    public Interaction<EditSeriesInfoViewModel, MainWindowViewModel?> EditSeriesInfoDialog { get; } = new Interaction<EditSeriesInfoViewModel, MainWindowViewModel?>();

    public MainWindowViewModel(IUserService userService, ISharedSeriesCollectionProvider sharedSeriesProvider, BitmapHelper bitmapHelper, MangaDex mangaDex, AniList aniList, IUserBackupService userBackupService, BulkEditViewModel bulkEdit, CardViewViewModel cardViews) : base(userService)
    {
        BulkEdit = bulkEdit ?? throw new ArgumentNullException(nameof(bulkEdit));
        CardViews = cardViews ?? throw new ArgumentNullException(nameof(cardViews));
        _sharedSeriesProvider = sharedSeriesProvider ?? throw new ArgumentNullException(nameof(sharedSeriesProvider));
        _userBackupService = userBackupService ?? throw new ArgumentNullException(nameof(userBackupService));
        _bitmapHelper = bitmapHelper ?? throw new ArgumentNullException(nameof(bitmapHelper));
        _mangaDex = mangaDex ?? throw new ArgumentNullException(nameof(mangaDex));
        _aniList = aniList ?? throw new ArgumentNullException(nameof(aniList));

        // 1. Bind the UI-facing collection to the one provided by the shared service.
        UserCollection = _sharedSeriesProvider.DynamicUserCollection;

        // 2. Link the ViewModel's filter properties to the shared provider's properties.
        this.WhenAnyValue(x => x.SeriesFilterText)
            .Subscribe(text => sharedSeriesProvider.SeriesFilterText = text)
            .DisposeWith(_disposables);

        this.WhenAnyValue(x => x.SelectedFilter)
            .DistinctUntilChanged()
            .ObserveOn(TsundokuSchedulers.MainThread)
            .Do(filter => _logger.Info("Applying filter: {Filter}", filter))
            .Subscribe(filter =>
            {
                // First action: update the local index
                SelectedFilterIndex = TSUNDOKU_FILTER_DICT.TryGetValue(filter, out int index) ? index : -1;

                // Second action: update the shared provider
                _sharedSeriesProvider.SelectedFilter = filter;
            })
            .DisposeWith(_disposables);

        this.WhenAnyValue(x => x.SelectedSort)
            .DistinctUntilChanged()
            .ObserveOn(TsundokuSchedulers.MainThread)
            .Subscribe(sort =>
            {
                SelectedSortIndex = TSUNDOKU_SORT_DICT[sort];
                _sharedSeriesProvider.SelectedSort = sort;
            })
            .DisposeWith(_disposables);

        this.WhenAnyValue(x => x.SelectedPublisher)
            .DistinctUntilChanged()
            .Subscribe(publisher => _sharedSeriesProvider.SelectedPublisher = publisher)
            .DisposeWith(_disposables);

        // Wire FilterBuilder's synthesized query into the shared provider
        FilterBuilder.WhenAnyValue(x => x.SynthesizedQuery)
            .Subscribe(query =>
            {
                AdvancedSearchQuery = query;
                _sharedSeriesProvider.AdvancedSearchQuery = query;
            })
            .DisposeWith(_disposables);

        this.WhenAnyValue(x => x.AdvancedSearchQueryErrorMessage)
            .Subscribe(queryErrMsg => _sharedSeriesProvider.AdvancedSearchQueryErrorMessage = queryErrMsg)
            .DisposeWith(_disposables);

        this.WhenAnyValue(x => x.CurrentUser.Language)
            .DistinctUntilChanged()
            .ObserveOn(TsundokuSchedulers.MainThread)
            .Subscribe(lang =>
            {
                int newIndex = INDEXED_LANGUAGES[lang];
                if (SelectedLangIndex != newIndex)
                {
                    SelectedLangIndex = newIndex;
                }
            })
            .DisposeWith(_disposables);

        this.WhenAnyValue(x => x.SelectedShelf)
            .DistinctUntilChanged()
            .ObserveOn(TsundokuSchedulers.MainThread)
            .Subscribe(shelf =>
            {
                string query = shelf?.Query ?? string.Empty;
                AdvancedSearchQuery = query;
                _sharedSeriesProvider.AdvancedSearchQuery = query;

                _userService.UpdateUser(u => u.LastSelectedShelfId = shelf?.Id);

                if (shelf is not null)
                {
                    _logger.Info("Shelf \"{ShelfName}\" applied: {Query}", shelf.Name, shelf.Query);
                }
                else
                {
                    _logger.Info("Shelf cleared");
                }
            })
            .DisposeWith(_disposables);

        // Restore last-selected shelf on startup (once the user + shelves are loaded).
        this.WhenAnyValue(x => x.CurrentUser)
            .Where(user => user is not null)
            .Take(1)
            .ObserveOn(TsundokuSchedulers.MainThread)
            .Subscribe(user =>
            {
                Guid? lastId = user.LastSelectedShelfId;
                if (lastId is null || SelectedShelf is not null) return;
                SavedShelf? match = Shelves.FirstOrDefault(s => s.Id == lastId.Value);
                if (match is not null)
                {
                    SelectedShelf = match;
                }
            })
            .DisposeWith(_disposables);

        // Empty-state detection: fires whenever the filter surface changes OR the
        // filtered collection membership changes. True only when a filter is active
        // AND the resulting view has zero items.
        IObservable<Unit> collectionChanges = Observable
            .FromEventPattern<NotifyCollectionChangedEventHandler, NotifyCollectionChangedEventArgs>(
                h => ((INotifyCollectionChanged)UserCollection).CollectionChanged += h,
                h => ((INotifyCollectionChanged)UserCollection).CollectionChanged -= h)
            .Select(_ => Unit.Default)
            .StartWith(Unit.Default);

        IObservable<Unit> filterSurfaceChanges = this.WhenAnyValue(
                x => x.SeriesFilterText,
                x => x.AdvancedSearchQuery,
                x => x.SelectedFilter,
                x => x.SelectedPublisher,
                x => x.SelectedShelf,
                (_, _, _, _, _) => Unit.Default);

        Observable.CombineLatest(collectionChanges, filterSurfaceChanges, (_, _) => Unit.Default)
            .Throttle(TimeSpan.FromMilliseconds(50), TsundokuSchedulers.TaskPool)
            .ObserveOn(TsundokuSchedulers.MainThread)
            .Subscribe(_ => IsFilteredEmpty = UserCollection.Count == 0 && HasActiveFilter())
            .DisposeWith(_disposables);
    }

    private bool HasActiveFilter() =>
        !string.IsNullOrWhiteSpace(SeriesFilterText)
        || !string.IsNullOrWhiteSpace(AdvancedSearchQuery)
        || SelectedFilter != TsundokuFilter.None
        || !string.IsNullOrWhiteSpace(SelectedPublisher)
        || SelectedShelf is not null;

    public void ClearAllFilters()
    {
        SeriesFilterText = string.Empty;
        AdvancedSearchQuery = string.Empty;
        SelectedFilter = TsundokuFilter.None;
        SelectedPublisher = string.Empty;
        SelectedShelf = null;
        FilterBuilder.ClearAll();
    }

    public void SaveCurrentFilterAsShelf(string name)
    {
        string query = FilterBuilder.SynthesizedQuery;
        if (string.IsNullOrWhiteSpace(query))
        {
            _logger.Warn("Cannot save an empty filter as a shelf");
            return;
        }

        SavedShelf shelf = new() { Name = name.Trim(), Query = query };
        _userService.AddShelf(shelf);
        SelectedShelf = shelf;
    }

    public void DeleteShelf(SavedShelf shelf)
    {
        if (shelf is null) return;
        if (ReferenceEquals(SelectedShelf, shelf))
        {
            SelectedShelf = null;
        }
        _userService.RemoveShelf(shelf.Id);
    }

    public void RenameShelf(SavedShelf shelf, string newName)
    {
        if (shelf is null || string.IsNullOrWhiteSpace(newName)) return;
        _userService.RenameShelf(shelf.Id, newName.Trim());
    }

    public void SaveUserData() => _userService.SaveUserData();

    public bool ShouldShowChangelog()
    {
        string lastSeen = _userService.GetCurrentUserSnapshot()?.LastSeenAppVersion ?? string.Empty;
        return Changelog.ShouldShow(CUR_TSUNDOKU_VERSION, lastSeen);
    }

    public void MarkChangelogSeen() => _userService.UpdateUser(user => user.LastSeenAppVersion = CUR_TSUNDOKU_VERSION);

    public async Task CreateEditSeriesDialog(Series series) => await EditSeriesInfoDialog.Handle(new EditSeriesInfoViewModel(series, _userService, _sharedSeriesProvider));

    public void UpdateUserIcon(string filePath) => _userService.UpdateUserIcon(filePath);
    public void UpdateUserLanguage(TsundokuLanguage newLang) => _userService.UpdateUser(user => user.Language = newLang);

    /// <summary>
    /// Changes the cover for series
    /// </summary>
    /// <param name="series">The series to change the cover for</param>
    /// <param name="newCover">The new cover image</param>
    public void ChangeCover(Series series, Bitmap newCover) =>
        // Update Current Viewed Collection
        _userService.UpdateSeriesCoverBitmap(series.Id, newCover);

    public void DeleteSeries(Series series) => _userService.TrashSeries(series);

    public void UpdateSeriesCard(Series series) => _userService.AddSeries(series);

    public async Task RefreshSeries(Series originalSeries)
    {
        _logger.Info("Refreshing {series} ({id})", originalSeries.Titles[TsundokuLanguage.Romaji] + (originalSeries.DuplicateIndex == 0 ? string.Empty : $" ({originalSeries.DuplicateIndex})"), originalSeries.Id);

        Series? refreshedSeries = await Series.CreateNewSeriesCardAsync(
            _bitmapHelper,
            _mangaDex,
            _aniList,
            originalSeries.GetLinkId(),
            originalSeries.Format,
            originalSeries.MaxVolumeCount,
            originalSeries.CurVolumeCount,
            originalSeries.SeriesContainsAdditionalLanagues(),
            originalSeries.Publisher,
            originalSeries.Demographic,
            originalSeries.VolumesRead,
            originalSeries.Rating,
            originalSeries.Value,
            string.Empty,
            allowDuplicate: false,
            isRefresh: true,
            isCoverImageRefresh: originalSeries.IsCoverImageEmpty() || ((_userService.GetCurrentUserSnapshot()?.RefreshCovers ?? false) && !originalSeries.IsCustomCover),
            coverPath: originalSeries.Cover);

        _userService.RefreshSeries(originalSeries, refreshedSeries);
    }

    public void SaveOnClose()
    {
        _logger.Info("Closing Tsundoku");
        if (!isReloading)
        {
            _userService.SaveUserData();
            _userService.SaveBackupUserData();

            User? user = _userService.GetCurrentUserSnapshot();
            if (user is not null)
            {
                _userBackupService.CreateBackup(user.BackupFolderPath, user.BackupRetentionCount);
            }
        }
    }

    private void Dispose(bool disposing)
    {
        if (!_disposedValue)
        {
            if (disposing)
            {
                _disposables.Dispose();
                FilterBuilder.Dispose();
            }
            _disposedValue = true;
        }
    }
    
    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}