using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows;
using BiliDesk.Models;
using BiliDesk.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliDesk.ViewModels;

public partial class LivePlayerViewModel : ObservableObject, IDisposable
{
    private readonly BiliApiService _api;
    private readonly LocalMediaServer _mediaServer;
    private readonly BiliLiveDanmakuClient _danmakuClient = new();
    private readonly Func<AppSettings> _settingsProvider;
    private readonly Action<AppSettings> _saveSettings;
    private readonly Func<UserNavInfo?> _userProvider;
    private readonly Action<string> _notify;
    private readonly List<(string Text, DateTimeOffset SentAt)> _recentSelfSent = [];

    private CancellationTokenSource? _loadCts;
    private int _streamRequest;
    private int _currentQuality = 10000;

    [ObservableProperty] private LiveRoomDetail? _detail;
    [ObservableProperty] private double _videoAspectRatio = 16.0 / 9.0;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private bool _isChatPanelOpen = true;
    [ObservableProperty] private bool _isFollowingAnchor;
    [ObservableProperty] private bool _isSharePanelOpen;
    [ObservableProperty] private string _watchedText = string.Empty;
    [ObservableProperty] private string _chatInput = string.Empty;
    [ObservableProperty] private bool _isSendingChat;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _chatConnectionState = "disconnected"; // connecting | connected | reconnecting | disconnected

    public ObservableCollection<LiveChatMessage> ChatMessages { get; } = [];

    public event Action<object>? LiveLoadRequested;
    public event Action<object>? PlayerSettingsPushed;
    public event Action? PlaybackSettingsChanged;
    public event Action<string, string, bool>? LiveDanmakuPushed;
    public event Action? ChatAppended;
    public event Action? TogglePlayRequested;
    public event Action? StopRequested;

    public string MetaSummary => Detail is null
        ? string.Empty
        : $"{Detail.AreaBadge} · 房间号 {Detail.RoomId}"
          + (string.IsNullOrEmpty(WatchedText) ? string.Empty : $" · {WatchedText}");

    public string ChatStatusText => ChatConnectionState switch
    {
        "connected" => "弹幕已连接",
        "connecting" => "正在连接...",
        "reconnecting" => "正在重连...",
        _ => "连接已断开"
    };

    public bool IsChatConnected => ChatConnectionState == "connected";
    public bool IsChatDisconnected => ChatConnectionState == "disconnected";
    public string ChatPanelToggleLabel => IsChatPanelOpen ? "收起聊天室" : "展开聊天室";

    public void UpdateVideoDimensions(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        var ratio = Math.Clamp((double)width / height, 0.42, 2.5);
        if (Math.Abs(ratio - VideoAspectRatio) > 0.005)
        {
            VideoAspectRatio = ratio;
        }
    }

    partial void OnIsChatPanelOpenChanged(bool value) => OnPropertyChanged(nameof(ChatPanelToggleLabel));

    partial void OnChatConnectionStateChanged(string value)
    {
        OnPropertyChanged(nameof(ChatStatusText));
        OnPropertyChanged(nameof(IsChatConnected));
        OnPropertyChanged(nameof(IsChatDisconnected));
    }

    public LivePlayerViewModel(
        BiliApiService api,
        LocalMediaServer mediaServer,
        Func<AppSettings> settingsProvider,
        Action<AppSettings> saveSettings,
        Func<UserNavInfo?> userProvider,
        Action<string> notify)
    {
        _api = api;
        _mediaServer = mediaServer;
        _settingsProvider = settingsProvider;
        _saveSettings = saveSettings;
        _userProvider = userProvider;
        _notify = notify;

        _danmakuClient.MessageReceived += OnLiveChatMessageReceived;
        _danmakuClient.WatchedTextUpdated += OnWatchedTextUpdated;
        _danmakuClient.ConnectionStateChanged += OnChatConnectionStateChangedFromClient;
    }

