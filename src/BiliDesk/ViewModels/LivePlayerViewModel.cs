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

    private CancellationTokenSource? _loadCts;
    private int _currentQuality = 10000;

    [ObservableProperty] private LiveRoomDetail? _detail;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private bool _isChatPanelOpen = true;
    [ObservableProperty] private bool _isFollowingAnchor;
    [ObservableProperty] private string _watchedText = string.Empty;
    [ObservableProperty] private string _chatInput = string.Empty;
    [ObservableProperty] private bool _isSendingChat;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public ObservableCollection<LiveChatMessage> ChatMessages { get; } = [];

    public event Action<object>? LiveLoadRequested;
    public event Action<string, string, bool>? LiveDanmakuPushed;
    public event Action? ChatAppended;
    public event Action? TogglePlayRequested;
    public event Action? StopRequested;

    public string MetaSummary => Detail is null
        ? string.Empty
        : $"{Detail.StatusText} · {Detail.AreaBadge} · 房间号 {Detail.RoomId}"
          + (string.IsNullOrEmpty(WatchedText) ? string.Empty : $" · {WatchedText}");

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
    }

    public async Task LoadRoomAsync(long roomId)
    {
        _loadCts?.Cancel();
        _loadCts = new CancellationTokenSource();
        var ct = _loadCts.Token;

        await _danmakuClient.DisconnectAsync();
        ChatMessages.Clear();
        StatusMessage = string.Empty;
        WatchedText = string.Empty;
        IsLoading = true;

        try
        {
            var detail = await _api.GetLiveRoomDetailAsync(roomId, ct);
            if (detail is null)
            {
                StatusMessage = $"未找到直播间 {roomId}。";
                return;
            }

            Detail = detail;
            IsFollowingAnchor = detail.IsFollowing;
            WatchedText = detail.OnlineCount > 0 ? $"{VideoCard.FormatCount(detail.OnlineCount)} 人气" : string.Empty;
            OnPropertyChanged(nameof(MetaSummary));

            if (!detail.IsLive)
            {
                StatusMessage = $"主播「{detail.AnchorName}」当前{detail.StatusText}（房间号 {detail.RoomId}）。";
                StopRequested?.Invoke();
                return;
            }

            var playTask = LoadLiveStreamAsync(detail.RoomId, _currentQuality, ct);
            var dmTask = ConnectLiveDanmakuAsync(detail.RoomId, ct);
            await Task.WhenAll(playTask, dmTask);
        }
        catch (OperationCanceledException)
        {
            // Superseded
        }
        catch (Exception ex)
        {
            StatusMessage = $"进入直播间失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadLiveStreamAsync(long realRoomId, int quality, CancellationToken ct)
    {
        if (Detail is null) return;

        var playInfo = await _api.GetLivePlayInfoAsync(realRoomId, quality, ct);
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
            StatusMessage = "当前直播间暂未下发 HLS-fMP4 流，建议点击右侧「浏览器打开」观看。";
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
                settings = new
                {
                    volume = settings.DefaultVolume,
                    playbackRate = 1.0,
                    danmakuEnabled = settings.DanmakuEnabled,
                    danmakuOpacity = settings.DanmakuOpacity,
                    danmakuScale = settings.DanmakuScale,
                    danmakuArea = settings.DanmakuAreaRatio
                }
            }
        };

        LiveLoadRequested?.Invoke(payload);
    }

    private async Task ConnectLiveDanmakuAsync(long realRoomId, CancellationToken ct)
    {
        var hostInfo = await _api.GetLiveDanmuInfoAsync(realRoomId, ct);
        if (hostInfo is null || ct.IsCancellationRequested) return;

        var uid = _userProvider()?.Mid ?? 0;
        var buvid = _api.GetCookieValue("buvid3") ?? string.Empty;
        await _danmakuClient.ConnectAsync(realRoomId, uid, buvid, hostInfo);
    }

    private void OnLiveChatMessageReceived(LiveChatMessage msg)
    {
        Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            ChatMessages.Add(msg);
            while (ChatMessages.Count > 240)
            {
                ChatMessages.RemoveAt(0);
            }
            ChatAppended?.Invoke();

            if (!msg.IsSystem)
            {
                LiveDanmakuPushed?.Invoke(msg.Content, msg.ColorHex, false);
            }
        });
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
    public async Task SendChatAsync()
    {
        if (Detail is null || string.IsNullOrWhiteSpace(ChatInput) || IsSendingChat) return;
        IsSendingChat = true;
        try
        {
            var text = ChatInput.Trim();
            var (ok, msg) = await _api.SendLiveDanmakuAsync(Detail.RoomId, text);
            if (ok)
            {
                ChatInput = string.Empty;
                LiveDanmakuPushed?.Invoke(text, "#FFFFFF", true);
            }
            else
            {
                _notify(msg);
            }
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
    public void CopyRoomLink()
    {
        if (Detail is null) return;
        Clipboard.SetText($"https://live.bilibili.com/{Detail.RoomId}");
        _notify($"已复制直播间链接：{Detail.RoomId}");
    }

    [RelayCommand]
    public void OpenInBrowser()
    {
        if (Detail is null) return;
        ExternalAuthService.OpenInExternalBrowser($"https://live.bilibili.com/{Detail.RoomId}");
    }

    public void OnPlayerSettingsChanged(JsonElement root)
    {
        var settings = _settingsProvider();
        bool changed = false;
        if (root.TryGetProperty("volume", out var v) && v.ValueKind == JsonValueKind.Number) { settings.DefaultVolume = v.GetDouble(); changed = true; }
        if (root.TryGetProperty("danmakuEnabled", out var de) && de.ValueKind is JsonValueKind.True or JsonValueKind.False) { settings.DanmakuEnabled = de.GetBoolean(); changed = true; }
        if (root.TryGetProperty("danmakuOpacity", out var dop) && dop.ValueKind == JsonValueKind.Number) { settings.DanmakuOpacity = dop.GetDouble(); changed = true; }
        if (root.TryGetProperty("danmakuScale", out var ds) && ds.ValueKind == JsonValueKind.Number) { settings.DanmakuScale = ds.GetDouble(); changed = true; }
        if (root.TryGetProperty("danmakuArea", out var da) && da.ValueKind == JsonValueKind.Number) { settings.DanmakuAreaRatio = da.GetDouble(); changed = true; }
        if (changed) _saveSettings(settings);
    }

    public void TogglePlayPause() => TogglePlayRequested?.Invoke();

    public void Stop()
    {
        _loadCts?.Cancel();
        IsPlaying = false;
        _ = _danmakuClient.DisconnectAsync();
        StopRequested?.Invoke();
    }

    public void Dispose()
    {
        _loadCts?.Cancel();
        _danmakuClient.Dispose();
    }
}
