using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media.Imaging;
using System.Reactive.Linq;
using Tsundoku.Helpers;
using Tsundoku.Models;
using Tsundoku.ViewModels;
using static Tsundoku.Models.Enums.TsundokuLanguageModel;
using static Tsundoku.Models.Enums.TsundokuFilterModel;
using static Tsundoku.Models.Enums.TsundokuSortModel;
using ReactiveUI.Avalonia;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Collections.Specialized;

namespace Tsundoku.Views;

public sealed partial class MainWindow : ReactiveWindow<MainWindowViewModel>
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();
    private readonly IUserService _userService;
    private readonly IApiHealthCheckService _apiHealthCheckService;
    private readonly IPopupDialogService _popupDialogService;
    private readonly Lazy<AddNewSeriesWindow> _newSeriesWindow;
    private readonly Lazy<UserSettingsWindow> _userSettingsWindow;
    private readonly Lazy<CollectionThemeWindow> _themeSettingsWindow;
    private readonly Lazy<PriceAnalysisWindow> _priceAnalysisWindow;
    private readonly Lazy<CollectionStatsWindow> _collectionStatsWindow;
    private readonly Lazy<UserNotesWindow> _userNotesWindow;
    private WindowState _previousWindowState;
    private CancellationTokenSource? _notificationCts;
    private bool _isShuttingDown;
    private bool _aniListDown;
    private bool _mangaDexDown;

    public MainWindow(
        MainWindowViewModel viewModel,
        IUserService userService,
        IApiHealthCheckService apiHealthCheckService,
        IPopupDialogService popupDialogService,
        IServiceProvider serviceProvider)
    {
        _userService = userService;
        _apiHealthCheckService = apiHealthCheckService;
        _popupDialogService = popupDialogService;
        _newSeriesWindow = CreateManagedWindow<AddNewSeriesWindow>(serviceProvider, () => AddNewSeriesButton);
        _userSettingsWindow = CreateManagedWindow<UserSettingsWindow>(serviceProvider, () => SettingsButton);
        _themeSettingsWindow = CreateManagedWindow<CollectionThemeWindow>(serviceProvider, () => ThemeButton);
        _priceAnalysisWindow = CreateManagedWindow<PriceAnalysisWindow>(serviceProvider, () => AnalysisButton);
        _collectionStatsWindow = CreateManagedWindow<CollectionStatsWindow>(serviceProvider, () => StatsButton);
        _userNotesWindow = CreateManagedWindow<UserNotesWindow>(serviceProvider, () => UserNotesButton);
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;

        this.WhenActivated(disposables =>
        {
            ViewModel!.EditSeriesInfoDialog
                .RegisterHandler(DoShowEditSeriesInfoDialogAsync)
                .DisposeWith(disposables);

            // Back to top button visibility based on scroll offset
            CollectionPane.GetObservable(ScrollViewer.OffsetProperty)
                .Select(o => (Show: o.Y > 300, Visible: o.Y > 50))
                .DistinctUntilChanged()
                .Subscribe(s =>
                {
                    BackToTopButton.Opacity = s.Show ? 1 : 0;
                    BackToTopButton.IsVisible = s.Visible;
                })
                .DisposeWith(disposables);

            // Reset scroll to top only on collection Reset (filter/sort change), not on individual item updates
            Observable.FromEventPattern<NotifyCollectionChangedEventHandler, NotifyCollectionChangedEventArgs>(
                h => ((INotifyCollectionChanged)ViewModel.UserCollection).CollectionChanged += h,
                h => ((INotifyCollectionChanged)ViewModel.UserCollection).CollectionChanged -= h)
                .Where(e => e.EventArgs.Action == NotifyCollectionChangedAction.Reset)
                .Subscribe(_ =>
                {
                    CollectionPane.Offset = new Vector(0, 0);
                    Dispatcher.UIThread.Post(() => ActiveRepeater?.InvalidateMeasure(), DispatcherPriority.Render);
                    RevealAfterCollectionReload();
                })
                .DisposeWith(disposables);

            // API health check — combine both statuses and show modal on transitions
            Observable.CombineLatest(
                    _apiHealthCheckService.IsAniListAvailable,
                    _apiHealthCheckService.IsMangaDexAvailable,
                    (aniList, mangaDex) => (AniList: aniList, MangaDex: mangaDex))
                .ObserveOn(TsundokuSchedulers.MainThread)
                .SelectMany(status => Observable.FromAsync(ct => HandleApiStatusChangeAsync(status, ct)))
                .Subscribe(
                    onNext: static _ => { },
                    onError: ex => _logger.Error(ex, "API status handler faulted"))
                .DisposeWith(disposables);

            _apiHealthCheckService.IsAniListAvailable
                .ObserveOn(TsundokuSchedulers.MainThread)
                .Subscribe(BulkEditBar.SetRefreshEnabled)
                .DisposeWith(disposables);

            ViewModel.CardViews.WhenAnyValue(x => x.CardView)
                .ObserveOn(TsundokuSchedulers.MainThread)
                .Subscribe(SwitchCardView)
                .DisposeWith(disposables);

            ViewModel.CardViews.WhenAnyValue(x => x.ShelfGrouping)
                .Skip(1)
                .DistinctUntilChanged()
                .ObserveOn(TsundokuSchedulers.MainThread)
                .Subscribe(_ => RevealAfterCollectionReload())
                .DisposeWith(disposables);

            ViewModel.CardViews.WhenAnyValue(x => x.CoverCardWidth)
                .ObserveOn(TsundokuSchedulers.MainThread)
                .Subscribe(_ => ApplyCoverSize())
                .DisposeWith(disposables);

            _apiHealthCheckService.Start();
            Disposable.Create(() => _apiHealthCheckService.Stop())
                .DisposeWith(disposables);
        });

KeyDown += async (s, e) =>
        {
            if (e.Key == Key.F11) // Fullscreen
            {
                if (WindowState != WindowState.FullScreen)
                {
                    _previousWindowState = WindowState;
                    WindowState = WindowState.FullScreen;
                    await ToggleNotificationPopup("To Exit Fullscreen Press F11");
                }
                else if (WindowState == WindowState.FullScreen)
                {
                    WindowState = _previousWindowState;
                }
            }
            else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.P) // Take Screenshot
            {
                _logger.Info("Saving Screenshot of Collection for \"{ThemeName} Theme\"", ViewModel.CurrentTheme.ThemeName);
                await ScreenCaptureWindows();
            }
            else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.S) // Save User Data
            {
                ViewModel.SaveUserData();
                await ToggleNotificationPopup($"Saved \"{ViewModel.CurrentUser.UserName}'s\" Data");
            }
            else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.F)
            {
                await ToggleAdvancedSearchAsync();
            }
            else if (e.KeyModifiers == KeyModifiers.Control && e.Key is >= Key.D1 and <= Key.D5) // Switch card view
            {
                ViewModel.CardViews.CardViewIndex = e.Key - Key.D1;
            }
            else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.N) // Open Add Series
            {
                OpenAddSeriesDialog(this, new RoutedEventArgs());
            }
            else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.E) // Edit hovered series
            {
                Series? target = Controls.SeriesHover.Current;
                if (target is not null)
                {
                    await ViewModel.CreateEditSeriesDialog(target);
                }
                else
                {
                    await ToggleNotificationPopup("Hover a series card first to edit it");
                }
            }
            else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.R) // Refresh hovered series
            {
                Series? target = Controls.SeriesHover.Current;
                if (target is not null)
                {
                    await ToggleNotificationPopup($"Refreshing \"{target.Titles.Values.FirstOrDefault() ?? "series"}\"");
                    await ViewModel.RefreshSeries(target);
                }
                else
                {
                    await ToggleNotificationPopup("Hover a series card first to refresh it");
                }
            }
            else if (e.Key == Key.Escape && AdvancedSearchPopup.IsVisible)
            {
                AdvancedSearchPopup.IsVisible = false;
            }
            else if (e.Key == Key.Escape && ViewModel.BulkEdit.HasSelection) // Clear bulk selection
            {
                ViewModel.BulkEdit.Clear();
            }
            else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.A) // Select all visible series
            {
                ViewModel.BulkEdit.SelectAllVisible();
            }
            else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.Z && ViewModel.BulkEdit.CanUndo) // Undo last bulk edit
            {
                await ToggleNotificationPopup(ViewModel.BulkEdit.Undo());
            }
        };

        BulkEditBar.NotificationRequested += async (_, message) => await ToggleNotificationPopup(message);
        BulkEditBar.RefreshRequested += async (_, _) => await RefreshSelectedSeriesAsync();
        BulkEditBar.TrashRequested += async (_, _) => await TrashSelectedSeriesAsync();
        BulkEditBar.NewShelfRequested += async (_, _) => await NewCustomShelfFromSelectionAsync();


        Closing += (s, e) =>
        {
            if (_isShuttingDown) return;
            _isShuttingDown = true;
            App.IsShuttingDown = true;

            ViewModel.SaveOnClose();

            CloseIfOpen(_newSeriesWindow);
            CloseIfOpen(_userSettingsWindow);
            CloseIfOpen(_themeSettingsWindow);
            CloseIfOpen(_priceAnalysisWindow);
            CloseIfOpen(_collectionStatsWindow);
            CloseIfOpen(_userNotesWindow);

            if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.Shutdown();
            }
        };
    }

    private async Task ScreenCaptureWindows()
    {
        string userName = ViewModel!.CurrentUser.UserName;
        string themeName = ViewModel.CurrentTheme.ThemeName;
        TsundokuLanguage language = ViewModel.CurrentUser.Language;
        string filterSegment = (ViewModel.SelectedFilter is not TsundokuFilter.None and not TsundokuFilter.Query)
            ? $"-{ViewModel.SelectedFilter.GetEnumMemberValue()}"
            : string.Empty;

        string baseFileNameWithoutExtension = $"{userName}-Collection-Screenshot-{themeName}-{language}{filterSegment}";
        string finalScreenshotPath = AppFileHelper.CreateUniqueScreenshotPath(baseFileNameWithoutExtension, ".png");

        try
        {
            PixelSize pixelSize = new((int)Bounds.Width, (int)Bounds.Height);
            using RenderTargetBitmap rtb = new(pixelSize, new Vector(96, 96));
            rtb.Render(this);
            rtb.Save(finalScreenshotPath, PngBitmapEncoderOptions.Default);

            _logger.Info("Screenshot saved to: {Path}", finalScreenshotPath);
            await ToggleNotificationPopup($"Saved Screenshot for \"{baseFileNameWithoutExtension}\"");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to capture or save screenshot to {Path}", finalScreenshotPath);
            await ToggleNotificationPopup($"Unable to Save Screenshot for \"{baseFileNameWithoutExtension}\"");
        }
    }

    private async Task DoShowEditSeriesInfoDialogAsync(IInteractionContext<EditSeriesInfoViewModel, MainWindowViewModel?> interaction)
    {
        EditSeriesInfoWindow dialog = App.ServiceProvider!.GetRequiredService<EditSeriesInfoWindow>();
        dialog.DataContext = interaction.Input;

        MainWindowViewModel? resultFromDialog = await this.OpenManagedDialogWithResultAsync<EditSeriesInfoWindow, EditSeriesInfoViewModel, MainWindowViewModel?>(
            dialog,
            "Edit Series Info Dialog"
        );

        interaction.SetOutput(resultFromDialog);
    }

    public async void ShowNotification(string notiText) => await ToggleNotificationPopup(notiText);

    private async Task TrashSelectedSeriesAsync()
    {
        int count = ViewModel!.BulkEdit.SelectedCount;
        if (count == 0) return;

        int hidden = ViewModel.BulkEdit.HiddenCount;
        string hiddenNote = hidden > 0 ? $"\n\n{hidden} of them are hidden by the current filter." : string.Empty;
        bool confirmed = await _popupDialogService.ConfirmAsync(
            "Move to Trash",
            "fa7-solid fa7-trash",
            $"Move {count} selected series to the trash? You can restore them from the trash, or press Ctrl+Z right away.{hiddenNote}",
            this);
        if (!confirmed) return;

        await ToggleNotificationPopup(ViewModel.BulkEdit.Trash());
    }

    private async Task RefreshSelectedSeriesAsync()
    {
        List<Series> selected = ViewModel!.BulkEdit.GetSelectedSeries();
        if (selected.Count == 0) return;

        ILoadingDialogService loadingDialogService = App.ServiceProvider!.GetRequiredService<ILoadingDialogService>();
        int refreshed = 0;
        await loadingDialogService.ShowCancellableAsync("Refreshing Selected Series", async (vm, ct) =>
        {
            vm.ProgressMaximum = selected.Count;
            vm.ProgressValue = 0;
            foreach (Series series in selected)
            {
                if (ct.IsCancellationRequested) break;
                vm.StatusText = $"Refreshing {series.Titles[TsundokuLanguage.Romaji]}";
                try
                {
                    await ViewModel.RefreshSeries(series);
                    refreshed++;
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Failed to refresh {Title} during bulk refresh", series.Titles[TsundokuLanguage.Romaji]);
                }
                vm.ProgressValue++;
            }
            ViewModel.SaveUserData();
        }, this);

        await ToggleNotificationPopup($"Refreshed {refreshed} of {selected.Count} series");
    }

    private async Task ToggleNotificationPopup(string notiText)
    {
        _notificationCts?.Cancel();
        _notificationCts = new CancellationTokenSource();
        CancellationToken token = _notificationCts.Token;

        ViewModel!.NotificationText = notiText;
        NotificationPopup.IsVisible = true;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3), token);
            NotificationPopup.IsVisible = false;
        }
        catch (TaskCanceledException) { }
    }

    private static Lazy<TWindow> CreateManagedWindow<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TWindow>(IServiceProvider serviceProvider, Func<ToggleButton> toolbarButton) where TWindow : Window
    {
        return new Lazy<TWindow>(() =>
        {
            TWindow window = serviceProvider.GetRequiredService<TWindow>();
            window.Closing += (s, e) => toolbarButton().IsChecked = false;
            return window;
        });
    }

    private static void CloseIfOpen<TWindow>(Lazy<TWindow> window) where TWindow : Window
    {
        if (window.IsValueCreated && window.Value.IsVisible)
        {
            window.Value.Close();
        }
    }

    private void OpenAddSeriesDialog(object sender, RoutedEventArgs args)
    {
        AddNewSeriesWindow? window = this.OpenManagedWindow<AddNewSeriesWindow, AddNewSeriesViewModel>(_newSeriesWindow.Value, "Add New Series Window");
        if (window is not null)
        {
            AddNewSeriesButton.IsChecked = true;
        }
    }

    private void OpenSettingsDialog(object sender, RoutedEventArgs args)
    {
        UserSettingsWindow? window = this.OpenManagedWindow<UserSettingsWindow, UserSettingsViewModel>(_userSettingsWindow.Value, "Settings Window");
        if (window is not null)
        {
            SettingsButton.IsChecked = true;
        }
    }

    private void OpenCollectionStatsDialog(object sender, RoutedEventArgs args)
    {
        CollectionStatsWindow? window = this.OpenManagedWindow<CollectionStatsWindow, CollectionStatsViewModel>(_collectionStatsWindow.Value, "Collection Stats Window");
        if (window is not null)
        {
            StatsButton.IsChecked = true;
        }
    }

    private void OpenPriceAnalysisDialog(object sender, RoutedEventArgs args)
    {
        PriceAnalysisWindow? window = this.OpenManagedWindow<PriceAnalysisWindow, PriceAnalysisViewModel>(_priceAnalysisWindow.Value, "Price Analysis Window");
        if (window is not null)
        {
            AnalysisButton.IsChecked = true;
        }
    }

    private void OpenTrashDialog(object sender, RoutedEventArgs args)
    {
        if (App.ServiceProvider?.GetService(typeof(TrashWindow)) is not TrashWindow trash) return;
        this.OpenManagedWindow<TrashWindow, TrashViewModel>(trash, "Trash Window");
    }

    private async void OpenRandomPicker(object sender, RoutedEventArgs args)
    {
        IServiceProvider? services = App.ServiceProvider;
        if (services is null) return;
        RandomPickerViewModel pickerVm = services.GetRequiredService<RandomPickerViewModel>();

        RandomPickerWindow picker = new(pickerVm);
        picker.RollOnOpen();

        await picker.ShowDialog(this);
        pickerVm.Dispose();

        if (!string.IsNullOrWhiteSpace(picker.RequestedPriceAnalysisTitle))
        {
            PriceAnalysisWindow? paWindow = this.OpenManagedWindow<PriceAnalysisWindow, PriceAnalysisViewModel>(_priceAnalysisWindow.Value, "Price Analysis Window");
            if (paWindow is not null)
            {
                AnalysisButton.IsChecked = true;
                paWindow.SearchTextBox.Text = picker.RequestedPriceAnalysisTitle;
                if (picker.RequestedIsNovel)
                {
                    paWindow.NovelButton.IsChecked = true;
                    paWindow.MangaButton.IsChecked = false;
                }
                else
                {
                    paWindow.MangaButton.IsChecked = true;
                    paWindow.NovelButton.IsChecked = false;
                }
            }
        }
    }

    private void OpenThemeSettingsDialog(object sender, RoutedEventArgs args)
    {
        CollectionThemeWindow? window = this.OpenManagedWindow<CollectionThemeWindow, ThemeSettingsViewModel>(_themeSettingsWindow.Value, "Theme Settings Window");
        if (window is not null)
        {
            ThemeButton.IsChecked = true;
        }
    }

    private void OpenUserNotesDialog(object sender, RoutedEventArgs args)
    {
        UserNotesWindow? window = this.OpenManagedWindow<UserNotesWindow, UserNotesWindowViewModel>(_userNotesWindow.Value, "User Notes Window");
        if (window is not null)
        {
            UserNotesButton.IsChecked = true;
        }
    }


    /// <summary>
    /// Changes the language for the users collection
    /// </summary>
    private void LanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LanguageSelector.SelectedItem is TsundokuLanguage selectedItem)
        {
            ViewModel!.UpdateUserLanguage(selectedItem);
            _logger.Info("Changed Language to {Lang}", selectedItem);
        }
    }

    private void BackToTop_Click(object? sender, RoutedEventArgs e)
    {
        if (CollectionPane.Offset.Y <= 0) return;
        CollectionPane.Offset = new Vector(0, 0);
    }

    private void ClearAllFiltersClick(object? sender, RoutedEventArgs e) => ViewModel?.ClearAllFilters();

    /// <summary>
    /// Changes the sort on the users collection
    /// </summary>
    private void SortChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SortSelector.SelectedItem is string selectedItem)
        {
            _logger.Debug("Changing Sort to {sort}", selectedItem);
            ViewModel!.SelectedSort = selectedItem.GetEnumValueFromMemberValue(TsundokuSort.TitleAZ);
        }
    }

    private void ToggleThemeSelector(object? sender, RoutedEventArgs e)
    {
        ThemeGrid.IsVisible = !ThemeGrid.IsVisible;
        if (ThemeGrid.IsVisible)
        {
            TsundokuTheme? current = _userService.GetMainTheme();
            if (current is not null)
            {
                ThemeListItems.SelectedItem = current;
            }
        }
    }

    private void ThemeSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ThemeListItems.SelectedItem is TsundokuTheme selectedTheme)
        {
            _logger.Debug("Changing Theme to {theme}", selectedTheme.ThemeName);
            _userService.SetCurrentTheme(selectedTheme);
        }
    }

    /// <summary>
    /// Changes the filter on the users collection
    /// </summary>
    private void CollectionFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CollectionFilterSelector.SelectedItem is string selectedItem)
        {
            TsundokuFilter filter = selectedItem.GetEnumValueFromMemberValue(TsundokuFilter.None);
            _logger.Debug("Changing Filter to {filter}", filter);
            ViewModel!.SelectedFilter = filter;
            ClearFilterButton.IsVisible = filter != TsundokuFilter.None;
        }
    }

    private void ClearFilterClicked(object sender, RoutedEventArgs e)
    {
        CollectionFilterSelector.SelectedIndex = -1;
        ViewModel!.SelectedFilter = TsundokuFilter.None;
        ViewModel.SelectedFilterIndex = -1;
        ClearFilterButton.IsVisible = false;
        _logger.Debug("Cleared Filter");
    }

    private void PublisherFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PublisherFilterSelector.SelectedItem is string selectedPublisher)
        {
            _logger.Debug("Changing Publisher Filter to {publisher}", selectedPublisher);
            ViewModel!.SelectedPublisher = selectedPublisher;
        }
        else
        {
            ViewModel!.SelectedPublisher = string.Empty;
        }
    }

    private void ClearPublisherFilterClicked(object sender, RoutedEventArgs e)
    {
        PublisherFilterSelector.SelectedItem = null;
        ViewModel!.SelectedPublisher = string.Empty;
        _logger.Debug("Cleared Publisher Filter");
    }

    /// <summary>
    /// Opens the AniList or MangaDex website link in the users browser when users clicks on the left side of the series card
    /// </summary>
    private async void OpenSiteLink(object sender, PointerPressedEventArgs args)
    {
        if (sender is Canvas { DataContext: Series series })
        {
            await ViewModelBase.OpenSiteLink(series.Link.ToString());
        }
    }

    private async void ChangeUserIcon(object sender, PointerPressedEventArgs args)
    {
        IReadOnlyList<IStorageFile> file = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg"] }]
        });
        if (file.Count == 1)
        {
            ViewModel!.UpdateUserIcon(Path.ChangeExtension(file[0].Path.LocalPath, ".png"));
        }
        else
        {
            _logger.Warn("User selected multiple files for user icon.");
        }
    }

    private async Task ToggleAdvancedSearchAsync()
    {
        AdvancedSearchPopup.IsVisible = !AdvancedSearchPopup.IsVisible;
        if (AdvancedSearchPopup.IsVisible)
        {
            await ToggleNotificationPopup($"To Exit Advanced Search Press CTRL+F, Esc, or Click Anywhere");
        }
    }

    private async void ToggleAdvancedSearch(object? sender, RoutedEventArgs args) => await ToggleAdvancedSearchAsync();

    /// <summary>
    /// Copies the title of the series when clicked om
    /// </summary>
    private async void CopySeriesTitleAsync(object sender, PointerPressedEventArgs args)
    {
        if (sender is TextBlock { Text: { Length: > 0 } title })
        {
            await ClipboardHelper.CopyToClipboardAsync(title);
        }
    }

    /// <summary>
    /// Increments the series current volume count
    /// </summary>
    public void AddVolume(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: Series curSeries } && curSeries.CurVolumeCount < curSeries.MaxVolumeCount)
        {
            curSeries.CurVolumeCount += 1;
            _logger.Info("Added 1 Volume to {title}", curSeries.Titles[TsundokuLanguage.Romaji]);
        }
    }

    /// <summary>
    /// Decrements the series current volume count
    /// </summary>
    public void SubtractVolume(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: Series curSeries } && curSeries.CurVolumeCount >= 1)
        {
            curSeries.CurVolumeCount -= 1;
            _logger.Info("Removed 1 Volume from {title}", curSeries.Titles[TsundokuLanguage.Romaji]);
        }
    }

    private async Task HandleApiStatusChangeAsync((bool AniList, bool MangaDex) status, CancellationToken cancellationToken)
    {
        bool aniListChanged = status.AniList == _aniListDown;
        bool mangaDexChanged = status.MangaDex == _mangaDexDown;

        if (!aniListChanged && !mangaDexChanged) return;

        bool wasAniListDown = _aniListDown;
        bool wasMangaDexDown = _mangaDexDown;
        _aniListDown = !status.AniList;
        _mangaDexDown = !status.MangaDex;

        AddNewSeriesButton.IsEnabled = status.AniList;

        if (_aniListDown && !wasAniListDown && _mangaDexDown && !wasMangaDexDown)
        {
            await _popupDialogService.ShowAsync(
                "API Outage",
                "fa7-solid fa7-triangle-exclamation",
                "AniList and MangaDex APIs are currently unavailable. Adding new series, refreshing series, and importing from Libib or Goodreads have been disabled until AniList is back online.",
                this);
        }
        else if (_aniListDown && !wasAniListDown && !_mangaDexDown)
        {
            bool enableAdd = await _popupDialogService.ConfirmAsync(
                "API Outage",
                "fa7-solid fa7-triangle-exclamation",
                "AniList API is currently unavailable. Refreshing series and importing from Libib or Goodreads have been disabled.\n\nMangaDex is online — would you like to enable adding new series via MangaDex?",
                this);

            if (enableAdd)
            {
                AddNewSeriesButton.IsEnabled = true;
            }
        }
        else if (_aniListDown && !wasAniListDown && _mangaDexDown)
        {
            await _popupDialogService.ShowAsync(
                "API Outage",
                "fa7-solid fa7-triangle-exclamation",
                "AniList API is currently unavailable. Adding new series, refreshing series, and importing from Libib or Goodreads have been disabled until it is back online.",
                this);
        }
        else if (_mangaDexDown && !wasMangaDexDown)
        {
            await _popupDialogService.ShowAsync(
                "API Outage",
                "fa7-solid fa7-triangle-exclamation",
                "MangaDex API is currently unavailable. You can still add and refresh series using AniList.",
                this);
        }

        if (!_aniListDown && wasAniListDown && !_mangaDexDown && wasMangaDexDown)
        {
            await _popupDialogService.ShowAsync(
                "APIs Restored",
                "fa7-solid fa7-circle-check",
                "AniList and MangaDex APIs are back online. All features have been re-enabled.",
                this);
        }
        else if (!_aniListDown && wasAniListDown)
        {
            await _popupDialogService.ShowAsync(
                "API Restored",
                "fa7-solid fa7-circle-check",
                "AniList API is back online. All features have been re-enabled.",
                this);
        }
        else if (!_mangaDexDown && wasMangaDexDown)
        {
            await _popupDialogService.ShowAsync(
                "API Restored",
                "fa7-solid fa7-circle-check",
                "MangaDex API is back online.",
                this);
        }
    }

    private async void SaveCurrentFilterAsShelf(object sender, RoutedEventArgs args)
    {
        if (string.IsNullOrWhiteSpace(ViewModel!.FilterBuilder.SynthesizedQuery))
        {
            await _popupDialogService.ShowAsync(
                "Empty Filter",
                "fa7-solid fa7-circle-exclamation",
                "Add at least one filter chip before saving as a smart shelf.",
                this);
            return;
        }

        string? name = await _popupDialogService.InputAsync(
            "Save Filter as Smart Shelf",
            "fa7-solid fa7-bookmark",
            "Name for this smart shelf:",
            this);

        if (string.IsNullOrWhiteSpace(name)) return;

        try
        {
            ViewModel.SaveCurrentFilterAsShelf(name);
            AdvancedSearchPopup.IsVisible = false;
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "Failed to save shelf");
            await _popupDialogService.ShowAsync("Invalid Name", "fa7-solid fa7-triangle-exclamation", ex.Message, this);
        }
    }

    private async void RenameShelf(object sender, RoutedEventArgs args)
    {
        if (sender is not Control { Tag: SavedShelf shelf }) return;

        string? newName = await _popupDialogService.InputAsync(
            "Rename Smart Shelf",
            "fa7-solid fa7-pen-to-square",
            $"New name for '{shelf.Name}':",
            this);

        if (string.IsNullOrWhiteSpace(newName)) return;

        try
        {
            ViewModel!.RenameShelf(shelf, newName);
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "Failed to rename shelf");
            await _popupDialogService.ShowAsync("Invalid Name", "fa7-solid fa7-triangle-exclamation", ex.Message, this);
        }
    }

    private void ClearShelfClicked(object sender, RoutedEventArgs args) => ViewModel!.SelectedShelf = null;

    private async void DeleteShelf(object sender, RoutedEventArgs args)
    {
        if (sender is not Control { Tag: SavedShelf shelf }) return;

        args.Handled = true;

        bool confirmed = await _popupDialogService.ConfirmAsync(
            "Delete Smart Shelf",
            "fa7-solid fa7-trash-can",
            $"Delete smart shelf '{shelf.Name}'? Only the saved filter is removed.",
            this);

        if (confirmed)
        {
            ViewModel!.DeleteShelf(shelf);
        }
    }
}