    public async Task LoadRoomAsync(long roomId)
    {
        _streamRequest++;
        _loadCts?.Cancel();
        _loadCts = new CancellationTokenSource();
        var ct = _loadCts.Token;

        await _danmakuClient.DisconnectAsync();
        if (ct.IsCancellationRequested) return;
        ChatMessages.Clear();
        _recentSelfSent.Clear();
        StatusMessage = string.Empty;
        WatchedText = string.Empty;
        IsSharePanelOpen = false;
        VideoAspectRatio = 16.0 / 9.0;
        ChatConnectionState = "connecting";
        IsLoading = true;

        try
        {
            var detail = await _api.GetLiveRoomDetailAsync(roomId, ct);
            ct.ThrowIfCancellationRequested();
            if (detail is null)
            {
                StatusMessage = $"未找到直播间 {roomId}。";
                ChatConnectionState = "disconnected";
                return;
            }

            Detail = detail;
            IsFollowingAnchor = detail.IsFollowing;
            WatchedText = detail.OnlineCount > 0 ? $"{VideoCard.FormatCount(detail.OnlineCount)} 人气" : string.Empty;
            OnPropertyChanged(nameof(MetaSummary));

            if (!detail.IsLive)
            {
                StatusMessage = $"主播「{detail.AnchorName}」当前{detail.StatusText}（房间号 {detail.RoomId}）。";
                ChatConnectionState = "disconnected";
                StopRequested?.Invoke();
                return;
            }

            var playTask = LoadLiveStreamAsync(detail.RoomId, _currentQuality, ct);
            var dmTask = ConnectLiveDanmakuAsync(detail.RoomId, includeHistory: true, ct);
            await Task.WhenAll(playTask, dmTask);
        }
        catch (OperationCanceledException)
        {
            // Superseded
        }
        catch (Exception ex)
        {
            StatusMessage = $"进入直播间失败：{ex.Message}";
            ChatConnectionState = "disconnected";
        }
        finally
        {
            if (!ct.IsCancellationRequested) IsLoading = false;
        }
    }

    public async Task RefreshAfterLoginAsync()
    {
        if (Detail is null || !Detail.IsLive) return;
        var roomId = Detail.RoomId;
        try
        {
            var updated = await _api.GetLiveRoomDetailAsync(roomId);
            if (Detail?.RoomId != roomId) return;
            if (updated is not null)
            {
                IsFollowingAnchor = updated.IsFollowing;
            }
            await ConnectLiveDanmakuAsync(roomId, includeHistory: false, CancellationToken.None);
        }
        catch
        {
            // Non-fatal
        }
    }

