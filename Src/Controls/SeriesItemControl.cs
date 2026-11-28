using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using Tsundoku.Helpers;
using Tsundoku.Models;
using Tsundoku.ViewModels;
using static Tsundoku.Models.Enums.TsundokuLanguageModel;

namespace Tsundoku.Controls;

/// <summary>
/// Shared behavior for the series item controls in the Compact, Covers, List, and Shelf views:
/// loading the cover while shown, hover tracking for keyboard shortcuts, Ctrl+click and Shift+click
/// selection for bulk edit, and the open, edit, and copy actions. The Standard view keeps its own
/// <see cref="SeriesCardDisplay"/>, which does the same.
/// </summary>
public abstract class SeriesItemControl : UserControl
{
    public static readonly StyledProperty<Series?> SeriesProperty =
        AvaloniaProperty.Register<SeriesItemControl, Series?>(nameof(Series));

    public static readonly StyledProperty<TsundokuLanguage?> LanguageProperty =
        AvaloniaProperty.Register<SeriesItemControl, TsundokuLanguage?>(nameof(Language));

    private static MainWindowViewModel? _cachedMainWindowViewModel;
    private static IUserService? _cachedUserService;

    private Guid _loadedCoverSeriesId;
    private bool _isAttached;

    protected static MainWindowViewModel MainViewModel =>
        _cachedMainWindowViewModel ??= App.ServiceProvider!.GetRequiredService<MainWindowViewModel>();

    /// <summary>The user service, or null when the app's services aren't running (design time and tests).</summary>
    private static IUserService? UserService =>
        _cachedUserService ??= App.ServiceProvider?.GetService<IUserService>();

    public Series? Series
    {
        get => GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
    }

    public TsundokuLanguage? Language
    {
        get => GetValue(LanguageProperty);
        set => SetValue(LanguageProperty, value);
    }

    static SeriesItemControl() =>
        SeriesProperty.Changed.AddClassHandler<SeriesItemControl>((control, e) => control.OnSeriesChanged(e));

    protected SeriesItemControl()
    {
        AddHandler(PointerPressedEvent, OnSelectionPointerPressed, RoutingStrategies.Tunnel);
    }

    private void OnSelectionPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Series is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            MainViewModel.BulkEdit.SelectRange(Series);
            e.Handled = true;
        }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            MainViewModel.BulkEdit.Toggle(Series);
            e.Handled = true;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        LoadCover(Series);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ReleaseCover();
        SeriesHover.Exit(this);
        _isAttached = false;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        SeriesHover.Enter(this, Series);
        base.OnPointerEntered(e);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        SeriesHover.Exit(this);
        base.OnPointerExited(e);
    }

    private void OnSeriesChanged(AvaloniaPropertyChangedEventArgs e)
    {
        if (!_isAttached) return;
        ReleaseCover();
        LoadCover(e.NewValue as Series);
    }

    private void LoadCover(Series? series)
    {
        if (series is null || UserService is null || _loadedCoverSeriesId == series.Id) return;
        UserService.LoadSeriesCover(series.Id);
        _loadedCoverSeriesId = series.Id;
    }

    private void ReleaseCover()
    {
        if (_loadedCoverSeriesId == Guid.Empty || UserService is null) return;
        UserService.ReleaseSeriesCover(_loadedCoverSeriesId);
        _loadedCoverSeriesId = Guid.Empty;
    }

    /// <summary>Opens the series' AniList or MangaDex page.</summary>
    protected async void OpenSiteLink(object? sender, PointerPressedEventArgs e)
    {
        if (Series?.Link is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        await ViewModelBase.OpenSiteLink(Series.Link.ToString());
    }

    /// <summary>Copies the series title, in the current language, to the clipboard.</summary>
    protected async void CopyTitle(object? sender, PointerPressedEventArgs e)
    {
        if (Series?.Titles is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        TsundokuLanguage language = Language ?? TsundokuLanguage.Romaji;
        string title = Series.Titles.TryGetValue(language, out string? t) ? t : Series.Titles[TsundokuLanguage.Romaji];
        await ClipboardHelper.CopyToClipboardAsync(title);
    }

    protected async void OpenEdit(object? sender, RoutedEventArgs e)
    {
        if (Series is null) return;
        e.Handled = true;
        await MainViewModel.CreateEditSeriesDialog(Series);
    }

    /// <summary>Opens Volumes Owned from a left click on the volume strip.</summary>
    protected void OpenVolumesOwnedFromStrip(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            OpenVolumesOwned(sender, e);
        }
    }

    protected async void OpenVolumesOwned(object? sender, RoutedEventArgs e)
    {
        if (Series is null || TopLevel.GetTopLevel(this) is not Window owner) return;
        e.Handled = true;
        await Views.VolumesOwnedWindow.ShowForAsync(Series, Language ?? TsundokuLanguage.Romaji, owner);
    }
}
