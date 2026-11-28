using DiscordRPC;

namespace Tsundoku.Services;

/// <summary>
/// Custom Discord RPC logger that suppresses a known harmless library exception.
/// </summary>
/// <remarks>
/// DiscordRPC throws a NullReferenceException in <c>Assets.Merge</c> when Discord echoes our presence
/// back; it only affects the library's cached copy of the presence, which Tsundoku never reads. The
/// library reports one exception as three separate Error calls (a header naming the exception type,
/// the exception message, then the stack trace), so the header is held until the stack trace shows
/// whether it is that known case. Anything else is logged in full.
/// </remarks>
internal sealed class FilteredDiscordLogger : DiscordRPC.Logging.ILogger
{
    private const string ExceptionHeaderPrefix = "Unhandled Exception while processing event:";
    private const string KnownFailingFrame = "Assets.Merge";

    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();
    private readonly Lock _gate = new();
    private readonly List<string> _pending = [];

    public DiscordRPC.Logging.LogLevel Level { get; set; } = DiscordRPC.Logging.LogLevel.Error;

    public void Trace(string message, params object[] args) { }
    public void Info(string message, params object[] args) { }
    public void Warning(string message, params object[] args) { }

    public void Error(string message, params object[] args)
    {
        string formatted = args.Length > 0 ? string.Format(message, args) : message;
        lock (_gate)
        {
            if (formatted.StartsWith(ExceptionHeaderPrefix, StringComparison.Ordinal))
            {
                FlushPending();
                _pending.Add(formatted);
                return;
            }

            if (_pending.Count == 0)
            {
                _logger.Warn("DiscordRPC: {Message}", formatted);
                return;
            }

            _pending.Add(formatted);
            if (!formatted.TrimStart().StartsWith("at ", StringComparison.Ordinal))
            {
                return;
            }

            if (formatted.Contains(KnownFailingFrame, StringComparison.Ordinal))
            {
                _pending.Clear();
            }
            else
            {
                FlushPending();
            }
        }
    }

    private void FlushPending()
    {
        if (_pending.Count == 0) return;
        _logger.Warn("DiscordRPC: {Message}", string.Join(Environment.NewLine, _pending));
        _pending.Clear();
    }
}

public static class DiscordRP
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();
    private static readonly Assets _staticAssets = new()
    {
        LargeImageKey = "rp_large_icon",
        LargeImageText = "Tsundoku"
    };
    private static DiscordRpcClient? _client;
    private static string _userName = string.Empty;
    private static PresenceState _presence = new();
    private static Button[]? _cachedButtons;
    private static bool _buttonsDirty = true;

    public static void Initialize()
    {
        if (_client is not null && _client.IsInitialized)
        {
            return;
        }

        try
        {
            _client = new DiscordRpcClient("1050229234674696252")
            {
                Logger = new FilteredDiscordLogger()
            };

            _client.OnError += (_, e) => _logger.Error("DiscordRPC error {0}: {1}", e.Code, e.Message);
            _client.OnConnectionFailed += (_, e) => _logger.Error("DiscordRPC connection failed: {0}", e);

            _client.OnReady += (_, msg) =>
            {
                try
                {
                    _userName = msg.User.Username;
                    _logger.Info("Connected to Discord with user: {0}", _userName);
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Error in OnReady handler");
                }
            };

            _client.Initialize();
            SetPresence();
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to initialize Discord Rich Presence. Discord may not be running.");
            _client?.Dispose();
            _client = null;
        }
    }

    public static void Deinitialize()
    {
        if (_client is not null && !_client.IsDisposed)
        {
            _logger.Info("Disconnected from Discord with user: {0}", _userName);
            _client.Dispose();
            _client = null;
        }
    }

    public static void SetPresence(
        string? details = null,
        string? state = null,
        bool refreshTimestamp = true,
        Button? additionalButton = null)
    {
        if (_client is null || !_client.IsInitialized)
        {
            return;
        }

        if (details is not null)
        {
            _presence.Details = details;
        }

        if (state is not null)
        {
            _presence.State = state;
        }

        if (refreshTimestamp || _presence.Timestamps is null)
        {
            _presence.Timestamps = Timestamps.Now;
        }

        if (_presence.Buttons.Count > 1)
        {
            _presence.Buttons.RemoveRange(1, _presence.Buttons.Count - 1);
            _buttonsDirty = true;
        }
        if (additionalButton is not null)
        {
            _logger.Debug("Adding additional button");
            _presence.Buttons.Add(additionalButton);
            _buttonsDirty = true;
        }

        ResetPresence();
    }

    private static void ResetPresence()
    {
        if (_client is null || !_client.IsInitialized || _client.IsDisposed)
        {
            return;
        }

        if (_buttonsDirty || _cachedButtons is null)
        {
            _cachedButtons = [.. _presence.Buttons];
            _buttonsDirty = false;
        }

        _client.SetPresence(new RichPresence
        {
            Details = _presence.Details,
            State = _presence.State,
            Timestamps = _presence.Timestamps,
            Buttons = _cachedButtons,
            Assets = _staticAssets
        });
    }

    public static void ClearPresence()
    {
        if (_client is null || !_client.IsInitialized)
        {
            return;
        }
        _presence = new PresenceState();
        _buttonsDirty = true;
        ResetPresence();
    }

    private sealed record PresenceState
    {
        public string? Details { get; set; } = "Manga & Light Novel Collection Tracking App";
        public string? State { get; set; } = "Browsing Collection";
        public Timestamps? Timestamps { get; set; }
        public List<Button> Buttons { get; set; } = [
            new Button
            {
                Label = "Download Tsundoku",
                Url = "https://apps.microsoft.com/detail/9P85XXDQFHS2?hl=en-us&gl=US&ocid=pdpshare"
            }
        ];
    }
}