    private async Task LoadLiveStreamAsync(long realRoomId, int quality, CancellationToken ct)
    {
        if (Detail is null) return;

        int request = ++_streamRequest;
        var playInfo = await _api.GetLivePlayInfoAsync(realRoomId, quality, ct);
        if (ct.IsCancellationRequested || request != _streamRequest || Detail?.RoomId != realRoomId) return;
        if (playInfo is null || playInfo.Streams.Count == 0)
        {
            StatusMessage = "无法获取直播流地址（主播可能已下播或直播间受限）。";
            return;
        }

        _currentQuality = playInfo.CurrentQuality > 0 ? playInfo.CurrentQuality : quality;

        // Prioritize HLS-fMP4 (native MSE zero-dependency) with AVC before HEVC
        var hlsFmp4 = playInfo.Streams
            .Where(s => s.Protocol.Equals("http_hls", StringComparison.OrdinalIgnoreCase)
                     && s.Format.Equals("fmp4", StringComparison.OrdinalIgnoreCase))
            .OrderBy(s => s.Codec.Equals("avc", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ToList();

        if (hlsFmp4.Count == 0)
        {
            StatusMessage = "当前直播间暂未下发 HLS-fMP4 流，建议点击下方「浏览器打开」观看。";
            return;
        }

        // Pre-whitelist every live CDN host in LocalMediaServer
        foreach (var st in hlsFmp4)
        {
            _ = _mediaServer.BuildProxyUrl(st.Url, isLive: true);
        }

        var settings = _settingsProvider();
        var payload = new
        {
            type = "loadLive",
            payload = new
            {
                title = $"{Detail.Title} - {Detail.AnchorName}",
                coverUrl = string.IsNullOrEmpty(Detail.CoverUrl) ? null : _mediaServer.BuildProxyUrl(Detail.CoverUrl, isLive: true),
                currentQuality = _currentQuality,
                qualities = playInfo.AvailableQualities.Select(q => new
                {
                    id = q.QualityId,
                    label = q.Label,
                    available = q.IsAvailable
                }).ToArray(),
                liveStreams = hlsFmp4.Select(s => new
                {
                    codec = s.Codec,
                    rawUrl = s.Url
                }).ToArray(),
                settings = BuildLiveSettingsPayload(settings)
            }
        };

        LiveLoadRequested?.Invoke(payload);
    }

    private static object BuildLiveSettingsPayload(AppSettings settings) => new
    {
        volume = Math.Round(Math.Clamp(settings.DefaultVolume, 0.0, 1.0), 2),
        muted = settings.DefaultMuted,
        playbackRate = 1.0,
        danmakuEnabled = settings.DanmakuEnabled,
        danmakuOpacity = Math.Clamp(settings.DanmakuOpacity, 0.2, 1.0),
        danmakuScale = Math.Clamp(settings.DanmakuScale, 0.7, 1.4),
        danmakuSpeed = Math.Round(Math.Clamp(settings.DanmakuSpeed, 0.5, 2.0), 1),
        danmakuArea = Math.Clamp(settings.DanmakuAreaRatio, 0.2, 1.0),
        danmakuStroke = string.IsNullOrWhiteSpace(settings.DanmakuStroke) ? "heavy" : settings.DanmakuStroke
    };

    public void PushCurrentSettingsToPlayer()
    {
        PlayerSettingsPushed?.Invoke(new
        {
            type = "updateSettings",
            settings = BuildLiveSettingsPayload(_settingsProvider())
        });
    }

    private async Task ConnectLiveDanmakuAsync(long realRoomId, bool includeHistory, CancellationToken ct)
    {
        ChatConnectionState = "connecting";

        if (includeHistory)
        {
            var history = await _api.GetLiveDanmuHistoryAsync(realRoomId, ct);
            if (!ct.IsCancellationRequested && history.Count > 0)
            {
                Application.Current?.Dispatcher.InvokeAsync(() =>
                {
                    if (Detail?.RoomId != realRoomId) return;
                    foreach (var h in history.TakeLast(20))
                    {
                        ChatMessages.Add(h);
                    }
                    ChatAppended?.Invoke();
                });
            }
        }

        var hostInfo = await _api.GetLiveDanmuInfoAsync(realRoomId, ct);
        if (hostInfo is null || ct.IsCancellationRequested)
        {
            if (!ct.IsCancellationRequested) ChatConnectionState = "disconnected";
            return;
        }

        // Match the exact cookie identity used to obtain the danmaku auth token
        var uid = long.TryParse(_api.GetCookieValue("DedeUserID"), out var cookieUid) && cookieUid > 0
            ? cookieUid
            : (_userProvider()?.Mid ?? 0);
        var buvid = _api.GetCookieValue("buvid3") ?? string.Empty;

        await _danmakuClient.ConnectAsync(
            realRoomId,
            uid,
            buvid,
            hostInfo,
            refreshCt => _api.GetLiveDanmuInfoAsync(realRoomId, refreshCt));
    }

    private void OnChatConnectionStateChangedFromClient(string state)
    {
        Application.Current?.Dispatcher.InvokeAsync(() => ChatConnectionState = state);
    }

    private void OnLiveChatMessageReceived(LiveChatMessage msg)
    {
        Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            // Deduplicate WebSocket echo of our own just-sent chat message
            if (!msg.IsSystem && !msg.IsSuperChat && _recentSelfSent.Count > 0)
            {
                var now = DateTimeOffset.UtcNow;
                _recentSelfSent.RemoveAll(x => (now - x.SentAt).TotalSeconds > 6);
                var idx = _recentSelfSent.FindIndex(x => string.Equals(x.Text, msg.Content, StringComparison.Ordinal));
                if (idx >= 0)
                {
                    _recentSelfSent.RemoveAt(idx);
                    return;
                }
            }

            AppendChatItemOnUiThread(msg);

            if (!msg.IsSystem)
            {
                LiveDanmakuPushed?.Invoke(msg.Content, msg.ColorHex, false);
            }
        });
    }

