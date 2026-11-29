using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NLog.Config;
using NLog.Extensions.Logging;
using NLog.Targets;
using NLog.Targets.Wrappers;
using System.Net;
using System.Net.Http.Headers;
using Tsundoku.Clients;
using System.Reactive.Linq;
using Tsundoku.Helpers;
using Tsundoku.Models;
using Tsundoku.ViewModels;
using Tsundoku.Views;

namespace Tsundoku;

public sealed partial class App : Application
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();
    public static Mutex? Mutex { get; set; }
    public static IServiceProvider? ServiceProvider { get; private set; }

    /// <summary>True while the main window is initiating app shutdown so secondary windows can let themselves close.</summary>
    public static bool IsShuttingDown { get; set; }

    public App()
    {
        // This constructor is required by Avalonia's AppBuilder.Configure<App>().
        // Do NOT put any DI logic here, as the ServiceProvider is not fully ready yet.
    }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            base.OnFrameworkInitializationCompleted(); // Still required
            return;
        }
        
        const string appName = "Tsundoku";
        Mutex = new Mutex(true, appName, out bool createdNew);

        ConfigureNLog();
        UnhandledErrorReporter.Register(desktop);
        SingleLinePasteHelper.Register();
        WindowFit.Register(static window => window is MainWindow);

        if (!createdNew)
        {
            _logger.Info("Application already running. Shutting down new instance.");
            desktop.TryShutdown(); // Use the 'desktop' variable declared above
        }
        else
        {
            _logger.Info(
                "Tsundoku v{Version} ({BuildConfiguration}) starting up on {OS} ({Architecture}), {Runtime}",
                ViewModelBase.CUR_TSUNDOKU_VERSION,
#if DEBUG
                "Debug",
#else
                "Release",
#endif
                System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                System.Runtime.InteropServices.RuntimeInformation.OSArchitecture,
                System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);

            // Pre-load theme before splash so it uses correct colors.
            // FileStream + JsonDocument.Parse(stream) skips the intermediate UTF-16 string allocation.
            try
            {
                string userDataPath = AppFileHelper.GetFilePath("UserData.json");
                if (File.Exists(userDataPath))
                {
                    using FileStream stream = new(userDataPath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, options: FileOptions.SequentialScan);
                    using JsonDocument doc = JsonDocument.Parse(stream);
                    if (doc.RootElement.TryGetProperty("MainTheme", out JsonElement mainThemeEl))
                    {
                        string? mainTheme = mainThemeEl.GetString();
                        if (mainTheme is not null && doc.RootElement.TryGetProperty("SavedThemes", out JsonElement themesArray))
                        {
                            foreach (JsonElement themeEl in themesArray.EnumerateArray())
                            {
                                if (themeEl.TryGetProperty("ThemeName", out JsonElement nameEl) && nameEl.GetString() == mainTheme)
                                {
                                    TsundokuTheme? theme = themeEl.Deserialize(TsundokuThemeModelContext.Default.TsundokuTheme);
                                    if (theme is not null)
                                    {
                                        ThemeResourceService svc = new();
                                        svc.ApplyTheme(theme);
                                        _logger.Info("Pre-loaded theme '{Theme}' for splash screen", mainTheme);
                                    }
                                    break;
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Could not pre-load theme for splash screen, using defaults");
            }

            // Show splash screen
            SplashWindow splash = new();
            desktop.MainWindow = splash;

            desktop.Exit += (_, _) =>
            {
                _logger.Info("Disposing Application...");
                DiscordRP.Deinitialize();

                if (ServiceProvider is IDisposable disposable)
                {
                    disposable.Dispose();
                    ServiceProvider = null;
                }

                LogManager.Shutdown();

                Mutex?.Dispose();
                Mutex = null;
            };

            // Load everything after the splash is visible
            splash.Opened += async (_, _) =>
            {
                try
                {
                    // Let the splash window fully render before starting heavy work
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(static () => { }, Avalonia.Threading.DispatcherPriority.Background);

                    splash.UpdateStatus("Initializing services");
                    ServiceCollection services = new();
                    ConfigureServices(services);
                    ServiceProvider = services.BuildServiceProvider();
                    AppLog.SetFactory(ServiceProvider.GetRequiredService<ILoggerFactory>());

                    splash.UpdateStatus("Loading user data");
                    IUserService userService = ServiceProvider.GetRequiredService<IUserService>();

                    // Discord connection and user-data load are independent — run them concurrently.
                    Task discordInitTask = Task.Run(DiscordRP.Initialize);
                    Task userDataTask = userService.LoadUserDataAsync();

                    try
                    {
                        await userDataTask;
                    }
                    catch (Exception ex)
                    {
                        _logger.Fatal(ex, "FATAL ERROR: Failed to load essential user data on startup. Shutting down.");
                        await ErrorDialog.ShowAsync(splash, "Tsundoku Failed to Start", "Tsundoku could not load your collection data and has to close.", ex);
                        desktop.Shutdown(1);
                        return;
                    }

                    // Discord is non-critical — don't fail startup if it errors.
                    _ = discordInitTask.ContinueWith(
                        t => _logger.Warn(t.Exception, "Discord RPC initialization failed"),
                        TaskContinuationOptions.OnlyOnFaulted);

                    CoverRerenderService coverRerender = ServiceProvider.GetRequiredService<CoverRerenderService>();
                    if (coverRerender.IsPending)
                    {
                        splash.UpdateStatus("Upgrading cover images");
                        Progress<(int Done, int Total)> coverProgress = new(p => splash.UpdateStatus($"Upgrading cover images {p.Done} / {p.Total}"));
                        await coverRerender.RerenderPendingAsync(coverProgress);
                    }

                    splash.UpdateStatus("Applying theme");
                    IThemeResourceService themeResourceService = ServiceProvider.GetRequiredService<IThemeResourceService>();
                    TsundokuTheme? initialTheme = userService.GetCurrentThemeSnapshot();
                    if (initialTheme is not null)
                    {
                        themeResourceService.ApplyTheme(initialTheme);
                    }

                    IDisposable themeSubscription = userService.CurrentTheme
                        .Where(t => t is not null)
                        .Subscribe(theme => themeResourceService.ApplyTheme(theme!));

                    desktop.Exit += (_, _) => themeSubscription.Dispose();

                    // Apply glassmorphism if user has it enabled
                    if (userService.GetCurrentUserSnapshot()?.GlassmorphismEnabled == true)
                    {
                        GlassmorphismService.Apply(true);
                    }

                    splash.UpdateStatus("Building UI");
                    MainWindowViewModel mainViewModel = ServiceProvider.GetRequiredService<MainWindowViewModel>();
                    MainWindow mainWindow = new(
                        mainViewModel,
                        userService,
                        ServiceProvider.GetRequiredService<IApiHealthCheckService>(),
                        ServiceProvider.GetRequiredService<IPopupDialogService>(),
                        ServiceProvider);

                    mainWindow.Opened += async (_, _) =>
                    {
                        await RenderingInfo.LogBackendAsync(mainWindow);

                        if (mainViewModel.ShouldShowChangelog())
                        {
                            await Task.Delay(500);
                            mainWindow.Activate();

                            ChangelogWindow changelog = new() { DataContext = mainViewModel };
                            changelog.SetVersion(ViewModelBase.CUR_TSUNDOKU_VERSION);
                            await changelog.ShowDialog(mainWindow);
                            mainViewModel.MarkChangelogSeen();
                        }
                    };

                    // Swap splash for main window
                    desktop.MainWindow = mainWindow;
                    GlassmorphismService.ApplyToWindow(mainWindow, GlassmorphismService.IsEnabled);
                    mainWindow.Show();
                    mainWindow.Activate();
                    mainWindow.Focus();
                    splash.Close();
                }
                catch (Exception ex)
                {
                    _logger.Fatal(ex, "Failed during startup");
                    await ErrorDialog.ShowAsync(splash, "Tsundoku Failed to Start", "Tsundoku ran into an error while starting and has to close.", ex);
                    desktop.Shutdown(1);
                }
            };
            splash.Show();
        }
        base.OnFrameworkInitializationCompleted();
    }

    // Configure your application's services for Dependency Injection
    public static void ConfigureServices(IServiceCollection services)
    {
        // You can configure a specific named HttpClient if needed
        services.AddHttpClient("AddCoverClient", client =>
        {
            client.DefaultRequestVersion = HttpVersion.Version30;
            client.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower;

            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Tsundoku", ViewModelBase.CUR_TSUNDOKU_VERSION));
            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(https://github.com/Sigrec/Tsundoku)"));

            client.Timeout = TimeSpan.FromSeconds(60);
        }).SetHandlerLifetime(TimeSpan.FromMinutes(5));

        services.AddHttpClient("ColorApiClient", client =>
        {
            client.BaseAddress = new Uri("https://www.thecolorapi.com/");
            client.Timeout = TimeSpan.FromSeconds(15);
        }).SetHandlerLifetime(TimeSpan.FromMinutes(10));

        services.AddSingleton<ColorApi>();

        services.AddHttpClient("MangaDexClient", client =>
        {
            client.BaseAddress = new Uri("https://api.mangadex.org/");
            client.DefaultRequestVersion = HttpVersion.Version30;
            client.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower;

            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Tsundoku", ViewModelBase.CUR_TSUNDOKU_VERSION));
            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(https://github.com/Sigrec/Tsundoku)"));

            client.Timeout = TimeSpan.FromSeconds(90);
        })
        .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        // MangaDex holds this client for the whole session, so a rotated handler could never be freed;
        // PooledConnectionLifetime already recycles connections (and picks up DNS changes) every 5 minutes.
        .SetHandlerLifetime(Timeout.InfiniteTimeSpan);

        // --- AniList GraphQL Client Setup ---
        services.AddHttpClient("AniListHttpClient", client =>
        {
            client.BaseAddress = new Uri("https://graphql.anilist.co");
            client.Timeout = TimeSpan.FromMinutes(2);
            client.DefaultRequestVersion = HttpVersion.Version20;
            client.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower;

            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Tsundoku", ViewModelBase.CUR_TSUNDOKU_VERSION));
            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(https://github.com/Sigrec/Tsundoku)"));

            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        })
        .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        // Same as MangaDex: held for the whole session, so connections are recycled by PooledConnectionLifetime instead.
        .SetHandlerLifetime(Timeout.InfiniteTimeSpan)
        .AddTypedClient<AniListGraphQLClient>();

        services.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Trace);
            // Filter out framework HTTP chatter at the source — cheaper than dropping
            // it downstream in NLog, and matches the standard .NET config pattern.
            builder.AddFilter("Microsoft.Extensions.Http", Microsoft.Extensions.Logging.LogLevel.Warning);
            builder.AddFilter("System.Net.Http", Microsoft.Extensions.Logging.LogLevel.Warning);
            ConfigureExtensions.AddNLog(builder);
        });

        services.AddSingleton<BitmapHelper>();
        services.AddSingleton<MangaDex>();
        services.AddSingleton<AniList>();
        services.AddSingleton<BulkEditViewModel>();
        services.AddSingleton<CardViewViewModel>();
        services.AddSingleton<CoverRerenderService>();
        services.AddSingleton<MainWindowViewModel>();

        services.AddSingleton<IUserService, UserService>();
        services.AddSingleton<ISharedSeriesCollectionProvider, SharedSeriesCollectionProvider>();
        services.AddSingleton<IApiHealthCheckService, ApiHealthCheckService>();
        services.AddSingleton<ICurrencyRateService, CurrencyRateService>();
        services.AddSingleton<IUserBackupService, UserBackupService>();

        services.AddTransient<LoadingDialogViewModel>();
        services.AddTransient<ILoadingDialogService, LoadingDialogService>();

        services.AddSingleton<AddNewSeriesWindow>();
        services.AddSingleton<AddNewSeriesViewModel>();

        services.AddSingleton<UserSettingsWindow>();
        services.AddSingleton<UserSettingsViewModel>();

        services.AddSingleton<CollectionThemeWindow>();
        services.AddSingleton<ThemeSettingsViewModel>();

        services.AddSingleton<PriceAnalysisWindow>();
        services.AddSingleton<PriceAnalysisViewModel>();

        services.AddSingleton<CollectionStatsWindow>();
        services.AddSingleton<CollectionStatsViewModel>();

        services.AddSingleton<UserNotesWindow>();
        services.AddSingleton<UserNotesWindowViewModel>();

        services.AddSingleton<TrashWindow>();
        services.AddSingleton<TrashViewModel>();

        services.AddTransient<RandomPickerViewModel>();

        services.AddTransient<EditSeriesInfoWindow>();

        services.AddTransient<PopupDialogViewModel>();
        services.AddTransient<IPopupDialogService, PopupDialogService>();

        services.AddSingleton<IThemeResourceService, ThemeResourceService>();
    }

    public static void ConfigureNLog()
    {
        string localCachePath = AppFileHelper.GetFolderPath("Logs");

        // Grab (or create) existing NLog configuration
        LoggingConfiguration config = LogManager.Configuration ?? new LoggingConfiguration();

        // Configure (or create) the file target
        FileTarget? fileTarget = config.FindTargetByName<FileTarget>("TsundokuLogs");
        if (fileTarget is null)
        {
            fileTarget = new FileTarget("TsundokuLogs")
            {
                Layout = "${longdate:universalTime=true} [${uppercase:${level:format=TriLetter}}] (${logger}) - ${message} ${exception:format=ToString,StackTrace}",
                FileName = Path.Combine(localCachePath, "TsundokuLogs.log"),
                ArchiveFileName = Path.Combine(localCachePath, "TsundokuLogs.{#}.log"),
                ArchiveSuffixFormat = "_{1:dd_MM_yyyy}_{0:00}",
                ArchiveEvery = FileArchivePeriod.Day,
                MaxArchiveFiles = 7,
                KeepFileOpen = false,
                AutoFlush = false,
                BufferSize = 65536,
                OpenFileCacheSize = 10,
                OpenFileCacheTimeout = 30,
                OpenFileFlushTimeout = 5
            };
        }
        else
        {
            fileTarget.FileName = Path.Combine(localCachePath, "TsundokuLogs.log");
            fileTarget.ArchiveFileName = Path.Combine(localCachePath, "TsundokuLogs.{#}.log");
        }

        AsyncTargetWrapper asyncWrapper = new(fileTarget)
        {
            Name = "TsundokuLogsAsync",
            OverflowAction = AsyncTargetWrapperOverflowAction.Discard,
            QueueLimit = 10000,
            TimeToSleepBetweenBatches = 50
        };
        config.AddTarget(asyncWrapper);

    #if DEBUG
        // Configure (or create) the console target (only in DEBUG)
        ColoredConsoleTarget? consoleTarget = config.FindTargetByName<ColoredConsoleTarget>("TsundokuConsole");
        if (consoleTarget is null)
        {
            consoleTarget = new ColoredConsoleTarget("TsundokuConsole")
            {
                Layout = "${longdate:universalTime=true} [${uppercase:${level:format=TriLetter}}] (${logger}) - ${message} ${exception:format=ToString,StackTrace}"
            };
            config.AddTarget(consoleTarget);
        }
    #endif

        // Clear existing rules for these targets (avoid duplicates)
        for (int i = config.LoggingRules.Count - 1; i >= 0; i--)
        {
            LoggingRule rule = config.LoggingRules[i];
            if (rule.Targets.Any(t =>
                t == fileTarget
                || t == asyncWrapper
    #if DEBUG
                || t == consoleTarget
    #endif
            ))
            {
                config.LoggingRules.RemoveAt(i);
            }
        }

        // --- Namespace-specific filtering for MangaAndLightNovelWebScrape.* ---

        // Null target to swallow low levels
        NullTarget? blackHole = config.FindTargetByName<NullTarget>("BlackHole");
        if (blackHole is null)
        {
            blackHole = new NullTarget("BlackHole");
            config.AddTarget(blackHole);
        }

        // 1) Drop Trace..Info for that namespace, and stop processing
        LoggingRule dropLowLevels = new("MangaAndLightNovelWebScrape.*", NLog.LogLevel.Trace, NLog.LogLevel.Info, blackHole)
        {
            Final = true
        };
        config.LoggingRules.Add(dropLowLevels);

        // 2) Allow Warn..Fatal for that namespace, and stop processing (so it won't hit catch-alls)
        LoggingRule allowWarnPlus = new("MangaAndLightNovelWebScrape.*", NLog.LogLevel.Warn, NLog.LogLevel.Fatal, asyncWrapper)
        {
            Final = true
        };
    #if DEBUG
        allowWarnPlus.Targets.Add(consoleTarget);
    #endif
        config.LoggingRules.Add(allowWarnPlus);

        // 3) Drop HttpClient request/response chatter — only surface Warn+
        LoggingRule dropHttpClientChatter = new("System.Net.Http.HttpClient.*", NLog.LogLevel.Trace, NLog.LogLevel.Info, blackHole)
        {
            Final = true
        };
        config.LoggingRules.Add(dropHttpClientChatter);

        // 4) Drop HttpClientFactory handler-rotation chatter (expiry and cleanup cycles every few seconds).
        //    The Microsoft.Extensions.Http filter in AddLogging doesn't apply, because AddNLog removes
        //    logger-factory filters by default.
        LoggingRule dropHttpClientFactoryChatter = new("Microsoft.Extensions.Http.*", NLog.LogLevel.Trace, NLog.LogLevel.Info, blackHole)
        {
            Final = true
        };
        config.LoggingRules.Add(dropHttpClientFactoryChatter);

        // --- Default catch-alls ---
        config.LoggingRules.Add(new LoggingRule("*", NLog.LogLevel.Info, NLog.LogLevel.Fatal, asyncWrapper));
    #if DEBUG
        config.LoggingRules.Add(new LoggingRule("*", NLog.LogLevel.Debug, NLog.LogLevel.Fatal, consoleTarget));
    #endif

        LogManager.Configuration = config;
        LogManager.ReconfigExistingLoggers();
    }
}