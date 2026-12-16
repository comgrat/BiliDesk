using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;

namespace BiliDesk.Controls;

public partial class PlayerHostControl : UserControl
{
    private bool _isReady;
    private bool _isInitializing;
    private string? _playerPageUrl;
    private readonly Queue<string> _pendingMessages = new();

    public double CurrentPlaybackSeconds { get; private set; }

    public event Action<int, double>? QualityChangeRequested;
    public event Action<double>? StreamExpiredRequested;
    public event Action<int>? HeartbeatReported;
    public event Action<bool>? PlayStateChanged;
    public event Action<int, int>? VideoDimensionsChanged;
    public event Action<string, int, double>? SendDanmakuRequested;
    public event Action? FullscreenToggleRequested;
    public event Action? FullscreenExitRequested;
    public event Action? MiniPlayerToggleRequested;
    public event Action? ReloadLiveRequested;
    public event Action? SidebarToggleRequested;
    public event Action? PlaybackEnded;
    public event Action<string, long?>? PlayVideoRequested;
    public event Action? PlayNextRequested;
    public event Action<string, string, string>? SubtitleTrackRequested;
    public event Action<JsonElement>? PlayerSettingsChanged;

    public PlayerHostControl()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    public void ConfigureServerUrl(string playerPageUrl)
    {
        _playerPageUrl = playerPageUrl;
        if (IsLoaded && !_isReady && !_isInitializing)
        {
            _ = InitializeWebViewAsync();
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!_isReady && !_isInitializing && !string.IsNullOrEmpty(_playerPageUrl))
        {
            await InitializeWebViewAsync();
        }
    }

    private async Task InitializeWebViewAsync()
    {
        if (_isInitializing || string.IsNullOrEmpty(_playerPageUrl)) return;
        _isInitializing = true;

        try
        {
            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BiliDesk",
                "WebView2Player");
            Directory.CreateDirectory(userDataFolder);

            // Disable DirectComposition hardware video overlays (MPO) to prevent Windows 11 DWM
            // promote/demote flicker while preserving full D3D11 hardware video decoding.
            var options = new CoreWebView2EnvironmentOptions(
                "--autoplay-policy=no-user-gesture-required " +
                "--disable-background-timer-throttling " +
                "--disable-renderer-backgrounding " +
                "--disable-backgrounding-occluded-windows " +
                "--disable-direct-composition-video-overlays");
            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder, options);
            await WebPlayer.EnsureCoreWebView2Async(env);

            WebPlayer.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            WebPlayer.CoreWebView2.Settings.IsStatusBarEnabled = false;
            WebPlayer.CoreWebView2.Settings.IsZoomControlEnabled = false;
            WebPlayer.CoreWebView2.Settings.AreDevToolsEnabled = false;
            // WebView2's WPF wrapper forwards AcceleratorKeyPressed as PreviewKeyDown.
            // Consume F12 before the browser and let the frame check editable focus.
            WebPlayer.PreviewKeyDown += OnPlayerAccelerator;

