using System.Reactive.Linq;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Tsundoku.Helpers;
using Tsundoku.Models;
using Tsundoku.ViewModels;
using static Tsundoku.Models.Enums.TsundokuLanguageModel;

namespace Tsundoku.Controls;

public sealed partial class SeriesCardDisplay : UserControl
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

    public static readonly StyledProperty<Series> SeriesProperty =
            AvaloniaProperty.Register<SeriesCardDisplay, Series>(nameof(Series));

    public Series Series
    {
        get => GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
    }

    // ‣ 3) (Optional) If you also need CurrentUser.Language, expose that here too:
    public static readonly StyledProperty<TsundokuLanguage?> LanguageProperty =
        AvaloniaProperty.Register<SeriesCardDisplay, TsundokuLanguage?>(nameof(Language));

    public TsundokuLanguage? Language
    {
        get => GetValue(LanguageProperty);
        set => SetValue(LanguageProperty, value);
    }

    public static readonly StyledProperty<bool> GlassEnabledProperty =
        AvaloniaProperty.Register<SeriesCardDisplay, bool>(nameof(GlassEnabled));

    public bool GlassEnabled
    {
        get => GetValue(GlassEnabledProperty);
        set => SetValue(GlassEnabledProperty, value);
    }

    private static MainWindowViewModel? _cachedMainWindowViewModel;
    private static IUserService? _cachedUserService;

    private readonly MainWindowViewModel _mainWindowViewModel;
    private readonly IUserService _userService;
    private Guid _loadedCoverSeriesId;
    private bool _isAttached;
    private IDisposable? _completionSubscription;
    private uint _lastKnownCurCount;

    public SeriesCardDisplay()
        : this(
            _cachedMainWindowViewModel ??= App.ServiceProvider!.GetRequiredService<MainWindowViewModel>(),
            _cachedUserService ??= App.ServiceProvider!.GetRequiredService<IUserService>())
    {
    }

    public SeriesCardDisplay(MainWindowViewModel mainWindowViewModel, IUserService userService)
    {
        _mainWindowViewModel = mainWindowViewModel ?? throw new ArgumentNullException(nameof(mainWindowViewModel));
        _userService = userService ?? throw new ArgumentNullException(nameof(userService));
        InitializeComponent();
        RenderTransform = _pulseScale;
        CardBorder.AddHandler(PointerPressedEvent, OnCardPointerPressed, RoutingStrategies.Tunnel);
    }

    // Ctrl+click and Shift+click select cards for bulk edit. Handled on the tunnel pass so the
    // cover's open-link, the title's copy, and the card buttons don't also fire.
    private void OnCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Series is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _mainWindowViewModel.BulkEdit.SelectRange(Series);
            e.Handled = true;
        }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _mainWindowViewModel.BulkEdit.Toggle(Series);
            e.Handled = true;
        }
    }

    static SeriesCardDisplay() => SeriesProperty.Changed.AddClassHandler<SeriesCardDisplay>((card, e) => card.OnSeriesChanged(e));

    private static readonly Animation _fadeInAnimation = new()
    {
        Duration = TimeSpan.FromMilliseconds(220),
        Easing = new CubicEaseOut(),
        FillMode = FillMode.Forward,
        Children =
        {
            new KeyFrame { Cue = new Cue(0.0), Setters = { new Setter(OpacityProperty, 0.3) } },
            new KeyFrame { Cue = new Cue(1.0), Setters = { new Setter(OpacityProperty, 1.0) } }
        }
    };

    // Scrolling recycles cards in a steady stream, so only cards that change right after a
    // quiet period (initial load, filter/sort change) get the short fade in.
    private const long FadeQuietMilliseconds = 250;
    private const long FadeBurstMilliseconds = 150;
    private static long _lastCardChangeMilliseconds;
    private static long _fadeBurstStartMilliseconds;
    private CancellationTokenSource? _fadeCancellation;

    private static long _fadeSuppressedUntilMilliseconds;

    /// <summary>Skips the per-card fade-in for <paramref name="duration"/>, while the window animates the cards itself.</summary>
    public static void SuppressFadeIn(TimeSpan duration) =>
        _fadeSuppressedUntilMilliseconds = Environment.TickCount64 + (long)duration.TotalMilliseconds;

    private static bool TryClaimFadeSlot()
    {
        long now = Environment.TickCount64;
        if (now < _fadeSuppressedUntilMilliseconds) return false;
        if (now - _lastCardChangeMilliseconds > FadeQuietMilliseconds)
        {
            _fadeBurstStartMilliseconds = now;
        }
        _lastCardChangeMilliseconds = now;
        return now - _fadeBurstStartMilliseconds <= FadeBurstMilliseconds;
    }

    private void CancelFadeIn()
    {
        _fadeCancellation?.Cancel();
        _fadeCancellation?.Dispose();
        _fadeCancellation = null;
    }

    private void FadeInIfSettled()
    {
        CancelFadeIn();
        if (!TryClaimFadeSlot())
        {
            return;
        }

        _fadeCancellation = new CancellationTokenSource();
        _ = _fadeInAnimation.RunAsync(this, _fadeCancellation.Token);
    }

    private const double PulsePeakScale = 1.06;
    private static readonly TimeSpan _pulseUpDuration = TimeSpan.FromMilliseconds(230);
    private static readonly TimeSpan _pulseDownDuration = TimeSpan.FromMilliseconds(420);

    // Avalonia has no animator for RenderTransform, and Animation only runs on visuals, so the
    // pulse uses transitions on the ScaleX/ScaleY of a per-card ScaleTransform.
    private readonly ScaleTransform _pulseScale = new(1, 1);
    private int _pulseVersion;

    private async Task PlayCompletionPulseAsync()
    {
        int version = ++_pulseVersion;
        _pulseScale.Transitions = BuildPulseTransitions(_pulseUpDuration);
        _pulseScale.ScaleX = PulsePeakScale;
        _pulseScale.ScaleY = PulsePeakScale;

        await Task.Delay(_pulseUpDuration);
        if (version != _pulseVersion) return;

        _pulseScale.Transitions = BuildPulseTransitions(_pulseDownDuration);
        _pulseScale.ScaleX = 1;
        _pulseScale.ScaleY = 1;
    }

    private static Transitions BuildPulseTransitions(TimeSpan duration) =>
    [
        new DoubleTransition { Property = ScaleTransform.ScaleXProperty, Duration = duration, Easing = new CubicEaseOut() },
        new DoubleTransition { Property = ScaleTransform.ScaleYProperty, Duration = duration, Easing = new CubicEaseOut() },
    ];

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        if (Series is not null && _loadedCoverSeriesId != Series.Id)
        {
            _userService.LoadSeriesCover(Series.Id);
            _loadedCoverSeriesId = Series.Id;
        }

        SubscribeToCompletion(Series);
        FadeInIfSettled();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_loadedCoverSeriesId != Guid.Empty)
        {
            _userService.ReleaseSeriesCover(_loadedCoverSeriesId);
            _loadedCoverSeriesId = Guid.Empty;
        }
        _completionSubscription?.Dispose();
        _completionSubscription = null;
        CancelFadeIn();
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

        if (_loadedCoverSeriesId != Guid.Empty)
        {
            _userService.ReleaseSeriesCover(_loadedCoverSeriesId);
            _loadedCoverSeriesId = Guid.Empty;
        }

        if (e.NewValue is Series newSeries)
        {
            _userService.LoadSeriesCover(newSeries.Id);
            _loadedCoverSeriesId = newSeries.Id;
            SubscribeToCompletion(newSeries);
            FadeInIfSettled();
        }
        else
        {
            _completionSubscription?.Dispose();
            _completionSubscription = null;
        }
    }

    private void SubscribeToCompletion(Series? series)
    {
        _completionSubscription?.Dispose();
        _completionSubscription = null;
        if (series is null) return;

        _lastKnownCurCount = series.CurVolumeCount;
        _completionSubscription = series.WhenAnyValue(x => x.CurVolumeCount)
            .Skip(1)
            .ObserveOn(TsundokuSchedulers.MainThread)
            .Subscribe(cur =>
            {
                uint prev = _lastKnownCurCount;
                _lastKnownCurCount = cur;
                if (!_isAttached) return;
                if (series.MaxVolumeCount == 0 || cur != series.MaxVolumeCount || prev >= series.MaxVolumeCount) return;

                try
                {
                    _ = PlayCompletionPulseAsync();
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Completion pulse animation failed on card for {SeriesId}", series.Id);
                }
            });
    }

    private async void OpenSiteLink(object? sender, PointerPressedEventArgs e)
    {
        if (Series?.Link is null)
        {
            return;
        }

        await ViewModelBase.OpenSiteLink(Series.Link.ToString());
    }

    private async void CopySeriesTitleAsync(object? sender, PointerPressedEventArgs e)
    {
        if (Language is not null && Series?.Titles is not null)
        {
            string title = Series.Titles.TryGetValue(Language.Value, out string? langTitle)
                ? langTitle
                : Series.Titles[TsundokuLanguage.Romaji];
            await ClipboardHelper.CopyToClipboardAsync(title);
        }
    }

    // Fades the bottom of a description that overflows, until it is scrolled to the end. ScrollChanged
    // also fires when the extent changes, so a recycled card picks up its new description's length.
    private void UpdateDescriptionFade(object? sender, ScrollChangedEventArgs e)
    {
        const double Tolerance = 1;
        double extent = DescriptionScroller.Extent.Height;
        double viewportBottom = DescriptionScroller.Offset.Y + DescriptionScroller.Viewport.Height;
        bool hasMoreBelow = extent > DescriptionScroller.Viewport.Height + Tolerance && viewportBottom < extent - Tolerance;
        DescriptionScroller.Classes.Set("fade-bottom", hasMoreBelow);
    }

    private async void OpenVolumesOwned(object? sender, PointerPressedEventArgs e)
    {
        if (Series is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            || TopLevel.GetTopLevel(this) is not Window owner)
        {
            return;
        }

        e.Handled = true;
        await Views.VolumesOwnedWindow.ShowForAsync(Series, Language ?? TsundokuLanguage.Romaji, owner);
    }

    private void SubtractVolume(object? sender, RoutedEventArgs e) => Series?.DecrementCurVolumeCount();

    private void AddVolume(object? sender, RoutedEventArgs e) => Series?.IncrementCurVolumeCount();

    private async void OpenEditSeriesInfoWindow(object? sender, RoutedEventArgs e)
    {
        if (_mainWindowViewModel is null || Series is null || sender is not Button seriesButton)
        {
            return;
        }

        seriesButton.Foreground = (SolidColorBrush)this.FindResource(ThemeResourceKeys.SeriesButtonIconHoverColor)!;
        seriesButton.Background = (SolidColorBrush)this.FindResource(ThemeResourceKeys.SeriesCardButtonBGHoverColor)!;
        seriesButton.BorderBrush = (SolidColorBrush)this.FindResource(ThemeResourceKeys.SeriesCardButtonBorderHoverColor)!;
        await _mainWindowViewModel.CreateEditSeriesDialog(Series);
        seriesButton.Foreground = (SolidColorBrush)this.FindResource(ThemeResourceKeys.SeriesButtonIconColor)!;
        seriesButton.Background = (SolidColorBrush)this.FindResource(ThemeResourceKeys.SeriesCardButtonBGColor)!;
        seriesButton.BorderBrush = (SolidColorBrush)this.FindResource(ThemeResourceKeys.SeriesCardButtonBorderColor)!;
    }
}