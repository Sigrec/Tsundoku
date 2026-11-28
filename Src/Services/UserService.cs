using System.Collections.ObjectModel;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using DynamicData;
using ReactiveUI;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using Avalonia.Media.Imaging;
using Tsundoku.Helpers;
using MangaAndLightNovelWebScrape.Websites;
using Tsundoku.ViewModels;
using Tsundoku.Converters;
using System.Text.Json.Nodes;
using static Tsundoku.Models.Enums.TsundokuLanguageModel;
using System.Diagnostics.CodeAnalysis;
using DynamicData.Kernel;
using static Tsundoku.Models.Enums.TsundokuFilterModel;
using ReactiveUI.SourceGenerators;
using Tsundoku.Models;

namespace Tsundoku.Services;

/// <summary>
/// Provides centralized access to user data, collection management, and theme operations.
/// </summary>
public interface IUserService : IDisposable
{
    /// <summary>Gets an observable stream of the current user, emitting on each change.</summary>
    IObservable<User?> CurrentUser { get; }

    /// <summary>Gets an observable stream of change sets for the user's series collection.</summary>
    IObservable<IChangeSet<Series, Guid>> UserCollectionChanges { get; }

    /// <summary>Gets an observable stream of change sets for the user's saved themes.</summary>
    IObservable<IChangeSet<TsundokuTheme, string>> SavedThemeChanges { get; }

    /// <summary>Gets an observable stream of change sets for the user's saved shelves (named filters).</summary>
    IObservable<IChangeSet<SavedShelf, Guid>> SavedShelfChanges { get; }

    /// <summary>Gets the sorted, read-only collection of saved shelves.</summary>
    ReadOnlyObservableCollection<SavedShelf> SavedShelves { get; }

    /// <summary>Adds or updates a saved shelf.</summary>
    void AddShelf(SavedShelf shelf);

    /// <summary>Removes the shelf with the given id.</summary>
    void RemoveShelf(Guid shelfId);

    /// <summary>Renames an existing shelf.</summary>
    void RenameShelf(Guid shelfId, string newName);

    /// <summary>Number of days a trashed series is retained before being auto-purged.</summary>
    int TrashRetentionDays { get; }

    /// <summary>Read-only observable collection of trashed series, newest first.</summary>
    ReadOnlyObservableCollection<TrashedSeries> Trash { get; }

    /// <summary>Moves the series to the trash (soft delete). Cover file is preserved for restore.</summary>
    void TrashSeries(Series series);

    /// <summary>Restores a trashed series back to the active collection.</summary>
    void RestoreSeries(Guid seriesId);

    /// <summary>Permanently removes a trashed series and deletes its cover file.</summary>
    void PurgeSeries(Guid seriesId);

    /// <summary>Permanently removes every entry in the trash.</summary>
    void EmptyTrash();

    /// <summary>Purges trash entries older than <see cref="TrashRetentionDays"/>. Called on startup.</summary>
    void PurgeExpiredTrash();

    /// <summary>Applies an update action to the current user and notifies subscribers.</summary>
    /// <param name="updateAction">The action to apply to the current user.</param>
    void UpdateUser(Action<User> updateAction);

    /// <summary>Loads user data from disk, creating a default user if none exists.</summary>
    Task LoadUserDataAsync();

    /// <summary>Re-runs the schema migration on the current UserData.json and reloads.</summary>
    Task RepairUserDataAsync();

    /// <summary>Persists the specified user data to disk.</summary>
    /// <param name="user">The user to save.</param>
    void SaveUserData(User? user);

    /// <summary>Persists the current user data to disk.</summary>
    void SaveUserData();

    /// <summary>Persists a backup copy of the current user data to UserData_Backup.json.</summary>
    void SaveBackupUserData();

    /// <summary>Imports user data from an external JSON file, backing up the current data first.</summary>
    /// <param name="filePath">The path to the JSON file to import.</param>
    Task ImportUserDataFromJsonAsync(string filePath);

    /// <summary>Updates the current user's icon from the specified image file.</summary>
    /// <param name="filePath">The path to the image file to use as the user icon.</param>
    void UpdateUserIcon(string filePath);

    /// <summary>Gets a snapshot of the current user.</summary>
    /// <returns>The current user, or <c>null</c> if no user is loaded.</returns>
    User? GetCurrentUserSnapshot();

    /// <summary>Gets the index of the currently active theme in the sorted saved themes list.</summary>
    /// <returns>The zero-based index of the current theme.</returns>
    uint GetCurrentThemeIndex();

    /// <summary>Finds a series in the collection by its cover file path.</summary>
    /// <param name="coverPath">The cover file name to search for.</param>
    /// <returns>The matching series, or <c>null</c> if not found.</returns>
    Series? GetSeriesByCoverPath(string coverPath);

    /// <summary>Gets the current user's preferred display language.</summary>
    /// <returns>The user's selected language.</returns>
    TsundokuLanguage GetLanguage();

    /// <summary>Checks whether a duplicate of the specified series already exists in the collection.</summary>
    /// <param name="series">The series to check for duplicates.</param>
    /// <returns><c>true</c> if a duplicate exists; otherwise, <c>false</c>.</returns>
    bool DoesDuplicateExist(Series series);

    /// <summary>Gets a read-only snapshot of the user's series collection.</summary>
    /// <returns>The user's series collection.</returns>
    IReadOnlyList<Series> GetUserCollection();

    /// <summary>Gets the number of series currently in the collection.</summary>
    /// <returns>The collection count.</returns>
    int GetCurCollectionCount();

    /// <summary>Gets or sets the index of the currently selected theme in the UI.</summary>
    uint SelectedThemeIndex { get; set; }

    /// <summary>Gets the sorted, read-only collection of saved themes.</summary>
    ReadOnlyObservableCollection<TsundokuTheme> SavedThemes { get; }

    /// <summary>Gets an observable stream of the currently active theme.</summary>
    IObservable<TsundokuTheme?> CurrentTheme { get; }

    /// <summary>Sets the current theme and updates the user's main theme preference.</summary>
    /// <param name="theme">The theme to activate.</param>
    void SetCurrentTheme(TsundokuTheme theme);

    /// <summary>Sets the current theme by name, updating the user's main theme preference.</summary>
    /// <param name="themeName">The name of the theme to activate.</param>
    void SetCurrentTheme(string themeName);

    /// <summary>Overrides the current theme for preview purposes without updating the user's saved preference.</summary>
    /// <param name="theme">The theme to preview.</param>
    void OverrideCurrentTheme(TsundokuTheme theme);

    /// <summary>Gets a snapshot of the currently active theme.</summary>
    /// <returns>The current theme, or <c>null</c> if none is active.</returns>
    TsundokuTheme? GetCurrentThemeSnapshot();

    /// <summary>Gets the user's main (default) theme from the saved themes list.</summary>
    /// <returns>The main theme, or the first available theme if the main theme is not found.</returns>
    TsundokuTheme? GetMainTheme();

    /// <summary>Adds a series to the user's collection.</summary>
    /// <param name="series">The series to add.</param>
    /// <param name="allowDuplicate">If <c>true</c>, allows adding even if a duplicate exists.</param>
    /// <returns><c>true</c> if the series was added; <c>false</c> if it was a duplicate and not allowed.</returns>
    bool AddSeries(Series? series, bool allowDuplicate = false);

    /// <summary>Refreshes an existing series in the collection with updated data.</summary>
    /// <param name="originalSeries">The original series to update.</param>
    /// <param name="refreshdSeries">The refreshed series data to apply.</param>
    /// <returns><c>true</c> if the refresh succeeded; <c>false</c> otherwise.</returns>
    bool RefreshSeries(Series originalSeries, Series? refreshdSeries);

    /// <summary>Updates the cover bitmap for the series with the specified ID.</summary>
    /// <param name="seriesId">The unique identifier of the series.</param>
    /// <param name="bitmap">The new cover bitmap.</param>
    void UpdateSeriesCoverBitmap(Guid seriesId, Bitmap bitmap);

    /// <summary>Loads the cover bitmap for the given series on demand (reference-counted).</summary>
    /// <param name="seriesId">The unique identifier of the series.</param>
    void LoadSeriesCover(Guid seriesId);

    /// <summary>Releases the cover bitmap for the given series (reference-counted, disposes at zero).</summary>
    /// <param name="seriesId">The unique identifier of the series.</param>
    void ReleaseSeriesCover(Guid seriesId);