            WebPlayer.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
            WebPlayer.CoreWebView2.Navigate(_playerPageUrl);
        }
        catch (Exception ex)
        {
            InitOverlay.Visibility = Visibility.Visible;
            if (InitOverlay.Child is StackPanel sp && sp.Children[0] is TextBlock tb)
            {
                tb.Text = $"播放核心初始化失败（请确认 WebView2 运行时正常）：{ex.Message}";
            }
        }
    }

    private void OnPlayerAccelerator(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var alt = Keyboard.Modifiers == ModifierKeys.Alt;
        var code = (key, alt) switch
        {
            (Key.F12, false) when Keyboard.Modifiers == ModifierKeys.None => "F12",
            (Key.Left, true) => "ArrowLeft",
            (Key.Right, true) => "ArrowRight",
            _ => null
        };
        if (code is null) return;
        e.Handled = true;
        if (!e.IsRepeat)
            Dispatcher.BeginInvoke(() => SendMessageIfReady(new
            {
                type = "shortcut", code, altKey = alt, checkFocus = true
            }));
    }

    public void SendShortcut(string code, string phase = "down", bool shiftKey = false)
    {
        if (code == "Slash" && phase == "down" && _isReady) WebPlayer.Focus();
        SendMessageIfReady(new { type = "shortcut", code, phase, shiftKey });
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            if (!string.Equals(e.Source, _playerPageUrl, StringComparison.Ordinal)) return;
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;
            if (string.IsNullOrEmpty(type)) return;

            switch (type)
            {
                case "focusSearch":
                    (Window.GetWindow(this) as Views.MainWindow)?.FocusSearch();
                    break;
                case "goBack":
                case "goForward":
                    if (Window.GetWindow(this)?.DataContext is ViewModels.MainViewModel main)
                    {
                        if (type == "goBack") _ = main.GoBackAsync();
                        else _ = main.GoForwardAsync();
                    }
                    break;
                case "playPrevEpisode":
                case "playNextEpisode":
                    if (DataContext is ViewModels.PlayerViewModel player)
                        _ = type == "playPrevEpisode" ? player.PlayPrevEpisodeAsync() : player.PlayNextEpisodeAsync();
                    break;
                case "videoAction":
                    if (Window.GetWindow(this)?.DataContext is ViewModels.MainViewModel vm &&
                        root.TryGetProperty("action", out var action) && action.GetString() is { } name &&
                        (vm.IsNowPlayingLive ? ReferenceEquals(DataContext, vm.LivePlayerVm) : ReferenceEquals(DataContext, vm.PlayerVm)))
                        vm.ExecutePlayerAction(name);
                    break;
                case "ready":
                    _isReady = true;
                    InitOverlay.Visibility = Visibility.Collapsed;
                    FlushPendingMessages();
                    break;
                case "timeTick":
                    if (root.TryGetProperty("currentTime", out var ctProp) && ctProp.ValueKind == JsonValueKind.Number)
                    {
                        CurrentPlaybackSeconds = ctProp.GetDouble();
                    }
                    break;
                case "qualityChange":
                    if (root.TryGetProperty("qualityId", out var qId))
                    {
                        var curTime = root.TryGetProperty("currentTime", out var ct) ? ct.GetDouble() : 0;
                        QualityChangeRequested?.Invoke(qId.GetInt32(), curTime);
                    }
                    break;
                case "streamExpired":
                    {
                        var curTime = root.TryGetProperty("currentTime", out var ct) ? ct.GetDouble() : 0;
                        StreamExpiredRequested?.Invoke(curTime);
                    }
                    break;
                case "heartbeat":
                    if (root.TryGetProperty("playedSeconds", out var sec))
                    {
                        HeartbeatReported?.Invoke(sec.GetInt32());
                    }
                    break;
                case "playState":
                    if (root.TryGetProperty("isPlaying", out var ip) && ip.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    {
                        PlayStateChanged?.Invoke(ip.GetBoolean());
                    }
                    break;
                case "videoDimensions":
                    if (root.TryGetProperty("width", out var vwProp) && vwProp.ValueKind == JsonValueKind.Number
                        && root.TryGetProperty("height", out var vhProp) && vhProp.ValueKind == JsonValueKind.Number)
                    {
                        var vw = vwProp.GetInt32();
                        var vh = vhProp.GetInt32();
                        if (vw > 0 && vh > 0) VideoDimensionsChanged?.Invoke(vw, vh);
                    }
                    break;
                case "sendDanmaku":
                    if (root.TryGetProperty("text", out var dmTextProp) && dmTextProp.ValueKind == JsonValueKind.String)
                    {
                        var text = dmTextProp.GetString() ?? string.Empty;
                        var reqId = root.TryGetProperty("requestId", out var ridProp) && ridProp.ValueKind == JsonValueKind.Number
                            ? ridProp.GetInt32() : 0;
                        var curTime = root.TryGetProperty("currentTime", out var dmtProp) && dmtProp.ValueKind == JsonValueKind.Number
                            ? dmtProp.GetDouble() : CurrentPlaybackSeconds;
                        SendDanmakuRequested?.Invoke(text, reqId, curTime);
                    }
                    break;
                case "toggleFullscreen":
                    FullscreenToggleRequested?.Invoke();
                    break;
                case "exitFullscreen":
                    FullscreenExitRequested?.Invoke();
                    break;
                case "toggleMiniPlayer":
                    MiniPlayerToggleRequested?.Invoke();
                    break;
                case "reloadLive":
                    ReloadLiveRequested?.Invoke();
                    break;
                case "toggleSidebar":
                    SidebarToggleRequested?.Invoke();
                    break;
                case "ended":
                    PlaybackEnded?.Invoke();
                    break;
                case "playVideo":
                    if (root.TryGetProperty("bvid", out var bvidProp) && bvidProp.ValueKind == JsonValueKind.String)
                    {
                        var bvid = bvidProp.GetString();
                        long? cid = null;
                        if (root.TryGetProperty("cid", out var cidProp))
                        {
                            if (cidProp.ValueKind == JsonValueKind.Number && cidProp.TryGetInt64(out var cidNum) && cidNum > 0)
                                cid = cidNum;
                            else if (cidProp.ValueKind == JsonValueKind.String && long.TryParse(cidProp.GetString(), out var cidStr) && cidStr > 0)
                                cid = cidStr;
                        }
                        if (!string.IsNullOrWhiteSpace(bvid)) PlayVideoRequested?.Invoke(bvid, cid);
                    }
                    break;
                case "playNext":
                    PlayNextRequested?.Invoke();
                    break;
                case "selectSubtitle":
                    {
                        var trackId = root.TryGetProperty("trackId", out var tid) && tid.ValueKind == JsonValueKind.String
                            ? tid.GetString() ?? string.Empty : string.Empty;
                        var url = root.TryGetProperty("url", out var urlProp) && urlProp.ValueKind == JsonValueKind.String
                            ? urlProp.GetString() ?? string.Empty : string.Empty;
                        var lan = root.TryGetProperty("lan", out var lanProp) && lanProp.ValueKind == JsonValueKind.String
                            ? lanProp.GetString() ?? string.Empty : string.Empty;
                        if (!string.IsNullOrWhiteSpace(url)) SubtitleTrackRequested?.Invoke(trackId, url, lan);
                    }
                    break;
                case "settingsChanged":
                    PlayerSettingsChanged?.Invoke(root.Clone());
                    break;
            }
        }
        catch
        {
            // Ignore malformed messages
        }
    }

    public void SendMessage(object message)
    {
        var json = JsonSerializer.Serialize(message);
        if (_isReady && WebPlayer.CoreWebView2 is not null)
        {
            Dispatcher.Invoke(() => WebPlayer.CoreWebView2.PostWebMessageAsJson(json));
        }
        else
        {
            _pendingMessages.Enqueue(json);
        }
    }

    public void SendMessageIfReady(object message)
    {
        if (!_isReady || WebPlayer.CoreWebView2 is null) return;
        var json = JsonSerializer.Serialize(message);
        Dispatcher.Invoke(() => WebPlayer.CoreWebView2.PostWebMessageAsJson(json));
    }

    public void StopPlayback()
    {
        CurrentPlaybackSeconds = 0;
        // A quick return and close can precede WebView2's ready event.
        // Never replay a queued load once its preview has been dismissed.
        _pendingMessages.Clear();
        if (_isReady && WebPlayer.CoreWebView2 is not null)
        {
            SendMessage(new { type = "stop" });
        }
    }

    public void TogglePlayPause()
    {
        if (_isReady && WebPlayer.CoreWebView2 is not null)
        {
            SendMessage(new { type = "togglePlay" });
        }
    }

    public void SeekTo(double seconds) => SendMessage(new { type = "seek", seconds });

    public void SetMiniMode(bool enabled) => SendMessage(new { type = "setMiniMode", enabled });

    public void SetFullscreenMode(bool enabled) => SendMessage(new { type = "setFullscreenMode", enabled });

    public void RefreshHostBounds()
    {
        WebPlayer.InvalidateMeasure();
        WebPlayer.UpdateLayout();
    }

    public void AppendLocalDanmaku(string text, string color = "#FFFFFF")
        => SendMessage(new { type = "appendLocalDanmaku", text, color });

    public void SendDanmakuResult(int requestId, bool ok, string? message = null)
        => SendMessage(new { type = "danmakuSendResult", requestId, ok, message });

    public void PushLiveDanmaku(string text, string color = "#FFFFFF", bool isSelf = false)
        => SendMessage(new { type = "pushLiveDanmaku", text, color, isSelf });

    private void FlushPendingMessages()
    {
        while (_pendingMessages.Count > 0 && WebPlayer.CoreWebView2 is not null)
        {
            var json = _pendingMessages.Dequeue();
            WebPlayer.CoreWebView2.PostWebMessageAsJson(json);
        }
    }
}