    private void AppendChatItemOnUiThread(LiveChatMessage msg)
    {
        ChatMessages.Add(msg);
        while (ChatMessages.Count > 240)
        {
            ChatMessages.RemoveAt(0);
        }
        ChatAppended?.Invoke();
    }

    private void OnWatchedTextUpdated(string watched)
    {
        Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            WatchedText = watched;
            OnPropertyChanged(nameof(MetaSummary));
        });
    }

    public async Task SwitchQualityAsync(int qualityId)
    {
        if (Detail is null) return;
        _currentQuality = qualityId;
        try
        {
            await LoadLiveStreamAsync(Detail.RoomId, qualityId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _notify($"切换直播画质失败：{ex.Message}");
        }
    }

    [RelayCommand]
    public async Task ReloadStreamAsync()
    {
        if (Detail is null) return;
        StatusMessage = string.Empty;
        await LoadLiveStreamAsync(Detail.RoomId, _currentQuality, CancellationToken.None);
        _notify("已重新拉取直播流");
    }

    [RelayCommand]
    public async Task ReconnectChatAsync()
    {
        if (Detail is null) return;
        try
        {
            await ConnectLiveDanmakuAsync(Detail.RoomId, includeHistory: false, CancellationToken.None);
        }
        catch (Exception ex)
        {
            ChatConnectionState = "disconnected";
            _notify($"重连弹幕服务器失败：{ex.Message}");
        }
    }

    [RelayCommand]
    public async Task SendChatAsync()
    {
        if (string.IsNullOrWhiteSpace(ChatInput)) return;
        var (ok, _) = await SendChatFromPlayerAsync(ChatInput);
        if (ok) ChatInput = string.Empty;
    }

    public async Task<(bool Ok, string Message)> SendChatFromPlayerAsync(string rawText)
    {
        if (Detail is null || IsSendingChat) return (false, "当前直播间尚未就绪");
        var text = (rawText ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(text)) return (false, "弹幕内容不能为空");
        IsSendingChat = true;
        try
        {
            var (ok, msg) = await _api.SendLiveDanmakuAsync(Detail.RoomId, text);
            if (ok)
            {
                var selfName = _userProvider()?.UserName;
                if (string.IsNullOrWhiteSpace(selfName)) selfName = "我";

                _recentSelfSent.Add((text, DateTimeOffset.UtcNow));
                AppendChatItemOnUiThread(new LiveChatMessage
                {
                    UserName = selfName,
                    Content = text,
                    ColorHex = "#FFFFFF",
                    IsSelf = true
                });
                LiveDanmakuPushed?.Invoke(text, "#FFFFFF", true);
                return (true, "弹幕已发送");
            }
            else
            {
                _notify(msg);
                return (false, msg);
            }
        }
        catch (Exception ex)
        {
            _notify($"发送弹幕失败：{ex.Message}");
            return (false, $"发送失败：{ex.Message}");
        }
        finally
        {
            IsSendingChat = false;
        }
    }

    [RelayCommand]
    public async Task ToggleFollowAnchorAsync()
    {
        if (Detail is null || Detail.Uid <= 0) return;
        var next = !IsFollowingAnchor;
        var (ok, msg) = await _api.ModifyFollowAsync(Detail.Uid, next);
        if (ok) IsFollowingAnchor = next;
        _notify(msg);
    }

    [RelayCommand]
    public void ToggleChatPanel() => IsChatPanelOpen = !IsChatPanelOpen;

    [RelayCommand]
    public void ToggleSharePanel() => IsSharePanelOpen = !IsSharePanelOpen;

    [RelayCommand]
    public void CloseSharePanel() => IsSharePanelOpen = false;

    [RelayCommand]
    public void CopyRoomLink()
    {
        if (Detail is null) return;
        Clipboard.SetText($"https://live.bilibili.com/{Detail.RoomId}");
        IsSharePanelOpen = false;
        _notify($"已复制直播间链接：{Detail.RoomId}");
    }

    [RelayCommand]
    public void CopyShareSummary()
    {
        if (Detail is null) return;
        Clipboard.SetText($"【{Detail.AnchorName} 的直播间】{Detail.Title} https://live.bilibili.com/{Detail.RoomId}");
        IsSharePanelOpen = false;
        _notify("已复制直播间标题与分享链接");
    }

    [RelayCommand]
    public void CopyRoomId()
    {
        if (Detail is null) return;
        Clipboard.SetText(Detail.RoomId.ToString());
        IsSharePanelOpen = false;
        _notify($"已复制房间号：{Detail.RoomId}");
    }

    [RelayCommand]
    public void OpenInBrowser()
    {
        if (Detail is null) return;
        IsSharePanelOpen = false;
        ExternalAuthService.OpenInExternalBrowser($"https://live.bilibili.com/{Detail.RoomId}");
    }

    public void OnPlayerSettingsChanged(JsonElement root)
    {
        var settings = _settingsProvider();
        bool changed = false;
        if (root.TryGetProperty("volume", out var v) && v.ValueKind == JsonValueKind.Number) { settings.DefaultVolume = Math.Round(Math.Clamp(v.GetDouble(), 0.0, 1.0), 2); changed = true; }
        if (root.TryGetProperty("muted", out var mu) && mu.ValueKind is JsonValueKind.True or JsonValueKind.False) { settings.DefaultMuted = mu.GetBoolean(); changed = true; }
        if (root.TryGetProperty("danmakuEnabled", out var de) && de.ValueKind is JsonValueKind.True or JsonValueKind.False) { settings.DanmakuEnabled = de.GetBoolean(); changed = true; }
        if (root.TryGetProperty("danmakuOpacity", out var dop) && dop.ValueKind == JsonValueKind.Number) { settings.DanmakuOpacity = Math.Clamp(dop.GetDouble(), 0.2, 1.0); changed = true; }
        if (root.TryGetProperty("danmakuScale", out var ds) && ds.ValueKind == JsonValueKind.Number) { settings.DanmakuScale = Math.Clamp(ds.GetDouble(), 0.7, 1.4); changed = true; }
        if (root.TryGetProperty("danmakuSpeed", out var dspd) && dspd.ValueKind == JsonValueKind.Number) { settings.DanmakuSpeed = Math.Round(Math.Clamp(dspd.GetDouble(), 0.5, 2.0), 1); changed = true; }
        if (root.TryGetProperty("danmakuArea", out var da) && da.ValueKind == JsonValueKind.Number) { settings.DanmakuAreaRatio = Math.Clamp(da.GetDouble(), 0.2, 1.0); changed = true; }
        if (root.TryGetProperty("danmakuStroke", out var dst) && dst.ValueKind == JsonValueKind.String) { settings.DanmakuStroke = dst.GetString() ?? "heavy"; changed = true; }
        if (changed)
        {
            _saveSettings(settings);
            PlaybackSettingsChanged?.Invoke();
        }
    }

    public void TogglePlayPause() => TogglePlayRequested?.Invoke();

    public void Stop()
    {
        _streamRequest++;
        IsLoading = false;
        _loadCts?.Cancel();
        IsPlaying = false;
        ChatConnectionState = "disconnected";
        _ = _danmakuClient.DisconnectAsync();
        StopRequested?.Invoke();
    }

    public void Dispose()
    {
        _loadCts?.Cancel();
        _danmakuClient.Dispose();
    }
}