    /// <summary>Removes the specified series from the user's collection and disposes it.</summary>
    /// <param name="series">The series to remove.</param>
    void RemoveSeries(Series series);

    /// <summary>Adds or updates a theme in the user's saved themes collection.</summary>
    /// <param name="theme">The theme to add or update.</param>
    void AddTheme(TsundokuTheme theme);

    /// <summary>Removes the specified theme from the user's saved themes.</summary>
    /// <param name="theme">The theme to remove.</param>
    void RemoveTheme(TsundokuTheme theme);

    /// <summary>Removes the theme with the specified name from the user's saved themes.</summary>
    /// <param name="themeName">The name of the theme to remove.</param>
    void RemoveTheme(string themeName);

    /// <summary>Exports the current theme as a JSON file to the themes folder.</summary>
    /// <param name="fileName">The base file name for the exported theme (without extension).</param>
    void ExportTheme(string fileName);

    /// <summary>Imports a theme from a JSON file and adds it to the saved themes.</summary>
    /// <param name="themeFilePath">The path to the theme JSON file.</param>
    Task ImportThemeAsync(string themeFilePath);

    /// <summary>Clears all series from the user's collection cache.</summary>
    void ClearUserCollection();
}

/// <summary>
/// Core service that manages user data, series collection, and theme state.
/// </summary>
public sealed partial class UserService : ReactiveObject, IUserService, IDisposable
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

    // Default user values
    private const string DefaultUserName = "UserName";
    private const string DefaultThemeName = "Default";
    private const string DefaultCollectionDisplay = nameof(Models.Enums.CardViewMode.Standard);
    private const string DefaultCurrencySymbol = "$";
    private const string DefaultCurrencyFormat = "$0.00";
    private readonly BehaviorSubject<User?> _userSubject = new(null);
    public IObservable<User?> CurrentUser => _userSubject.AsObservable();

    private readonly BehaviorSubject<TsundokuTheme?> _currentThemeSubject = new(null);
    public IObservable<TsundokuTheme?> CurrentTheme => _currentThemeSubject.AsObservable();


    private readonly SourceCache<Series, Guid> _userCollectionSourceCache = new(s => s.Id);
    public IObservable<IChangeSet<Series, Guid>> UserCollectionChanges => _userCollectionSourceCache.Connect();

    private readonly Dictionary<Guid, int> _coverRefCounts = [];
    private readonly HashSet<Guid> _coversLoading = [];
    private readonly Lock _coverRefLock = new();
    private readonly SourceCache<TsundokuTheme, string> _savedThemesSourceCache = new(t => t.ThemeName);
    public IObservable<IChangeSet<TsundokuTheme, string>> SavedThemeChanges => _savedThemesSourceCache.Connect();

    private readonly SourceCache<SavedShelf, Guid> _savedShelvesSourceCache = new(s => s.Id);
    public IObservable<IChangeSet<SavedShelf, Guid>> SavedShelfChanges => _savedShelvesSourceCache.Connect();

    private readonly SourceCache<TrashedSeries, Guid> _trashSourceCache = new(t => t.Series.Id);
    private readonly ReadOnlyObservableCollection<TrashedSeries> _trash;
    public ReadOnlyObservableCollection<TrashedSeries> Trash => _trash;
    public int TrashRetentionDays => 30;

    // private readonly ReadOnlyObservableCollection<Series> _userCollection;
    private readonly ReadOnlyObservableCollection<TsundokuTheme> _savedThemes;
    private readonly ReadOnlyObservableCollection<SavedShelf> _savedShelves;
    public ReadOnlyObservableCollection<SavedShelf> SavedShelves => _savedShelves;

    [Reactive] public partial string SeriesFilterText { get; set; } = string.Empty;
    [Reactive] public partial TsundokuFilter SelectedFilter { get; set; } = TsundokuFilter.None;
    [Reactive] public partial uint SelectedThemeIndex { get; set; }

    private readonly CompositeDisposable _disposables = [];
    private bool _disposed = false;

    public UserService()
    {
        _userSubject
            .Where(user => user is not null)
            .Select(user => user!.MainTheme)
            .DistinctUntilChanged()
            .Subscribe(mainThemeName =>
            {
                Optional<TsundokuTheme> lookupTheme = _savedThemesSourceCache.Lookup(mainThemeName);
                TsundokuTheme? theme;

                if (!lookupTheme.HasValue)
                {
                    // Fall back to the first available theme, if any
                    theme = _savedThemes!.AsValueEnumerable().FirstOrDefault();

                    User user = _userSubject.Value!;
                    if (theme is not null)
                    {
                        _logger.Warn("MainTheme '{MainThemeName}' not found, defaulted to '{ThemeName}'.", mainThemeName, theme.ThemeName);
                    }
                    else
                    {
                        theme = TsundokuTheme.DEFAULT_THEME;
                        _logger.Warn("No themes available to fallback to, adding default theme");
                    }

                    user.MainTheme = theme.ThemeName;
                    _userSubject.OnNext(user);
                }
                else
                {
                    theme = lookupTheme.Value;
                }

                _currentThemeSubject.OnNext(theme);
                _logger.Info("Set Theme to '{ThemeName}'", theme?.ThemeName ?? "null");
            })
            .DisposeWith(_disposables);

        SavedThemeChanges
            .SortAndBind(out _savedThemes, new TsundokuThemeComparer(TsundokuLanguage.English))
            .ObserveOn(TsundokuSchedulers.MainThread)
            .Subscribe()
            .DisposeWith(_disposables);

        SavedShelfChanges
            .SortAndBind(
                out _savedShelves,
                Comparer<SavedShelf>.Create((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase)))
            .ObserveOn(TsundokuSchedulers.MainThread)
            .Subscribe()
            .DisposeWith(_disposables);

        _trashSourceCache.Connect()
            .SortAndBind(
                out _trash,
                Comparer<TrashedSeries>.Create((a, b) => b.DeletedAtUtc.CompareTo(a.DeletedAtUtc)))
            .ObserveOn(TsundokuSchedulers.MainThread)
            .Subscribe()
            .DisposeWith(_disposables);
    }
    public ReadOnlyObservableCollection<TsundokuTheme> SavedThemes => _savedThemes;

    public async Task LoadUserDataAsync()
    {
        _logger.Info("Attempting to load user data...");
        string userDataFilePath = AppFileHelper.GetUserDataJsonPath();

        if (!File.Exists(userDataFilePath))
        {
            User defaultUser = CreateDefaultUser();
            SaveUserData(defaultUser);
            RefreshSourceCache(defaultUser);
            _userSubject.OnNext(defaultUser);
            PurgeExpiredTrash();
            _logger.Info("Finished Loading \"{UserName}'s\" Data!", defaultUser.UserName);
            return;
        }

        User loadedUser;
        bool needsSave = true;
        FileInfo fileInfo = new(userDataFilePath);
        if (fileInfo.Length == 0)
        {
            _logger.Debug("Json is Empty Creating Default User");
            loadedUser = CreateDefaultUser();
        }
        else
        {
            try
            {
                JsonNode? userData;
                await using (FileStream stream = new(userDataFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, options: FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    userData = await JsonNode.ParseAsync(stream);
                }

                if (userData is not null)
                {
                    needsSave = User.UpdateSchemaVersion(userData, false);
                    loadedUser = userData.Deserialize(UserModelContext.Default.User)!;
                }
                else
                {
                    _logger.Debug("Json is Malformed Creating Default User");
                    loadedUser = CreateDefaultUser();
                }
            }
            catch (JsonException ex)
            {
                _logger.Error(ex, "UserData.json is corrupted, backing up and creating default user");
                try
                {
                    string backupPath = userDataFilePath + ".corrupted";
                    File.Move(userDataFilePath, backupPath, true);
                    _logger.Info("Corrupted file backed up to {BackupPath}", backupPath);
                }
                catch (Exception backupEx)
                {
                    _logger.Warn(backupEx, "Failed to backup corrupted UserData.json");
                }
                loadedUser = CreateDefaultUser();
            }
        }

        RefreshSourceCache(loadedUser);
        _userSubject.OnNext(loadedUser);
        PurgeExpiredTrash();
        if (needsSave)
        {
            SaveUserData();
        }
        _logger.Info("Finished Loading \"{UserName}'s\" Data!", loadedUser.UserName);
    }

    public async Task RepairUserDataAsync()
    {
        string userDataFilePath = AppFileHelper.GetUserDataJsonPath();
        if (!File.Exists(userDataFilePath))
        {
            _logger.Warn("No UserData.json found to repair");
            return;
        }

        try
        {
            JsonNode? userData;
            await using (FileStream stream = new(userDataFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, options: FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                userData = await JsonNode.ParseAsync(stream);
            }

            if (userData is null)
            {
                _logger.Warn("UserData.json is malformed, cannot repair");
                return;
            }

            // Force re-run of all migrations in the current major version (e.g., 6.0 → 6.x)
            double currentMajor = Math.Floor(ViewModelBase.SCHEMA_VERSION);
            userData[nameof(User.DataVersion)] = currentMajor - 0.1;
            _logger.Info("Forcing re-run of all v{Major}.x schema migrations", currentMajor);

            User.UpdateSchemaVersion(userData, false);
            await LoadUserDataAsync();
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to repair user data");
        }
    }

    public uint GetCurrentThemeIndex()
    {
        TsundokuTheme? current = GetCurrentThemeSnapshot();
        if (current is null) return 0;

        string currentName = current.ThemeName;
        for (int i = 0; i < _savedThemes.Count; i++)
        {
            if (_savedThemes[i].ThemeName.Equals(currentName, StringComparison.Ordinal))
            {
                return (uint)i;
            }
        }

        return 0;
    }


    public int GetCurCollectionCount() => _userCollectionSourceCache.Count;

    /// <summary>
    /// Resolves cover file paths, renames non-PNG fallbacks to .png, and recycles orphaned cover files.
    /// Covers of series in the trash are kept, so restoring a series brings its cover back; they're
    /// deleted when the series is purged. Does NOT materialize bitmaps — those are lazy-loaded per card
    /// via <see cref="LoadSeriesCover"/>.
    /// </summary>
    private static void SyncCoverFilesAndCleanupOrphans(SourceCache<Series, Guid> userCollection, IEnumerable<string> trashedCovers)
    {
        string[] coverFilesList = [ ..Directory
            .EnumerateFiles(AppFileHelper.GetCoversFolderPath(), "*.*", SearchOption.TopDirectoryOnly)];

        Dictionary<string, string> coverFiles = coverFilesList
            .AsValueEnumerable()
            .Where(file => AppFileHelper.VALID_IMAGE_EXTENSIONS.Contains(Path.GetExtension(file)))
            .ToDictionary(
                f => Path.GetFileNameWithoutExtension(f),
                f => f,
                StringComparer.OrdinalIgnoreCase
            );

        userCollection.Edit(innerCache =>
        {
            foreach (Series curSeries in innerCache.Items)
            {
                string? fullCoverPath = AppFileHelper.GetFullCoverPath(curSeries.Cover);
                if (string.IsNullOrEmpty(fullCoverPath))
                    return;

                bool hasPngExtension = Path.GetExtension(curSeries.Cover).Equals(".png", StringComparison.OrdinalIgnoreCase);
                string baseName = Path.GetFileNameWithoutExtension(curSeries.Cover);

                if (hasPngExtension && File.Exists(fullCoverPath))
                {
                    continue; // File is fine; bitmap will be loaded on demand.
                }

                _logger.Debug("'.png' Extension file not found for {title} or File Does Not Exist, Searching for Another Valid File...", curSeries.Titles[TsundokuLanguage.Romaji]);
                if (coverFiles.TryGetValue(baseName, out string? fallbackPath))
                {
                    string targetPngPath = Path.ChangeExtension(fallbackPath, ".png");
                    try
                    {
                        if (!string.Equals(fallbackPath, targetPngPath, StringComparison.OrdinalIgnoreCase))
                        {
                            File.Move(fallbackPath, targetPngPath, overwrite: true);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn(ex, "Failed to rename fallback cover {Fallback} to {Target}", fallbackPath, targetPngPath);
                    }

                    if (!hasPngExtension)
                    {
                        curSeries.Cover = Path.ChangeExtension(curSeries.Cover, ".png");
                    }
                }
                else
                {
                    if (!hasPngExtension)
                    {
                        curSeries.Cover = Path.ChangeExtension(curSeries.Cover, ".png");
                    }
                    _logger.Warn("{name} {format} Series cover image {image} does not exist", curSeries.Titles[TsundokuLanguage.Romaji], curSeries.Format, curSeries.Cover);
                }
            }

            string[] collectionCovers = [.. innerCache.Items.Select(series => series.Cover)];

            // Only clean up orphaned covers if the collection is non-empty
            // (prevents wiping all covers when loading a corrupted/empty user file)
            if (!collectionCovers.Any(cover => !string.IsNullOrWhiteSpace(cover)))
            {
                _logger.Warn("Collection is empty — skipping orphaned cover cleanup to prevent data loss");
                return;
            }

            foreach (string filePath in FindOrphanedCoverFiles(coverFilesList, collectionCovers.Concat(trashedCovers)))
            {
                AppFileHelper.RecycleFile(filePath);
            }
        });

        _logger.Info("Cover file sync complete (lazy load enabled)");
    }

    /// <summary>Cover files whose name isn't used by any of <paramref name="keptCovers"/> (collection and trash covers).</summary>
    public static IEnumerable<string> FindOrphanedCoverFiles(IEnumerable<string> coverFiles, IEnumerable<string> keptCovers)
    {
        HashSet<string> kept = new(keptCovers.Where(cover => !string.IsNullOrWhiteSpace(cover)), StringComparer.OrdinalIgnoreCase);
        return coverFiles.Where(filePath => !kept.Contains(Path.GetFileName(filePath)));
    }

    private static Bitmap GenerateCoverBitmap(Series series, string fullCoverPath, bool isPngExtension)
    {
        int targetWidth = LEFT_SIDE_CARD_WIDTH * BITMAP_SCALE;
        using FileStream sourceStream = new(fullCoverPath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, options: FileOptions.SequentialScan);
        Bitmap decoded = Bitmap.DecodeToWidth(sourceStream, targetWidth, BitmapInterpolationMode.HighQuality);

        string savePath = isPngExtension ? fullCoverPath : Path.ChangeExtension(fullCoverPath, ".png");
        if (!isPngExtension || decoded.PixelSize.Width != targetWidth)
        {
            decoded.Save(savePath, PngBitmapEncoderOptions.Default);
            _logger.Debug("Saved {Title} cover at {Width}px to {Path}", series.Titles[TsundokuLanguage.Romaji], decoded.PixelSize.Width, savePath);
        }
        return decoded;
    }

    public Series? GetSeriesByCoverPath(string coverPath)
    {
        return string.IsNullOrWhiteSpace(coverPath)
            ? null
            : _userCollectionSourceCache.Items
            .AsValueEnumerable()
            .FirstOrDefault(series => string.Equals(series.Cover, coverPath));
    }

    private void RefreshSourceCache(User? user)
    {
        if (user!.SavedThemes is not null)
        {
            _savedThemesSourceCache.Clear();
            _savedThemesSourceCache.AddOrUpdate(user!.SavedThemes);
        }
        if (user!.UserCollection is not null)
        {
            foreach (Series s in user!.UserCollection)
            {
                if (!string.IsNullOrEmpty(s.Description))
                {
                    string collapsed = s.Description.CollapseExcessNewlines();
                    if (!ReferenceEquals(collapsed, s.Description))
                    {
                        s.Description = collapsed;
                    }
                }
            }
            _userCollectionSourceCache.Clear();
            _userCollectionSourceCache.AddOrUpdate(user!.UserCollection);
            SyncCoverFilesAndCleanupOrphans(_userCollectionSourceCache, (user.TrashedSeries ?? []).Select(t => t.Series.Cover));
        }
        if (user!.SavedShelves is not null)
        {
            _savedShelvesSourceCache.Clear();
            _savedShelvesSourceCache.AddOrUpdate(user!.SavedShelves);
        }
        if (user!.TrashedSeries is not null)
        {
            _trashSourceCache.Clear();
            _trashSourceCache.AddOrUpdate(user!.TrashedSeries);
        }
    }

    private static User CreateDefaultUser()
    {
        _logger.Info("Creating New User");
        User user = new(
                    DefaultUserName,
                    TsundokuLanguage.Romaji,
                    DefaultThemeName,
                    DefaultCollectionDisplay,
                    ViewModelBase.SCHEMA_VERSION,
                    DefaultCurrencySymbol,
                    DefaultCurrencyFormat,
                    Region.America,
                    new Dictionary<string, bool>
                    {
                        { BooksAMillion.TITLE, false },
                        { KinokuniyaUSA.TITLE , false }
                    },
                    [],
                    []
                );
        user.SavedThemes.Add(TsundokuTheme.DEFAULT_THEME);
        user.UserIcon = BitmapConverter.BytesToBitmap(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAEcAAABHCAYAAABVsFofAAAABHNCSVQICAgIfAhkiAAAED9JREFUeJztm3uUV9V1xz/73Pt7DMwMjDgQnipIfIvGEGN8RLpQCahRUbMaW7KaGqXVYDSJ7cpKWq1Lm7Y\u002BokajISpqdSkpacW3tvgKGmJQKooKIhJkeDrDMK/f657dP\u002B49997fQIT5zbDsH7NnrZnfvfecc\u002B/ev72/\u002B7v3uQODMiiDMiiDMiiDMijVoqqiqmYPYz71\u002Bv8H2ScPWN767NHBx49/pJuePnB314Mtz11a\u002BfjJlfvi3gMp\u002B\u002BbbK9s6UcYH5dKK8tZnZrjTqmrKLU9cbwtdtxmCCfvk3gMo/r5YNOODLSqCHUZPYXHQ8sTlxmQeKm9cfKMJuFQwolDcF/ceSNknnlMpWOOWFySj5crdlXJhtRfYuYIVAOy\u002BuPPAivR/iQu8EQds\u002BeqQrH7HIA0qyrQTJg2/95/OPRFAAVQRiY9QFbpKleCoWbc/LQKiqtbYaoMZjY4lXMB4AoJaq/GDGxGsCGptSViqO9vv2LLlra7\u002B6xRKf8PKjDtk62LfMzNFQTV83h0dScQIoCgoiIBVRVAqFeuJZ84MBymCQQygEprQEB6DWwEUjO\u002BhgCDhWSMIHkOwZ9umpquHZE88unvD0pZ\u002B6gX00zjjJk/7QdbozEtGdHJWQw95A4KSHZMDQNUiIogIqiBOQzEMkYAlk7Y6FcNxgIaDMAiqigqEHqPhOtjI3SU8L4oorCn6zGtpGjEi79/XDWf0Ry8nNRtnzOdPPCnj6bVfHlpkzvCuUHkJ/cQ3irpQ0lAphOhcEsl1Blxkizj/0Ejt6DgyCGH8xWMjZ4zOKUfly0zOVVhp/Ynx9H5KTcYZM\u002BasIVmv8\u002B5RmSB/3agdWIWPWjsplAOsQs5sZvwbrycT4kcNA0JFsd1l1rW0RoaT0Ii70ynyHETDkIuMHjsh4ZeSzXgY3Q/RgUsytRhHMvU7FnriHX7l/u1kUfyDx/Hlb58e64ECgQIBiSaAMWBt7A0T750XnlM3oFd\u002BcAtG18MQ3NWAhY4iy/5\u002BAcVyBR1AdtLnlQ488NSc8c20GQ3dnDSkBL6P/8WJdK5cGylKjBPgnCLCCxdWSsoOkfJO59Rf1WS\u002BQbCEBkIBEy7gNQ5h6OgR5BrroI0BJSd9Nk6p1GFydY35bYEhUMWUAwoPvxxeTBnA6ZjGGdXkGw/DQbFa7S1pTKoaL9XjkvtYMldfgLucNZIpPXPbxRkpPlzR3BcspjU34/J3\u002Bqon1Ig5qvB6d5bz/9jMSD9IpdYIN2P3T01IeVNktRhZezuTOIqTcqPwk8VlKUSZnLNc2bQDCQJAsCg/OPPI8V658suK8c8VrZzii7Tqsw8cJmfM6TP/qTFALX/Z2MnqUoa15Qyt1mfK50fheU55RSPvSXiOxEaoiqrYkC5Bp/BFJQyTFJi7sN2weScb2jr5bhMQ3au5oY6/PnkSBIqx\u002BrVo3tCy334JcEtftazROIYp\u002BSLfaergrrYGflNo4t7rv05j3k8pbqiivCIRwbOIeKBB1RgVQaIwUnG\u002BYsJxLneLgA2v//zR5dzz4NKqp2puzLtsH2O2AMbaL9WiZU3Gkdi9wz9CqJiq4yVujIn8IgJRkYiWOA0i48WGiQMLUFSD8MgZTaszlRjBGzsaDQyq0FUqp9aO7hAC\u002BmYAXfrAyIqxk33bs0ZO/Jute9KzJmy3sX9ELNWFgpheyVhTVxXUuk9pFcMwxJHA0ICqCdaAO7Zx2E0a1cCSa85k7NfPxi\u002BM4Jg53\u002BTYoybSVgpAoOvjjQRBBRGseLIsePzmN2zr9hazrfW3tq3wcfnZ22/YJ8ZxTNgpL6QRhJRCNh6vCKqRWUXpLdUrJDGhkeFIZytVdnQVyYggVhFVckPquGT64dhKAKq0Ln2NcusO1KpSChYoHIviRfMz4pk39qRnjazAhM8qEn2XWv3wQGeh7AIq8TM3JuX6zq82buvkk/YeSpWArlKF1p3FOKO9uXpr9TyF8w8dydCsFx8D2EKBppyPDQI0CAiKRQTxgu6enNheX0ixtEBfumvyp2tZi2hMx\u002BLfIawIS9/eRFuhzPSLH2Ld5g4QYc6PF9NTsbz6zmaef309gYZVeHh7QUW46YHf8eATK1mxeivX/XIpf/ez/0GA36/azNxrn6Stq8TOriLligUBr1yJNEjoQctz/826\u002Bfex/qFHqbS2senxJ9nw9DP88eFHsNZWGVdUc9ie8sAbJzVNIhIXAq9l1Zot/MOtL3DNd0/l\u002Bvmv0FG0vPvBNjIZj8kT9uMntyzh9keWA5adhRLnfW8h5bIlCAICC8cd9jmumnM8d/xoBjsLFX544/MMa6xj1tyH\u002BMq3HuCuRSsAeKW1iPbyxHFnfo1x35iN7epCRDBWyQ5r5IA5FyGeQ6vwu7RZ/zqZduVHn6ZlPwqR6ionxBXDjJMmsXLNNqZPPYCjD27mnkXLmXrUGDyguSHL03dfRKlcwYrhpgW/AxGMEawV7l20nCXL1jHrlMlcMnsK3/j\u002BIs477TCu\u002BPOpdPSUOWXOfZx83AQQWLmhjRt\u002B8SY3HlvHmOOPwOsuM3xkM5nGBiSTQUslUKX\u002B4IPx/AwW22Z87zlreFfVW5w9fd6be9KwH8YJQTYmFhqm7/HNDdx29WkIUChb/uPZVdz0w9ORCJz3a8hTqATcMP\u002B3vLZiAwtvno1nQgz7q9nHMfXw0fzXkvcplC3zr5nF2OZ6ykHA9fOXcvShozli4oiIUAqbW7vY9NrbDD9yDM37jwMjdHz4Ed6IEYw85US6N7bQuvQ16s49G6OmSUUCX80tMnPezr3RsHaeI64ITPiOE6vw1pqtzL32CS6\u002B8Iscf\u002BRoVJXt7QWWv7uZmxa8yv7Dh/Dv/3ouw4dkUVGMQMYTTj1uAl89bjwCNOQzbGnr5uePLOet1ZtYdPMF\u002BBHGuOZXLpdh1H5jyebyYBWTyzH\u002BnDMREfIj9sOvHxo/n1TsNyse24Er9kbPmjAn5i2SZCBXJAqwrqWNv73uaa6Z92dcfM7RISYorFi9lVsWLOXHc6fx8E/PYWRjPlpQyed9shkv7Oyl7jPnR4/R2t7Dk3deRF3WwyGciKIKo089kWw\u002BH/WDoGHsWIwYVGwbIgybNBGTKk\u002BM6lx9Z2F2b/SsPaw0ImskVbiTSWObWPKri6jL\u002BalejjB96oFMnzqhCqvc3\u002BsuOzXKIikcAx679UJyGQ9sUDXeKTvsc6OSTkf0HBaL9f3L/EBuQu3oOEuFTewsO9rGA2v3pGJt2UpMUiZUlQOJ5HO97K6O9fQyTDTX9zwyvlc9Bchl/cj4rjANf7s1WlaspBxUqFQCQLFqwfNasuo9Scb7tzDyxbUL3re\u002Bt5rhTRv2Rs2aW0MhDqf9xTk8KSdOJCGD7sd1MdJKV3uNC5XdNEHikW1vr\u002BLjlvfo2L6Voiqvfti6vQdzjMyct9OcfvnPyGUuE0/WK0olw\u002BzMzCsOkSMuLO2NjjUCchhOStpjEsxJKxmfU1c29DZbMr93szSkB6mGu7iWaYphW6jL\u002BKx\u002B7Cn\u002BuaWJt7pl5/r3XtkezVfgTlX9BS/eOcqfdtnmvujZr4ar6\u002Ba5fSn32J1dJQrFsutxRkoSKZZqPxACuRGhd2D23qmowg1Venoq0WEIzrZUplQqA7tibWSkPhkG\u002BkkCIWwjaCqj/8v9y3ho8QrKpaiR7rJYr8\u002B4Pam4xoxr8rg4VTWpbRhNYpbQePm4wxitL4B4uwJgjVJjm9TVVmFucIB5\u002B6PL\u002BdXCPzDloAa\u002BNW0cJq57NARxtVUYE2J50nQPbZbaY5Bocy/6cRt9iPD8ik946Y1Nsb3CzWJgFx\u002BsXWrzHBPieLpBpSiLnnuXIybUc8elR5JraMTzM1ThA9Upvyqn9zptSe1YuHtoUuiuaVVeemMTJn4HKgH6gZLaADnx5lgCDBs372DWjAMYOqKZhnEHYMvlVMMwNUNcYziV2xxqIwm\u002BpPEpfU6VbMP2\u002BFDi0MK1CwdEagur1Od459qESgowdMx4sFDc1pJ0/1QRY8LaImqtJoYjDr1kO6ZX7nJ2iq4FXTuj06HxBMHqgNqmxrCKM1OSZn21jB8zjNfW9kQYYhkyZkK1JVWJm\u002BriEb2WQbp9ighiwTVjMYLYqMB17REBr/6TZEkbPo2E4z9bQE5niLilAvzFWVO44e6XmX3VImadcjAZL/R5kfRbEr2pY3qLN/KmKsadjE7Pfev9LcmV1HD5rMMqll5lw7D6HJ5nePu9Ftau3oggeBK\u002BNGIROoOUJR0hdJCyi9lCSZktuS2hBzYYx7ITEBy4XDUQPCf11Pf85g0OyZa466B2sqRQQ4RiucKqlh2MG15PTF5gF2\u002BKESfFf9zvNIz/ur2e/\u002BwM2xGG3v41MFJj\u002BZACSZvQ/p5CwDH5AJ\u002BQ6qf3ugOFjPFoHDcSwfGXCMijloZGRE4wWEMKkyKwtjY2QnaDQofbIHbPoyDmMyaBDpGjulWqriS0v\u002BqlAIB8ltE/uSqiSZEO8Z55eiDJuhEbVPdeXTR22KPL4f5XQts5BtVr06\u002B/UnO2CulG70o5zhm7bYJpqULbr5/AGJMigDZO65oqTqsTeVJcOOlZ2YYJ94ec44WzPmtArt7ES0h7LuOxozPsu6mNWqlhfg43YoISPS\u002B8gmeiuj5lgXSTKy0aV1upc6qU2xtR6kmhFHaXr6p/UmNYBdEzJe0DUeX8M47gp/Nbmf7\u002BcLyIlkikuSjsrDQTdMSvTbjFIhJX3bLQ\u002BLerPKPQij0TGiSIlxEEg8ZbRQMhtXmOmF16LypCoRzukVWy9Qwf2VxVOglQL\u002BkwS2WgFPsNs7xGWV7iqsKKxgWuqtLR3o7d8UlIQqP2aBkDQqUWnXYn/SsfUjuIRuGpFz\u002BgqXkEJ582HRETe0x6vJpofzt6FzCNJRE5SKp0YHehBsKaVavYsOITbNT8eifI82GQo1QJlv7JaX2UmjuBElV8EaSgQGd3kcbhzeRzHt\u002BfOSwEzPSuZJpOV7E6GxajaVKZrqXEYVQMYtyndTy4grg3dE93M4EtflCg9L1adNqd1JitbFT59KJvUQvDN8L\u002B9T6qQs\u002B2jRAEqWLT5Z9U2ECVsYSoceVeq4028Ui9F\u002BSXO8O7Kry\u002Bavs/bvik1FIolxe3rl22Vxt2eyN9No4xWUVMwitSdV61qUJUqRs5OqHRMaDurnZKX6suFsI3vJwbhXPN0JZwP1yEuhd/f/\u002B6dzet76sue5I\u002BG8f3c4pIpS2QbPiscRVKLpuhWCjSVVTueqGdvJe6jGDVxmES/z\u002BEKzbZDcZEBolB2Z0XYcX6bodZmjHlvdpN6LOufZ3w0UfN5YMO37751rbhEw7NRW9wiFBBOH7KeBY\u002B9Rb/u\u002BwP2KlfwPf9qv6Me6e4OkxM8q8AqdzW\u002B/3l8DYJsdzaZrFK0B7ot89bvn1Tf4zwp6QmUjDmwBMOzeZzLxsjze6ctel/Aknwh8SxiKuO\u002BKVsV2pIPDwpBTSZ5GhgLyPZQJatX/3CCQxsMR5LzYxp1KSvjPSN\u002BZKBhgBwe5WOlnkAnheCcfQ5CIJd1ql\u002BGtE0/fd6XY7ePxULipFuOrqfb2lZ3l2rDoMyKIMyKIMyKIMyKIMyKIPSF/k/FjClO\u002BdWYasAAAAASUVORK5CYII="));
        return user;
    }

    public async Task ImportUserDataFromJsonAsync(string filePath)
    {
        try
        {
            JsonNode? uploadedUserData;
            await using (FileStream stream = new(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, options: FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                uploadedUserData = await JsonNode.ParseAsync(stream);
            }

            if (uploadedUserData is null)
            {
                _logger.Warn("File '{}' could not be parsed it is Malformed", filePath);
                return;
            }

            // Ensure schema is updated (optional flag depending on your implementation)
            User.UpdateSchemaVersion(uploadedUserData, true);

            User? newUser = uploadedUserData.Deserialize(UserModelContext.Default.User);
            if (newUser is null)
            {
                _logger.Warn("Deserialization returned null User from file '{}'.", filePath);
                return;
            }

            // Backup current data before replacing
            int count = 1;
            string backupFileName;
            do
            {
                backupFileName = $"UserData_Backup_{count}.json";
                count++;
            } while (File.Exists(AppFileHelper.GetFilePath(backupFileName)));

            string originalUserDataPath = AppFileHelper.GetUserDataJsonPath(); // This is the user data file you want to modify
            string backupOfOriginalPath = AppFileHelper.GetFilePath(backupFileName); // This is where the old data will be backed up

            try
            {
                // 1. Validate that the source of new content exists
                if (!File.Exists(filePath))
                {
                    _logger.Error("ImportUserData failed: Temporary source file with new content not found. File path: {filePath}", filePath);
                    return; // Or throw an exception, as you can't proceed without the new data
                }

                // 2. Make a backup of the original file (if it exists)
                if (File.Exists(originalUserDataPath))
                {
                    try
                    {
                        // Copy the original file to the backup location. Overwrite if backup already exists.
                        File.Copy(originalUserDataPath, backupOfOriginalPath, true);
                        _logger.Info("Successfully backed up original user data. Original path: {originalPath}, Backup path: {backupPath}", originalUserDataPath, backupOfOriginalPath);
                    }
                    catch (Exception ex)
                    {
                        // Log as an Error because backup failure is now critical
                        _logger.Error(ex, "CRITICAL: Failed to create backup of original user data. Import operation aborted. Original path: {originalPath}, Backup path: {backupPath}. Error: {errorMessage}", originalUserDataPath, backupOfOriginalPath, ex.Message);
                        // Re-throw the exception to ensure the outer catch block handles it and stops the import.
                        throw;
                    }
                }
                else
                {
                    // If original file doesn't exist, no backup is made, but it's not a failure condition for backup itself.
                    _logger.Info("Original user data file not found. Path: {originalPath}. No backup created before importing new data.", originalUserDataPath);
                }

                // 3. Write the new content to the original destination path (this will overwrite the old file)
                File.Copy(filePath, originalUserDataPath, true); // 'true' means overwrite the destination file
                _logger.Info("Successfully imported new user data. Source path: {sourcePath}, Destination path: {destinationPath}", filePath, originalUserDataPath);

                // 4. Optionally, delete the temporary source file once it's no longer needed
                try
                {
                    File.Delete(filePath);
                    _logger.Debug("Deleted temporary user data file. Path: {filePath}", filePath);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to delete temporary user data file. File path: {filePath}. Error: {errorMessage}", filePath, ex.Message);
                }
            }
            catch (IOException ex)
            {
                // This catch block will handle if the File.Copy(new, original, true) fails due to locking,
                // or if the initial backup copy failed and was re-thrown.
                _logger.Error(ex, "IOException during user data import. The destination file might be locked by another process. Destination path: {destinationPath}. Error: {errorMessage}", originalUserDataPath, ex.Message);
                // You might want to attempt to restore from backup here if this copy failed and backup was successful
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.Error(ex, "Permission error during user data import. Ensure the application has write access to the destination path. Destination path: {destinationPath}. Error: {errorMessage}", originalUserDataPath, ex.Message);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "An unexpected error occurred during user data import. Error: {errorMessage}", ex.Message);
            }

            // Push to reactive stream
            RefreshSourceCache(newUser);
            _userSubject.OnNext(newUser);
            PurgeExpiredTrash();
            SaveUserData();

            _logger.Info("Successfully imported user data from '{}'. Backup created as '{}'.", filePath, backupFileName);
        }
        catch (JsonException ex)
        {
            _logger.Error(ex, "File '{}' is not valid JSON.", filePath);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Unexpected error during ImportUserData from '{}'.", filePath);
        }
    }

    public IReadOnlyList<Series> GetUserCollection() => GetCurrentUserSnapshot()!.UserCollection;

    public void UpdateSeriesCoverBitmap(Guid seriesId, Bitmap bitmap)
    {
        _userCollectionSourceCache.Lookup(seriesId).IfHasValue(series =>
        {
            Bitmap? oldBitmap = series.CoverBitMap;
            series.CoverBitMap = bitmap;
            if (oldBitmap is not null && !ReferenceEquals(oldBitmap, bitmap))
            {
                oldBitmap.Dispose();
            }
        });
    }

    public void LoadSeriesCover(Guid seriesId)
    {
        bool shouldLoad;
        lock (_coverRefLock)
        {
            _coverRefCounts.TryGetValue(seriesId, out int count);
            _coverRefCounts[seriesId] = count + 1;
            // Only kick off a load if this is the first reference and no load is in flight
            shouldLoad = count == 0 && _coversLoading.Add(seriesId);
        }

        if (!shouldLoad) return;

        Optional<Series> lookup = _userCollectionSourceCache.Lookup(seriesId);
        if (!lookup.HasValue)
        {
            lock (_coverRefLock) { _coversLoading.Remove(seriesId); }
            return;
        }

        Series series = lookup.Value;
        if (series.CoverBitMap is not null)
        {
            lock (_coverRefLock) { _coversLoading.Remove(seriesId); }
            return;
        }

        string coverPath = series.Cover;
        string? fullCoverPath = AppFileHelper.GetFullCoverPath(coverPath);
        if (string.IsNullOrEmpty(fullCoverPath) || !File.Exists(fullCoverPath))
        {
            lock (_coverRefLock) { _coversLoading.Remove(seriesId); }
            return;
        }

        bool hasPngExtension = Path.GetExtension(coverPath).Equals(".png", StringComparison.OrdinalIgnoreCase);

        _ = Task.Run(() =>
        {
            Bitmap? bitmap = null;
            try
            {
                bitmap = GenerateCoverBitmap(series, fullCoverPath, hasPngExtension);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to load cover for {Path}", fullCoverPath);
            }

            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                bool stillReferenced;
                lock (_coverRefLock)
                {
                    _coversLoading.Remove(seriesId);
                    stillReferenced = _coverRefCounts.TryGetValue(seriesId, out int c) && c > 0;
                }

                if (bitmap is null) return;

                if (!stillReferenced)
                {
                    bitmap.Dispose();
                    return;
                }

                if (series.CoverBitMap is null)
                {
                    series.CoverBitMap = bitmap;
                }
                else
                {
                    bitmap.Dispose();
                }
            });
        });
    }

    public void ReleaseSeriesCover(Guid seriesId)
    {
        bool shouldDispose;
        lock (_coverRefLock)
        {
            if (!_coverRefCounts.TryGetValue(seriesId, out int count))
            {
                return;
            }

            if (count <= 1)
            {
                _coverRefCounts.Remove(seriesId);
                shouldDispose = true;
            }
            else
            {
                _coverRefCounts[seriesId] = count - 1;
                shouldDispose = false;
            }
        }

        if (!shouldDispose) return;

        _userCollectionSourceCache.Lookup(seriesId).IfHasValue(series =>
        {
            Bitmap? old = series.CoverBitMap;
            if (old is null) return;
            series.CoverBitMap = null;
            old.Dispose();
        });
    }

    public void UpdateUser(Action<User> updateAction)
    {
        User user = _userSubject.Value!;
        updateAction(user);
        _userSubject.OnNext(user);
        _logger.Trace("User properties updated for: {UserName}", user.UserName);
    }

    public User? GetCurrentUserSnapshot() => _userSubject.Value;

    public TsundokuTheme? GetCurrentThemeSnapshot() => _currentThemeSubject.Value;

    public TsundokuTheme? GetMainTheme()
    {
        return _savedThemes.AsValueEnumerable().FirstOrDefault(theme => theme.ThemeName.Equals(GetCurrentUserSnapshot()!.MainTheme))
            ?? _savedThemes.AsValueEnumerable().FirstOrDefault();
    }

    /// <summary>
    /// Sets the current theme used by the app without updating the User object
    /// </summary>
    /// <param name="theme">The theme you want to override the current app theme with</param>
    public void OverrideCurrentTheme(TsundokuTheme theme) => _currentThemeSubject.OnNext(theme);

    public void SetCurrentTheme(TsundokuTheme theme)
    {
        // Also update the User object's MainTheme property
        UpdateUser(user => user.MainTheme = theme.ThemeName);
        if (GetCurrentUserSnapshot()!.MainTheme.Equals(theme.ThemeName))
        {
            OverrideCurrentTheme(theme);
        }
    }

    public TsundokuLanguage GetLanguage() => GetCurrentUserSnapshot()!.Language;

    public void SetCurrentTheme(string themeName) => UpdateUser(user => user.MainTheme = themeName);

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "User.JSON_SERIALIZATION_OPTIONS uses the UserModelContext source-gen resolver, so this options-based call is trim-safe at runtime.")]
    public void SaveUserData(User? user)
    {
        if (user is null) return;

        string userDataFullPath = AppFileHelper.GetUserDataJsonPath();
        _logger.Info("Saving \"{UserName}'s\" Collection Data to {Path}", user.UserName, userDataFullPath);

        try
        {
            WriteUserFile(user, userDataFullPath);
            _logger.Debug("Successfully saved user data to: {Path}", userDataFullPath);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to save user data to {Path}.", userDataFullPath);
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "User.JSON_SERIALIZATION_OPTIONS uses the UserModelContext source-gen resolver, so this options-based call is trim-safe at runtime.")]
    public void SaveUserData() => SaveUserData(GetCurrentUserSnapshot());

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "User.JSON_SERIALIZATION_OPTIONS uses the UserModelContext source-gen resolver, so this options-based call is trim-safe at runtime.")]
    public void SaveBackupUserData()
    {
        User? user = GetCurrentUserSnapshot();
        if (user is null) return;

        string backupPath = AppFileHelper.GetFilePath("UserData_Backup.json");
        _logger.Info("Saving backup of \"{UserName}'s\" Collection Data to {Path}", user.UserName, backupPath);

        try
        {
            WriteUserFile(user, backupPath);
            _logger.Debug("Successfully saved backup user data to: {Path}", backupPath);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to save backup user data to {Path}.", backupPath);
        }
    }

    /// <summary>
    /// Serializes the user to a temporary file and then swaps it into place, so an interrupted
    /// save never leaves a truncated file at <paramref name="path"/>.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "User.JSON_SERIALIZATION_OPTIONS uses the UserModelContext source-gen resolver, so this options-based call is trim-safe at runtime.")]
    private static void WriteUserFile(User user, string path)
    {
        string tempPath = path + ".tmp";
        using (FileStream createStream = File.Create(tempPath))
        {
            JsonSerializer.Serialize(createStream, user, User.JSON_SERIALIZATION_OPTIONS);
            createStream.Flush(flushToDisk: true);
        }
        File.Move(tempPath, path, overwrite: true);
    }

    public bool DoesDuplicateExist(Series series) => _userCollectionSourceCache.Items.AsValueEnumerable().Contains(series, new SeriesValueComparer());

    public bool AddSeries(Series? series, bool allowDuplicate = false)
    {
        ArgumentNullException.ThrowIfNull(series);

        if (!allowDuplicate)
        {
            bool customDuplicateExists = DoesDuplicateExist(series);

            if (customDuplicateExists)
            {
                _logger.Warn("A duplicate series (based on Romaji, & Japanese Titles + Format) already exists in the collection. Skipping add for {SeriesTitle}.", series.Titles.GetValueOrDefault(TsundokuLanguage.Romaji, "Unknown Title"));
                series.Dispose();
                return false;
            }
        }

        _userCollectionSourceCache.AddOrUpdate(series);

        UpdateUser(user => user.UserCollection.Add(series));

        _logger.Debug("Added {series} ({id}) to Collection", FormatSeriesDisplayName(series), series.Id);
        return true;
    }

    public bool RefreshSeries(Series originalSeries, Series? refreshedSeries)
    {
        if (refreshedSeries is null)
        {
            _logger.Warn("{title} returned a null series entry on refresh", originalSeries.Titles[TsundokuLanguage.Romaji]);
            return false;
        }

        if (!_userCollectionSourceCache.Lookup(originalSeries.Id).HasValue)
        {
            refreshedSeries.Cover = string.Empty;
            refreshedSeries.Dispose();
            return false;
        }

        bool shouldRefreshCover = originalSeries.IsCoverImageEmpty() || ((GetCurrentUserSnapshot()?.RefreshCovers ?? false) && !originalSeries.IsCustomCover);
        originalSeries.UpdateFrom(refreshedSeries, shouldRefreshCover);

        UpdateUser(static _ => { });

        _logger.Info("Refreshed {series} ({id} | CoverRefresh={CoverRefresh}) in Collection", FormatSeriesDisplayName(originalSeries), originalSeries.Id, shouldRefreshCover);

        refreshedSeries.Dispose(deleteCover: false);
        return true;
    }

    public void RemoveSeries(Series series)
    {
        if (series is null)
        {
            return;
        }

        if (_userCollectionSourceCache.Lookup(series.Id).HasValue)
        {
            if (_userCollectionSourceCache.Count > 0)
            {
                _userCollectionSourceCache.Remove(series.Id);
            }
            else
            {
                _userCollectionSourceCache.Clear();
            }
        }
        else
        {
            _logger.Warn("Series with ID {SeriesId} not found in cache before removal.", series.Id);
        }

        UpdateUser(user => user.UserCollection.Remove(series));

        _logger.Info("Removed {series} ({id}) from Collection", FormatSeriesDisplayName(series), series.Id);
        series.Dispose();
    }

    public void TrashSeries(Series series)
    {
        if (series is null) return;

        _userCollectionSourceCache.Remove(series.Id);

        TrashedSeries entry = new()
        {
            Series = series,
            DeletedAtUtc = DateTime.UtcNow,
        };
        _trashSourceCache.AddOrUpdate(entry);

        UpdateUser(user =>
        {
            user.UserCollection.Remove(series);
            user.TrashedSeries.RemoveAll(t => t.Series.Id == series.Id);
            user.TrashedSeries.Add(entry);
        });

        // Release the bitmap now that the card has detached; keep the cover file on
        // disk so Restore can bring it back cleanly.
        series.CoverBitMap?.Dispose();
        series.CoverBitMap = null;

        _logger.Info("Trashed {series} ({id}); auto-purge in {days} days", FormatSeriesDisplayName(series), series.Id, TrashRetentionDays);
    }

    public void RestoreSeries(Guid seriesId)
    {
        Optional<TrashedSeries> lookup = _trashSourceCache.Lookup(seriesId);
        if (!lookup.HasValue)
        {
            _logger.Warn("Restore skipped: series {Id} not in trash", seriesId);
            return;
        }

        Series series = lookup.Value.Series;
        _trashSourceCache.Remove(seriesId);
        _userCollectionSourceCache.AddOrUpdate(series);

        UpdateUser(user =>
        {
            user.TrashedSeries.RemoveAll(t => t.Series.Id == seriesId);
            if (!user.UserCollection.Any(s => s.Id == seriesId))
            {
                user.UserCollection.Add(series);
            }
        });

        _logger.Info("Restored {series} ({id}) from trash", FormatSeriesDisplayName(series), seriesId);
    }

    public void PurgeSeries(Guid seriesId)
    {
        Optional<TrashedSeries> lookup = _trashSourceCache.Lookup(seriesId);
        if (!lookup.HasValue) return;

        Series series = lookup.Value.Series;
        _trashSourceCache.Remove(seriesId);
        UpdateUser(user => user.TrashedSeries.RemoveAll(t => t.Series.Id == seriesId));

        try
        {
            series.Dispose(deleteCover: true);
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "Failed to dispose purged series {Id}", seriesId);
        }

        _logger.Info("Purged {series} ({id}) permanently", FormatSeriesDisplayName(series), seriesId);
    }

    public void EmptyTrash()
    {
        Guid[] ids = [.. _trashSourceCache.Items.Select(t => t.Series.Id)];
        foreach (Guid id in ids)
        {
            PurgeSeries(id);
        }
    }

    public void PurgeExpiredTrash()
    {
        DateTime cutoff = DateTime.UtcNow.AddDays(-TrashRetentionDays);
        Guid[] expired = [..
            _trashSourceCache.Items
                .Where(t => t.DeletedAtUtc < cutoff)
                .Select(t => t.Series.Id)];

        if (expired.Length == 0) return;

        foreach (Guid id in expired)
        {
            PurgeSeries(id);
        }
        _logger.Info("Auto-purged {Count} trash entries older than {Days} days", expired.Length, TrashRetentionDays);
    }

    public void AddTheme(TsundokuTheme theme)
    {
        if (theme is null)
        {
            throw new ArgumentNullException(nameof(theme), "Theme cannot be null.");
        }

        if (string.IsNullOrWhiteSpace(theme.ThemeName))
        {
            throw new ArgumentException("Theme name cannot be null, empty, or whitespace.", nameof(theme));
        }

        if (theme.ThemeName.Equals("Default", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Theme name cannot be 'Default'.", nameof(theme));
        }

        if (theme.ThemeName.Length > 60)
        {
            throw new ArgumentException("Theme name must be 60 characters or fewer.", nameof(theme));
        }

        // Add theme to the source cache and update user
        _savedThemesSourceCache.AddOrUpdate(theme);

        UpdateUser(user =>
        {
            // Instantiate the comparer once for this operation
            TsundokuThemeComparer comparer = new(user.Language);
            int insertionIndex = user.SavedThemes.BinarySearch(theme, comparer);

            if (insertionIndex >= 0)
            {
                // Remove the existing theme from its current position.
                user.SavedThemes.RemoveAt(insertionIndex);
                _logger.Debug("Removed existing theme '{ThemeName}' at index {Index} for update", theme.ThemeName, insertionIndex);
            }
            else
            {
                insertionIndex = ~insertionIndex;
            }

            // Insert the new/updated theme at the determined sorted position.
            user.SavedThemes.Insert(insertionIndex, theme);
            user.MainTheme = theme.ThemeName;
            _logger.Debug("Inserted theme '{ThemeName}' at index {Index}", theme.ThemeName, insertionIndex);
        });
        
        // _currentThemeSubject.OnNext(theme);
        _logger.Info("Added or Updated {theme} theme", theme.ThemeName);
    }

    public void RemoveTheme(TsundokuTheme theme)
    {
        if (theme is null)
            return;

        if (_savedThemesSourceCache.Count <= 1)
        {
            _logger.Warn("Cannot remove theme '{ThemeName}'. There must be at least one theme saved", theme.ThemeName);
            throw new InvalidOperationException("Cannot remove the last remaining theme. There must be at least one theme saved");
        }

        // Find the next available theme *before* removing the current one
        TsundokuTheme? newCurrentTheme = _savedThemes
            .AsValueEnumerable()
            .Where(t => !t.ThemeName.Equals(theme.ThemeName, StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault();

        if (newCurrentTheme is not null)
        {
            SetCurrentTheme(newCurrentTheme);
            _logger.Debug("Switched current theme to '{ThemeName}' before removal", newCurrentTheme.ThemeName);
        }
        else
        {
            _logger.Error("No other themes found to switch to after attempting to remove the current theme");
        }

        if (_savedThemesSourceCache.Lookup(theme.ThemeName).HasValue)
        {
            _savedThemesSourceCache.Remove(theme.ThemeName);
            UpdateUser(user => user.SavedThemes.Remove(theme));
            _logger.Info("Removed {theme} Theme", theme.ThemeName);
        }
        else
        {
            _logger.Warn("Attempted to remove theme '{ThemeName}' which was not found in saved themes", theme.ThemeName);
        }
    }

    public void RemoveTheme(string themeName)
    {
        if (string.IsNullOrWhiteSpace(themeName))
        {
            throw new ArgumentNullException(nameof(themeName), "Theme name cannot be null or empty.");
        }

        TsundokuTheme? themeToRemove = _savedThemesSourceCache.Lookup(themeName).Value;

        if (themeToRemove is not null)
        {
            RemoveTheme(themeToRemove);
        }
        else
        {
            _logger.Warn("Theme '{ThemeName}' not found. Cannot remove", themeName);
        }
    }
    
    public void ClearUserCollection() => _userCollectionSourceCache.Clear();

    public void AddShelf(SavedShelf shelf)
    {
        ArgumentNullException.ThrowIfNull(shelf);
        if (string.IsNullOrWhiteSpace(shelf.Name))
        {
            throw new ArgumentException("Shelf name cannot be null, empty, or whitespace.", nameof(shelf));
        }
        if (shelf.Name.Length > 60)
        {
            throw new ArgumentException("Shelf name must be 60 characters or fewer.", nameof(shelf));
        }

        _savedShelvesSourceCache.AddOrUpdate(shelf);

        UpdateUser(user =>
        {
            int existing = user.SavedShelves.FindIndex(s => s.Id == shelf.Id);
            if (existing >= 0)
            {
                user.SavedShelves[existing] = shelf;
            }
            else
            {
                user.SavedShelves.Add(shelf);
            }
        });

        _logger.Info("Added or updated shelf '{Name}' ({Id})", shelf.Name, shelf.Id);
    }

    public void RemoveShelf(Guid shelfId)
    {
        if (!_savedShelvesSourceCache.Lookup(shelfId).HasValue)
        {
            _logger.Warn("Shelf {Id} not found in cache; nothing to remove", shelfId);
            return;
        }

        _savedShelvesSourceCache.Remove(shelfId);

        UpdateUser(user => user.SavedShelves.RemoveAll(s => s.Id == shelfId));

        _logger.Info("Removed shelf {Id}", shelfId);
    }

    public void RenameShelf(Guid shelfId, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName))
        {
            throw new ArgumentException("Shelf name cannot be null, empty, or whitespace.", nameof(newName));
        }
        if (newName.Length > 60)
        {
            throw new ArgumentException("Shelf name must be 60 characters or fewer.", nameof(newName));
        }

        Optional<SavedShelf> existing = _savedShelvesSourceCache.Lookup(shelfId);
        if (!existing.HasValue)
        {
            _logger.Warn("Shelf {Id} not found in cache; cannot rename", shelfId);
            return;
        }

        existing.Value.Name = newName;
        _savedShelvesSourceCache.AddOrUpdate(existing.Value);

        UpdateUser(user =>
        {
            SavedShelf? userCopy = user.SavedShelves.FirstOrDefault(s => s.Id == shelfId);
            if (userCopy is not null)
            {
                userCopy.Name = newName;
            }
        });

        _logger.Info("Renamed shelf {Id} → '{Name}'", shelfId, newName);
    }

    public void ExportTheme(string fileName)
    {
        TsundokuTheme theme = _currentThemeSubject.Value ?? throw new ArgumentNullException(nameof(fileName));
        string themesFolderPath = AppFileHelper.GetThemesFolderPath();
        string themeFileName = $"{fileName}_Theme.json";
        string themeFullPath = Path.Combine(themesFolderPath, themeFileName);

        using FileStream createStream = File.Create(themeFullPath);
        JsonSerializer.Serialize(createStream, theme, TsundokuThemeModelContext.Default.TsundokuTheme);
        createStream.Flush();
    }

    public async Task ImportThemeAsync(string themeFilePath)
    {
        if (string.IsNullOrWhiteSpace(themeFilePath))
        {
            _logger.Error("Theme file path cannot be null or empty for import");
            throw new ArgumentNullException(nameof(themeFilePath));
        }

        if (!File.Exists(themeFilePath))
        {
            _logger.Error("Theme file not found at {themeFilePath}", themeFilePath);
            throw new FileNotFoundException("Theme file not found.", themeFilePath);
        }

        if (!themeFilePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            _logger.Error("Invalid file type for theme import: {theneFilePath}. Expected a .json file.", themeFilePath);
            throw new ArgumentException("Only .json files can be imported as themes.", nameof(themeFilePath));
        }

        try
        {
            await using FileStream openStream = File.OpenRead(themeFilePath);
            TsundokuTheme? importedTheme = await JsonSerializer.DeserializeAsync(openStream, TsundokuThemeModelContext.Default.TsundokuTheme);

            if (importedTheme is not null)
            {
                AddTheme(importedTheme); // This will also set it as the current theme and persist
                _logger.Info("Successfully imported and set theme '{name}' from {themeFilePath}", importedTheme.ThemeName, themeFilePath);
            }
            else
            {
                _logger.Error("Deserialization failed for theme file: {ThemeFilePath}. The file might be corrupted or malformed.", themeFilePath);
                throw new JsonException("Failed to deserialize theme file. Invalid JSON format.");
            }
        }
        catch (JsonException jEx)
        {
            _logger.Error(jEx, "JSON format error when importing theme from {themeFilePath}", themeFilePath);
            throw new InvalidDataException("The selected file is not a valid theme JSON.", jEx);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "An unexpected error occurred while importing theme from {themeFilePath}", themeFilePath);
            throw; // Re-throw the exception after logging
        }
    }

    public void UpdateUserIcon(string filePath)
    {
        User? currentUser = GetCurrentUserSnapshot();
        if (currentUser is null)
        {
            _logger.Warn("Attempted to update user icon, but no user is currently loaded.");
            return;
        }
        
        using FileStream iconStream = new(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, options: FileOptions.SequentialScan);
        Bitmap scaledIcon = Bitmap.DecodeToWidth(iconStream, USER_ICON_WIDTH * BITMAP_SCALE, BitmapInterpolationMode.HighQuality);
        currentUser.UserIcon?.Dispose();
        currentUser.UserIcon = scaledIcon;

        _userSubject.OnNext(currentUser);
        _logger.Info("Updated UserIcon.");
    }

    /// <summary>
    /// Formats a series display name using the Romaji title and optional duplicate index suffix.
    /// </summary>
    private static string FormatSeriesDisplayName(Series series)
    {
        string romajiTitle = series.Titles[TsundokuLanguage.Romaji];
        return series.DuplicateIndex == 0
            ? romajiTitle
            : $"{romajiTitle} ({series.DuplicateIndex})";
    }

    // This is the common Dispose pattern (Dispose(bool disposing))
    private void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            if (disposing)
            {
                _disposables.Dispose();

                _userSubject.OnCompleted();
                _userSubject.Dispose();
                _userCollectionSourceCache.Dispose();

                _currentThemeSubject.OnCompleted();
                _currentThemeSubject.Dispose();
                _savedThemesSourceCache.Dispose();
            }
            _disposed = true;
        }
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}