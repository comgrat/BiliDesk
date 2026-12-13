using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows;
using BiliDesk.Models;
using BiliDesk.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliDesk.ViewModels;

public partial class SelectableFolderItem : ObservableObject
{
    public long Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public int MediaCount { get; init; }
    public bool OriginallySelected { get; init; }

    [ObservableProperty] private bool _isSelected;
    public string DisplayTitle => $"{Title} ({MediaCount})";
}

public partial class PlayerViewModel : ObservableObject
{
    private readonly BiliApiService _api;
    private readonly LocalMediaServer _mediaServer;
    private readonly Func<AppSettings> _settingsProvider;
    private readonly Action<AppSettings> _saveSettings;
    private readonly Func<UserNavInfo?> _userProvider;
    private readonly Action<string> _notify;

    private CancellationTokenSource? _loadCts;
    private DateTimeOffset _lastStreamRefreshAt = DateTimeOffset.MinValue;
    private int _commentPage = 1;
    private bool _isLoadingComments;
    private int _threadPage = 1;

    [ObservableProperty] private VideoDetail? _detail;
    [ObservableProperty] private VideoPageItem? _currentPage;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private bool _isSidePanelOpen = true;
    [ObservableProperty] private string _activeSideTab = "related"; // parts | related | danmaku
    [ObservableProperty] private bool _isLiked;
    [ObservableProperty] private bool _isCoined;
    [ObservableProperty] private bool _isFavorited;
    [ObservableProperty] private bool _isFollowingOwner;
    [ObservableProperty] private bool _isDescriptionExpanded;
    [ObservableProperty] private bool _isFavoritePickerOpen;
    [ObservableProperty] private bool _isSharePanelOpen;
    [ObservableProperty] private string _danmakuInput = string.Empty;
    [ObservableProperty] private bool _isSendingDanmaku;
    [ObservableProperty] private string _commentInput = string.Empty;
    [ObservableProperty] private bool _isSendingComment;
    [ObservableProperty] private CommentItem? _replyTargetComment;
    [ObservableProperty] private int _commentSortMode = 3; // 3=Hot, 2=Latest
    [ObservableProperty] private bool _hasMoreComments = true;

    [ObservableProperty] private bool _isCommentThreadOpen;
    [ObservableProperty] private CommentItem? _activeThreadRoot;
    [ObservableProperty] private CommentItem? _threadReplyTarget;
    [ObservableProperty] private bool _isLoadingThread;
    [ObservableProperty] private bool _hasMoreThreadReplies;
    [ObservableProperty] private string _threadCommentInput = string.Empty;
    [ObservableProperty] private bool _isSendingThreadComment;

    [ObservableProperty] private string _statusMessage = string.Empty;

    public Func<double>? CurrentTimeProvider { get; set; }

    public ObservableCollection<VideoPageItem> Pages { get; } = [];
    public ObservableCollection<CommentItem> Comments { get; } = [];
    public ObservableCollection<CommentItem> ThreadReplies { get; } = [];
    public ObservableCollection<DanmakuItem> DanmakuList { get; } = [];
    public ObservableCollection<VideoCard> RelatedVideos { get; } = [];
    public ObservableCollection<SelectableFolderItem> FavoritePickerFolders { get; } = [];

    public bool HasReplyTarget => ReplyTargetComment is not null;
    public string ReplyTargetBanner => ReplyTargetComment is null ? string.Empty : $"正在回复 @{ReplyTargetComment.AuthorName}";
    public string CommentPlaceholder => ReplyTargetComment is null ? "发一条友善的评论（回车发布）..." : $"回复 @{ReplyTargetComment.AuthorName}...";
    public bool HasSpecificThreadTarget => ThreadReplyTarget is not null;
    public string ThreadTargetBanner => ThreadReplyTarget is not null
        ? $"回复 @{ThreadReplyTarget.AuthorName}"
        : (ActiveThreadRoot is not null ? $"回复楼主 @{ActiveThreadRoot.AuthorName}" : "回复这条评论");
    public string ThreadPlaceholder => ThreadReplyTarget is not null
        ? $"回复 @{ThreadReplyTarget.AuthorName}..."
        : $"回复 @{ActiveThreadRoot?.AuthorName ?? "楼主"}...";

    public event Action<object>? PlayerLoadRequested;
    public event Action<object>? DanmakuUpdated;
    public event Action<string, string>? LocalDanmakuAppended;
    public event Action<double>? SeekRequested;
    public event Action? FocusCommentBoxRequested;
    public event Action? FocusThreadBoxRequested;
    public event Action? TogglePlayRequested;
    public event Action? StopRequested;
    public event Action? BangumiFollowChanged;

    partial void OnReplyTargetCommentChanged(CommentItem? value)
    {
        OnPropertyChanged(nameof(HasReplyTarget));
        OnPropertyChanged(nameof(ReplyTargetBanner));
        OnPropertyChanged(nameof(CommentPlaceholder));
    }

    partial void OnThreadReplyTargetChanged(CommentItem? value)
    {
        OnPropertyChanged(nameof(HasSpecificThreadTarget));
        OnPropertyChanged(nameof(ThreadTargetBanner));
        OnPropertyChanged(nameof(ThreadPlaceholder));
    }

    partial void OnActiveThreadRootChanged(CommentItem? value)
    {
        OnPropertyChanged(nameof(ThreadTargetBanner));
        OnPropertyChanged(nameof(ThreadPlaceholder));
    }

    partial void OnCurrentPageChanged(VideoPageItem? value)
    {
        foreach (var p in Pages)
        {
            p.IsCurrent = ReferenceEquals(p, value) || (value is not null && p.Cid == value.Cid && p.EpId == value.EpId);
        }
    }

    partial void OnIsLikedChanged(bool value)
    {
        OnPropertyChanged(nameof(IsTripled));
        OnPropertyChanged(nameof(TripleLabel));
        OnPropertyChanged(nameof(LikeToolTip));
    }

    partial void OnIsCoinedChanged(bool value)
    {
        OnPropertyChanged(nameof(IsTripled));
        OnPropertyChanged(nameof(TripleLabel));
        OnPropertyChanged(nameof(CoinToolTip));
    }

    partial void OnIsFavoritedChanged(bool value)
    {
        OnPropertyChanged(nameof(IsTripled));
        OnPropertyChanged(nameof(TripleLabel));
        OnPropertyChanged(nameof(FavoriteToolTip));
    }

    public bool HasMultiplePages => Pages.Count > 1;
    public bool IsBangumi => Detail?.IsBangumi == true;
    public bool IsTripled => IsLiked && IsCoined && IsFavorited;
    public string TripleLabel => IsTripled ? "已三连" : "一键三连";
    public string LikeToolTip => IsLiked ? "已点赞（再次点击取消）" : "点赞";
    public string CoinToolTip => IsCoined ? "已投币" : "投 2 枚硬币并点赞";
    public string FavoriteToolTip => IsFavorited ? "已收藏（点击管理收藏夹）" : "选择收藏夹";
    public string FollowActionLabel => IsBangumi ? "追番" : "关注";
    public string FollowedActionLabel => IsBangumi ? "已追番" : "已关注";
    public string LikeCountText => Detail is null ? "点赞" : VideoCard.FormatCount(Detail.LikeCount);
    public string CoinCountText => Detail is null ? "投币" : VideoCard.FormatCount(Detail.CoinCount);
    public string FavoriteCountText => Detail is null ? "收藏" : VideoCard.FormatCount(Detail.FavoriteCount);
    public string ShareCountText => Detail is { ShareCount: > 0 } ? VideoCard.FormatCount(Detail.ShareCount) : "分享";
    public string CommentTabLabel => Detail is { ReplyCount: > 0 } ? $"评论 {VideoCard.FormatCount(Detail.ReplyCount)}" : "评论";
    public string DanmakuCountBadge => DanmakuList.Count > 0 ? $"已装填 {DanmakuList.Count} 条弹幕" : "实时弹幕";
    public string DescriptionToggleLabel => IsDescriptionExpanded ? "收起简介" : "展开全部";
    public string PagesCountLabel => Pages.Count > 1 ? $"选集 ({Pages.Count})" : "选集";
    public string SidePanelToggleLabel => IsSidePanelOpen ? "收起侧栏" : "展开侧栏";

    partial void OnIsDescriptionExpandedChanged(bool value) => OnPropertyChanged(nameof(DescriptionToggleLabel));
    partial void OnIsSidePanelOpenChanged(bool value) => OnPropertyChanged(nameof(SidePanelToggleLabel));
    public string MetaSummary
    {
        get
        {
            if (Detail is null) return string.Empty;
            if (Detail.IsBangumi)
            {
                var parts = new List<string>
                {
                    $"{VideoCard.FormatCount(Detail.ViewCount)} 播放",
                    $"{VideoCard.FormatCount(Detail.DanmakuCount)} 弹幕"
                };
                if (!string.IsNullOrWhiteSpace(Detail.RatingScore)) parts.Add(Detail.RatingScore);
                if (!string.IsNullOrWhiteSpace(Detail.TypeName)) parts.Add(Detail.TypeName);
                parts.Add($"ss{Detail.SeasonId}");
                return string.Join(" · ", parts);
            }
            return $"{VideoCard.FormatCount(Detail.ViewCount)} 播放 · {VideoCard.FormatCount(Detail.DanmakuCount)} 弹幕 · {VideoCard.FormatTimestamp(Detail.PubDate)} · {Detail.Bvid}";
        }
    }

    public PlayerViewModel(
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
    }

    public async Task LoadVideoAsync(string bvidOrAid, long? preferredCid = null)
    {
        _loadCts?.Cancel();
        _loadCts = new CancellationTokenSource();
        var ct = _loadCts.Token;

        IsLoading = true;
        StatusMessage = string.Empty;
        IsLiked = false;
        IsCoined = false;
        IsFavorited = false;
        IsFollowingOwner = false;
        IsDescriptionExpanded = false;
        IsFavoritePickerOpen = false;
        IsSharePanelOpen = false;
        ReplyTargetComment = null;
        IsCommentThreadOpen = false;
        ActiveThreadRoot = null;
        ThreadReplyTarget = null;
        ThreadReplies.Clear();
        _commentPage = 1;
        HasMoreComments = true;

        try
        {
            var detail = await _api.GetVideoDetailAsync(bvidOrAid, ct);
            if (detail is null)
            {
                StatusMessage = "未找到该视频或视频已被删除。";
                return;
            }

            Detail = detail;
            RaiseStatPropertiesChanged();

            Pages.Clear();
            foreach (var p in detail.Pages) Pages.Add(p);
            OnPropertyChanged(nameof(HasMultiplePages));
            OnPropertyChanged(nameof(PagesCountLabel));

            var targetPage = preferredCid.HasValue
                ? Pages.FirstOrDefault(p => p.Cid == preferredCid.Value) ?? Pages.FirstOrDefault()
                : Pages.FirstOrDefault();

            CurrentPage = targetPage ?? new VideoPageItem
            {
                Cid = detail.Cid,
                Page = 1,
                PartTitle = detail.Title,
                DurationSeconds = detail.DurationSeconds
            };

            if (HasMultiplePages && ActiveSideTab == "related")
            {
                ActiveSideTab = "parts";
            }
            else if (!HasMultiplePages && ActiveSideTab == "parts")
            {
                ActiveSideTab = "related";
            }

            var playTask = LoadStreamForCurrentPageAsync(_settingsProvider().PreferredQuality, startTime: 0, ct);
            var relationTask = LoadRelationStatusAsync(detail, ct);
            var commentsTask = LoadCommentsAsync(detail.Aid, reset: true, ct);
            var relatedTask = LoadRelatedAsync(detail.Bvid, ct);

            await Task.WhenAll(playTask, relationTask, commentsTask, relatedTask);
        }
        catch (OperationCanceledException)
        {
            // Superseded
        }
        catch (Exception ex)
        {
            StatusMessage = $"视频加载失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void RaiseStatPropertiesChanged()
    {
        OnPropertyChanged(nameof(IsBangumi));
        OnPropertyChanged(nameof(FollowActionLabel));
        OnPropertyChanged(nameof(FollowedActionLabel));
        OnPropertyChanged(nameof(MetaSummary));
        OnPropertyChanged(nameof(LikeCountText));
        OnPropertyChanged(nameof(CoinCountText));
        OnPropertyChanged(nameof(FavoriteCountText));
        OnPropertyChanged(nameof(ShareCountText));
        OnPropertyChanged(nameof(CommentTabLabel));
        OnPropertyChanged(nameof(DanmakuCountBadge));
        OnPropertyChanged(nameof(PagesCountLabel));
    }

    public async Task LoadBangumiAsync(long? seasonId, long? preferredEpId = null)
    {
        _loadCts?.Cancel();
        _loadCts = new CancellationTokenSource();
        var ct = _loadCts.Token;

        IsLoading = true;
        StatusMessage = string.Empty;
        IsLiked = false;
        IsCoined = false;
        IsFavorited = false;
        IsFollowingOwner = false;
        IsDescriptionExpanded = false;
        IsFavoritePickerOpen = false;
        IsSharePanelOpen = false;
        ReplyTargetComment = null;
        IsCommentThreadOpen = false;
        ActiveThreadRoot = null;
        ThreadReplyTarget = null;
        ThreadReplies.Clear();
        _commentPage = 1;
        HasMoreComments = true;

        try
        {
            var season = await _api.GetBangumiSeasonDetailAsync(seasonId, preferredEpId, ct);
            if (season is null || season.Episodes.Count == 0)
            {
                StatusMessage = "未找到该番剧或暂无可播放剧集（可能受地区或版权限制）。";
                return;
            }

            var pageItems = season.Episodes.Select((ep, idx) => new VideoPageItem
            {
                Cid = ep.Cid,
                Page = idx + 1,
                PartTitle = ep.LongTitle,
                DurationSeconds = ep.DurationSeconds,
                EpId = ep.EpId,
                Aid = ep.Aid,
                Bvid = ep.Bvid,
                Badge = ep.Badge,
                CustomDisplayTitle = ep.DisplayTitle
            }).ToList();

            VideoPageItem targetPage;
            if (preferredEpId is > 0)
            {
                targetPage = pageItems.FirstOrDefault(p => p.EpId == preferredEpId.Value) ?? pageItems[0];
            }
            else if (season.LastWatchedEpId > 0)
            {
                targetPage = pageItems.FirstOrDefault(p => p.EpId == season.LastWatchedEpId) ?? pageItems[0];
            }
            else
            {
                targetPage = pageItems[0];
            }

            var detail = new VideoDetail
            {
                IsBangumi = true,
                SeasonId = season.SeasonId,
                RatingScore = season.RatingScore,
                Aid = targetPage.Aid,
                Bvid = targetPage.Bvid,
                Cid = targetPage.Cid,
                Title = season.Title,
                Description = season.Evaluate,
                CoverUrl = season.CoverUrl,
                TypeName = season.SeasonTypeName,
                DurationSeconds = targetPage.DurationSeconds,
                OwnerMid = 0,
                OwnerName = string.IsNullOrWhiteSpace(season.FollowText)
                    ? season.SeasonTypeName
                    : $"{season.SeasonTypeName} · {season.FollowText}",
                OwnerFace = season.CoverUrl,
                ViewCount = season.ViewCount,
                DanmakuCount = season.DanmakuCount,
                ReplyCount = season.ReplyCount,
                FavoriteCount = season.FavoriteCount,
                CoinCount = season.CoinCount,
                LikeCount = season.LikeCount,
                ShareCount = season.ShareCount,
                Pages = pageItems
            };

            Detail = detail;
            IsFollowingOwner = season.IsFollowed;
            RaiseStatPropertiesChanged();

            Pages.Clear();
            foreach (var p in pageItems) Pages.Add(p);
            OnPropertyChanged(nameof(HasMultiplePages));
            OnPropertyChanged(nameof(PagesCountLabel));

            CurrentPage = targetPage;
            ActiveSideTab = Pages.Count > 1 ? "parts" : "related";

            double resumeSec = 0;
            if (preferredEpId is not > 0
                && targetPage.EpId == season.LastWatchedEpId
                && season.LastWatchedSeconds > 5
                && (targetPage.DurationSeconds <= 0 || season.LastWatchedSeconds < targetPage.DurationSeconds - 15))
            {
                resumeSec = season.LastWatchedSeconds;
            }

            var tasks = new List<Task>
            {
                LoadStreamForCurrentPageAsync(_settingsProvider().PreferredQuality, startTime: resumeSec, ct)
            };
            if (targetPage.Aid > 0)
            {
                tasks.Add(LoadCommentsAsync(targetPage.Aid, reset: true, ct));
            }
            if (!string.IsNullOrWhiteSpace(targetPage.Bvid))
            {
                tasks.Add(LoadRelatedAsync(targetPage.Bvid, ct));
                if (targetPage.Aid > 0)
                {
                    tasks.Add(LoadRelationStatusAsync(detail, ct, preserveFollow: true));
                }
            }

            await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException)
        {
            // Superseded
        }
        catch (Exception ex)
        {
            StatusMessage = $"番剧加载失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadRelationStatusAsync(VideoDetail detail, CancellationToken ct, bool preserveFollow = false)
    {
        try
        {
            var rel = await _api.GetVideoRelationStatusAsync(detail.Aid, detail.Bvid, preserveFollow ? 0 : detail.OwnerMid, ct);
            if (ct.IsCancellationRequested) return;
            IsLiked = rel.IsLiked;
            IsCoined = rel.CoinsGiven > 0;
            IsFavorited = rel.IsFavorited;
            if (!preserveFollow)
            {
                IsFollowingOwner = rel.IsFollowingOwner;
            }
        }
        catch
        {
            // Non-fatal
        }
    }

    public async Task RefreshRelationStatusAsync()
    {
        if (Detail is null || Detail.Aid <= 0 || string.IsNullOrWhiteSpace(Detail.Bvid)) return;
        await LoadRelationStatusAsync(Detail, CancellationToken.None, preserveFollow: Detail.IsBangumi);
    }

    public async Task RefreshStreamAtAsync(double currentTime)
    {
        if (Detail is null || CurrentPage is null) return;
        var now = DateTimeOffset.UtcNow;
        if ((now - _lastStreamRefreshAt).TotalSeconds < 15) return;
        _lastStreamRefreshAt = now;

        try
        {
            await LoadStreamForCurrentPageAsync(_settingsProvider().PreferredQuality, currentTime, CancellationToken.None, reloadDanmaku: false);
        }
        catch (Exception ex)
        {
            _notify($"自动刷新播放流失败：{ex.Message}");
        }
    }

    public async Task SwitchQualityAsync(int qualityId, double currentTime)
    {
        if (Detail is null || CurrentPage is null) return;
        var settings = _settingsProvider();
        settings.PreferredQuality = qualityId;
        _saveSettings(settings);

        try
        {
            await LoadStreamForCurrentPageAsync(qualityId, currentTime, CancellationToken.None, reloadDanmaku: false);
        }
        catch (Exception ex)
        {
            _notify($"切换清晰度失败：{ex.Message}");
        }
    }

    [RelayCommand]
    public async Task SelectPageAsync(VideoPageItem? page)
    {
        if (page is null || Detail is null || (page.Cid == CurrentPage?.Cid && page.EpId == CurrentPage?.EpId)) return;
        CurrentPage = page;

        if (Detail.IsBangumi)
        {
            Detail.Aid = page.Aid;
            Detail.Bvid = page.Bvid;
            Detail.Cid = page.Cid;
            Detail.DurationSeconds = page.DurationSeconds;
            ReplyTargetComment = null;
            IsCommentThreadOpen = false;
            ActiveThreadRoot = null;
            ThreadReplyTarget = null;
            ThreadReplies.Clear();
            _commentPage = 1;
            HasMoreComments = true;

            var tasks = new List<Task>
            {
                LoadStreamForCurrentPageAsync(_settingsProvider().PreferredQuality, startTime: 0, CancellationToken.None)
            };
            if (page.Aid > 0)
            {
                tasks.Add(LoadCommentsAsync(page.Aid, reset: true, CancellationToken.None));
                if (!string.IsNullOrWhiteSpace(page.Bvid))
                {
                    IsLiked = false;
                    IsCoined = false;
                    IsFavorited = false;
                    tasks.Add(LoadRelationStatusAsync(Detail, CancellationToken.None, preserveFollow: true));
                }
            }
            await Task.WhenAll(tasks);
            return;
        }

        await LoadStreamForCurrentPageAsync(_settingsProvider().PreferredQuality, startTime: 0, CancellationToken.None);
    }

    public async Task PlayNextPageIfAvailableAsync()
    {
        if (CurrentPage is null || Pages.Count <= 1) return;
        var idx = Pages.IndexOf(CurrentPage);
        if (idx >= 0 && idx + 1 < Pages.Count)
        {
            await SelectPageAsync(Pages[idx + 1]);
        }
    }

    private async Task LoadStreamForCurrentPageAsync(
        int preferredQuality,
        double startTime,
        CancellationToken ct,
        bool reloadDanmaku = true)
    {
        if (Detail is null || CurrentPage is null) return;

        PlayUrlInfo? playInfo = Detail.IsBangumi && CurrentPage.EpId > 0
            ? await _api.GetBangumiPlayUrlAsync(CurrentPage.EpId, CurrentPage.Cid, CurrentPage.Bvid, preferredQuality, ct)
            : await _api.GetPlayUrlAsync(Detail.Bvid, CurrentPage.Cid, preferredQuality, ct);
        if (playInfo is null)
        {
            StatusMessage = Detail.IsBangumi
                ? "无法获取该集播放流（该集可能需要大会员或受地区版权限制）。"
                : "无法获取播放流（可能需要登录大会员或该视频受地区限制）。";
            return;
        }
        StatusMessage = string.Empty;

        var targetQ = PickBestAvailableQuality(playInfo, preferredQuality);
        var videoCandidates = playInfo.VideoStreams
            .Where(s => s.Id == targetQ)
            .Select(BuildDashStreamPayload)
            .ToArray();

        var fallbackVideoCandidates = playInfo.VideoStreams
            .Where(s => s.Id != targetQ)
            .OrderByDescending(s => s.Id)
            .Select(BuildDashStreamPayload)
            .ToArray();

        var audioCandidates = playInfo.AudioStreams
            .OrderByDescending(a => a.Bandwidth)
            .Select(BuildDashStreamPayload)
            .ToArray();

        var settings = _settingsProvider();
        var payload = new
        {
            type = "load",
            payload = new
            {
                title = HasMultiplePages ? $"{Detail.Title} - {CurrentPage.DisplayTitle}" : Detail.Title,
                coverUrl = string.IsNullOrEmpty(Detail.CoverUrl) ? null : _mediaServer.BuildProxyUrl(Detail.CoverUrl),
                currentQuality = targetQ,
                startTime,
                qualities = playInfo.AvailableQualities.Select(q => new
                {
                    id = q.QualityId,
                    label = q.Label,
                    available = q.IsAvailable
                }).ToArray(),
                videoStreams = videoCandidates,
                fallbackVideoStreams = fallbackVideoCandidates,
                audioStreams = audioCandidates,
                fallbackMp4Url = string.IsNullOrEmpty(playInfo.FallbackMp4Url)
                    ? null
                    : _mediaServer.BuildProxyUrl(playInfo.FallbackMp4Url),
                settings = new
                {
                    volume = settings.DefaultVolume,
                    playbackRate = settings.DefaultPlaybackRate,
                    danmakuEnabled = settings.DanmakuEnabled,
                    danmakuOpacity = settings.DanmakuOpacity,
                    danmakuScale = settings.DanmakuScale,
                    danmakuArea = settings.DanmakuAreaRatio,
                    danmakuStroke = string.IsNullOrWhiteSpace(settings.DanmakuStroke) ? "heavy" : settings.DanmakuStroke
                }
            }
        };

        PlayerLoadRequested?.Invoke(payload);

        if (reloadDanmaku)
        {
            _ = LoadDanmakuAsync(CurrentPage.Cid, CurrentPage.DurationSeconds > 0 ? CurrentPage.DurationSeconds : Detail.DurationSeconds, ct);
        }
    }

    private object BuildDashStreamPayload(DashStreamItem s)
    {
        var ordered = BuildOrderedProxyUrls(s);
        return new
        {
            id = s.Id,
            codecId = s.CodecId,
            proxyUrl = ordered.Length > 0 ? ordered[0] : string.Empty,
            backupProxyUrls = ordered.Length > 1 ? ordered[1..] : Array.Empty<string>(),
            mimeType = s.MimeType,
            codecs = s.Codecs,
            initRange = s.InitRange,
            indexRange = s.IndexRange
        };
    }

    private string[] BuildOrderedProxyUrls(DashStreamItem stream)
    {
        var rawUrls = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(stream.BaseUrl) && seen.Add(stream.BaseUrl))
        {
            rawUrls.Add(stream.BaseUrl);
        }
        foreach (var b in stream.BackupUrls)
        {
            if (!string.IsNullOrWhiteSpace(b) && seen.Add(b))
            {
                rawUrls.Add(b);
            }
        }

        // Deprioritize flaky PCDN/MCDN hosts (mcdn.bilivideo.cn, szbdyd.com, raw IPs) behind official upos CDN mirrors
        return rawUrls
            .Select((url, idx) => (url, idx, rank: GetCdnHostPriority(url)))
            .OrderBy(x => x.rank)
            .ThenBy(x => x.idx)
            .Select(x => _mediaServer.BuildProxyUrl(x.url))
            .ToArray();
    }

    private static int GetCdnHostPriority(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host))
        {
            return 3;
        }
        var host = uri.Host.ToLowerInvariant();
        if (System.Net.IPAddress.TryParse(host, out _)
            || host.Contains("mcdn", StringComparison.Ordinal)
            || host.Contains("pcdn", StringComparison.Ordinal)
            || host.EndsWith(".szbdyd.com", StringComparison.Ordinal))
        {
            return 2;
        }
        if (host.StartsWith("upos-", StringComparison.Ordinal))
        {
            return 0;
        }
        return 1;
    }

    private static int PickBestAvailableQuality(PlayUrlInfo info, int preferred)
    {
        if (info.VideoStreams.Count == 0) return info.CurrentQuality;
        var ids = info.VideoStreams.Select(v => v.Id).Distinct().OrderByDescending(x => x).ToList();
        if (ids.Contains(preferred)) return preferred;
        var lowerOrEqual = ids.FirstOrDefault(x => x <= preferred);
        return lowerOrEqual > 0 ? lowerOrEqual : ids.First();
    }

    private async Task LoadDanmakuAsync(long cid, int durationSec, CancellationToken ct)
    {
        try
        {
            var items = await _api.GetDanmakuAsync(cid, durationSec, ct);
            if (ct.IsCancellationRequested) return;

            Application.Current?.Dispatcher.Invoke(() =>
            {
                DanmakuList.Clear();
                foreach (var d in items.Take(400)) DanmakuList.Add(d);
                OnPropertyChanged(nameof(DanmakuCountBadge));
            });

            var jsItems = items.Select(d => new
            {
                t = d.TimeSeconds,
                m = d.Mode,
                s = d.FontSize,
                c = d.HexColor,
                text = d.Content
            }).ToArray();

            DanmakuUpdated?.Invoke(new { type = "danmaku", items = jsItems });
        }
        catch
        {
            // Non-fatal
        }
    }

    private async Task LoadCommentsAsync(long aid, bool reset, CancellationToken ct)
    {
        if (_isLoadingComments) return;
        _isLoadingComments = true;
        try
        {
            if (reset) _commentPage = 1;
            var items = await _api.GetCommentsAsync(aid, mode: CommentSortMode, page: _commentPage, ct);
            if (ct.IsCancellationRequested) return;

            Application.Current?.Dispatcher.Invoke(() =>
            {
                if (reset) Comments.Clear();
                var seen = new HashSet<long>(Comments.Select(c => c.Rpid));
                foreach (var c in items)
                {
                    if (seen.Add(c.Rpid)) Comments.Add(c);
                }
                HasMoreComments = items.Count >= 15;
            });
        }
        catch
        {
            // Non-fatal
        }
        finally
        {
            _isLoadingComments = false;
        }
    }

    [RelayCommand]
    public async Task SwitchCommentSortAsync(string modeStr)
    {
        if (Detail is null || !int.TryParse(modeStr, out var mode) || mode == CommentSortMode) return;
        CommentSortMode = mode;
        await LoadCommentsAsync(Detail.Aid, reset: true, CancellationToken.None);
    }

    [RelayCommand]
    public async Task LoadMoreCommentsAsync()
    {
        if (Detail is null || !HasMoreComments || _isLoadingComments) return;
        _commentPage++;
        await LoadCommentsAsync(Detail.Aid, reset: false, CancellationToken.None);
    }

    [RelayCommand]
    public Task LoadMoreActiveCommentFeedAsync()
        => IsCommentThreadOpen ? LoadMoreThreadRepliesAsync() : LoadMoreCommentsAsync();

    [RelayCommand]
    public void StartReplyToComment(CommentItem? target)
    {
        if (target is null) return;
        ReplyTargetComment = target;
        FocusCommentBoxRequested?.Invoke();
    }

    [RelayCommand]
    public void ClearReplyTarget() => ReplyTargetComment = null;

    [RelayCommand]
    public async Task SendCommentAsync()
    {
        if (Detail is null || string.IsNullOrWhiteSpace(CommentInput) || IsSendingComment) return;
        IsSendingComment = true;
        try
        {
            var rawText = CommentInput.Trim();
            var target = ReplyTargetComment;
            long? rootRpid = null;
            long? parentRpid = null;
            string sendMessage = rawText;

            if (target is not null)
            {
                rootRpid = target.EffectiveRootRpid;
                parentRpid = target.Rpid;
                // Bilibili requires "回复 @Name :" prefix when replying to a sub-reply inside a root thread
                if (target.RootRpid > 0 && target.Rpid != target.RootRpid && !rawText.StartsWith("回复 @"))
                {
                    sendMessage = $"回复 @{target.AuthorName} :{rawText}";
                }
            }

            var (ok, msg, newRpid) = await _api.SendCommentAsync(Detail.Aid, sendMessage, rootRpid, parentRpid);
            _notify(msg);
            if (ok)
            {
                CommentInput = string.Empty;
                ReplyTargetComment = null;
                var user = _userProvider();
                if (user is not null)
                {
                    var created = new CommentItem
                    {
                        Rpid = newRpid > 0 ? newRpid : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                        RootRpid = rootRpid ?? 0,
                        ParentRpid = parentRpid ?? 0,
                        AuthorMid = user.Mid,
                        AuthorName = user.UserName,
                        AuthorFace = user.FaceUrl,
                        AuthorLevel = user.Level,
                        Message = sendMessage,
                        CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                    };

                    if (rootRpid is > 0)
                    {
                        var rootItem = Comments.FirstOrDefault(c => c.Rpid == rootRpid.Value);
                        if (rootItem is not null)
                        {
                            rootItem.ReplyCount++;
                            rootItem.PreviewReplies.Add(created);
                        }
                    }
                    else
                    {
                        Comments.Insert(0, created);
                    }
                }
            }
        }
        finally
        {
            IsSendingComment = false;
        }
    }

    [RelayCommand]
    public async Task OpenCommentThreadAsync(CommentItem? root)
    {
        if (Detail is null || root is null) return;
        ActiveThreadRoot = root;
        ThreadReplyTarget = null;
        ThreadCommentInput = string.Empty;
        ThreadReplies.Clear();
        _threadPage = 1;
        HasMoreThreadReplies = true;
        IsCommentThreadOpen = true;

        await LoadThreadRepliesPageAsync(reset: true);
    }

    [RelayCommand]
    public void CloseCommentThread()
    {
        IsCommentThreadOpen = false;
        ThreadReplyTarget = null;
    }

    [RelayCommand]
    public async Task LoadMoreThreadRepliesAsync()
    {
        if (Detail is null || ActiveThreadRoot is null || IsLoadingThread || !HasMoreThreadReplies) return;
        _threadPage++;
        await LoadThreadRepliesPageAsync(reset: false);
    }

    private async Task LoadThreadRepliesPageAsync(bool reset)
    {
        if (Detail is null || ActiveThreadRoot is null || IsLoadingThread) return;
        IsLoadingThread = true;
        var rootRpid = ActiveThreadRoot.Rpid;

        try
        {
            var (replies, totalCount, hasMore) = await _api.GetSubRepliesAsync(Detail.Aid, rootRpid, _threadPage, 20);
            if (ActiveThreadRoot?.Rpid != rootRpid) return;

            if (totalCount > 0) ActiveThreadRoot.ReplyCount = totalCount;

            if (reset) ThreadReplies.Clear();
            var seen = new HashSet<long>(ThreadReplies.Select(r => r.Rpid));
            foreach (var r in replies)
            {
                if (seen.Add(r.Rpid)) ThreadReplies.Add(r);
            }
            HasMoreThreadReplies = hasMore && replies.Count > 0;
        }
        catch (Exception ex)
        {
            _notify($"加载楼中楼回复失败：{ex.Message}");
        }
        finally
        {
            IsLoadingThread = false;
        }
    }

    [RelayCommand]
    public void SetThreadReplyTarget(CommentItem? subReply)
    {
        if (subReply is null || ActiveThreadRoot is null) return;
        ThreadReplyTarget = subReply.Rpid == ActiveThreadRoot.Rpid ? null : subReply;
        FocusThreadBoxRequested?.Invoke();
    }

    [RelayCommand]
    public void ClearThreadReplyTarget() => ThreadReplyTarget = null;

    [RelayCommand]
    public async Task SendThreadCommentAsync()
    {
        if (Detail is null || ActiveThreadRoot is null || string.IsNullOrWhiteSpace(ThreadCommentInput) || IsSendingThreadComment) return;
        IsSendingThreadComment = true;
        try
        {
            var rawText = ThreadCommentInput.Trim();
            var rootRpid = ActiveThreadRoot.Rpid;
            var parentRpid = ThreadReplyTarget?.Rpid ?? rootRpid;
            var sendMessage = ThreadReplyTarget is not null && !rawText.StartsWith("回复 @")
                ? $"回复 @{ThreadReplyTarget.AuthorName} :{rawText}"
                : rawText;

            var (ok, msg, newRpid) = await _api.SendCommentAsync(Detail.Aid, sendMessage, rootRpid, parentRpid);
            _notify(msg);
            if (ok)
            {
                ThreadCommentInput = string.Empty;
                ThreadReplyTarget = null;
                var user = _userProvider();
                if (user is not null)
                {
                    var created = new CommentItem
                    {
                        Rpid = newRpid > 0 ? newRpid : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                        RootRpid = rootRpid,
                        ParentRpid = parentRpid,
                        AuthorMid = user.Mid,
                        AuthorName = user.UserName,
                        AuthorFace = user.FaceUrl,
                        AuthorLevel = user.Level,
                        Message = sendMessage,
                        CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                    };

                    ThreadReplies.Add(created);
                    ActiveThreadRoot.ReplyCount++;
                    if (ActiveThreadRoot.PreviewReplies.Count < 3)
                    {
                        ActiveThreadRoot.PreviewReplies.Add(created);
                    }
                }
            }
        }
        finally
        {
            IsSendingThreadComment = false;
        }
    }

    [RelayCommand]
    public async Task ToggleCommentLikeAsync(CommentItem? item)
    {
        if (Detail is null || item is null) return;
        var next = !item.IsLiked;
        var (ok, msg) = await _api.LikeCommentAsync(Detail.Aid, item.Rpid, next);
        if (ok)
        {
            item.IsLiked = next;
            item.LikeCount = Math.Max(0, item.LikeCount + (next ? 1 : -1));
        }
        else
        {
            _notify(msg);
        }
    }

    [RelayCommand]
    public async Task SendDanmakuAsync()
    {
        if (Detail is null || CurrentPage is null || string.IsNullOrWhiteSpace(DanmakuInput) || IsSendingDanmaku) return;
        IsSendingDanmaku = true;
        try
        {
            var text = DanmakuInput.Trim();
            var curSec = CurrentTimeProvider?.Invoke() ?? 0;
            var (ok, msg) = await _api.SendDanmakuAsync(Detail.Aid, CurrentPage.Cid, text, (int)(curSec * 1000));
            _notify(msg);
            if (ok)
            {
                DanmakuInput = string.Empty;
                LocalDanmakuAppended?.Invoke(text, "#FFFFFF");
                DanmakuList.Insert(0, new DanmakuItem
                {
                    TimeSeconds = curSec,
                    Content = text,
                    Color = 0xFFFFFF
                });
                OnPropertyChanged(nameof(DanmakuCountBadge));
            }
        }
        finally
        {
            IsSendingDanmaku = false;
        }
    }

    private async Task LoadRelatedAsync(string bvid, CancellationToken ct)
    {
        try
        {
            var items = await _api.GetRelatedVideosAsync(bvid, ct);
            if (ct.IsCancellationRequested) return;
            Application.Current?.Dispatcher.Invoke(() =>
            {
                RelatedVideos.Clear();
                foreach (var v in items.Take(20)) RelatedVideos.Add(v);
            });
        }
        catch
        {
            // Non-fatal
        }
    }

    public void OnPlayerSettingsChanged(JsonElement root)
    {
        var settings = _settingsProvider();
        bool changed = false;

        if (root.TryGetProperty("volume", out var v) && v.ValueKind == JsonValueKind.Number)
        {
            settings.DefaultVolume = v.GetDouble();
            changed = true;
        }
        if (root.TryGetProperty("playbackRate", out var r) && r.ValueKind == JsonValueKind.Number)
        {
            settings.DefaultPlaybackRate = r.GetDouble();
            changed = true;
        }
        if (root.TryGetProperty("danmakuEnabled", out var de) && de.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            settings.DanmakuEnabled = de.GetBoolean();
            changed = true;
        }
        if (root.TryGetProperty("danmakuOpacity", out var dop) && dop.ValueKind == JsonValueKind.Number)
        {
            settings.DanmakuOpacity = dop.GetDouble();
            changed = true;
        }
        if (root.TryGetProperty("danmakuScale", out var ds) && ds.ValueKind == JsonValueKind.Number)
        {
            settings.DanmakuScale = ds.GetDouble();
            changed = true;
        }
        if (root.TryGetProperty("danmakuArea", out var da) && da.ValueKind == JsonValueKind.Number)
        {
            settings.DanmakuAreaRatio = da.GetDouble();
            changed = true;
        }
        if (root.TryGetProperty("danmakuStroke", out var dst) && dst.ValueKind == JsonValueKind.String)
        {
            settings.DanmakuStroke = dst.GetString() ?? "heavy";
            changed = true;
        }

        if (changed) _saveSettings(settings);
    }

    public async Task ReportHeartbeatAsync(int playedSeconds)
    {
        if (Detail is null || CurrentPage is null) return;
        await _api.ReportHeartbeatAsync(
            Detail.Aid,
            CurrentPage.Cid,
            playedSeconds,
            epId: Detail.IsBangumi && CurrentPage.EpId > 0 ? CurrentPage.EpId : null,
            seasonId: Detail.IsBangumi && Detail.SeasonId > 0 ? Detail.SeasonId : null);
    }

    public void TogglePlayPause() => TogglePlayRequested?.Invoke();

    public void Stop()
    {
        _loadCts?.Cancel();
        IsPlaying = false;
        StopRequested?.Invoke();
    }

    [RelayCommand]
    public void ToggleSidePanel() => IsSidePanelOpen = !IsSidePanelOpen;

    [RelayCommand]
    public void SwitchSideTab(string tab) => ActiveSideTab = tab;

    [RelayCommand]
    public void ToggleDescription() => IsDescriptionExpanded = !IsDescriptionExpanded;

    [RelayCommand]
    public void ToggleSharePanel()
    {
        var next = !IsSharePanelOpen;
        IsFavoritePickerOpen = false;
        IsSharePanelOpen = next;
    }

    [RelayCommand]
    public void CloseSharePanel() => IsSharePanelOpen = false;

    [RelayCommand]
    public void SeekToDanmaku(DanmakuItem? item)
    {
        if (item is not null) SeekRequested?.Invoke(item.TimeSeconds);
    }

    [RelayCommand]
    public async Task ToggleLikeAsync()
    {
        if (Detail is null) return;
        var next = !IsLiked;
        var (ok, msg) = await _api.LikeVideoAsync(Detail.Bvid, next);
        if (ok)
        {
            IsLiked = next;
            Detail.LikeCount += next ? 1 : -1;
            OnPropertyChanged(nameof(LikeCountText));
        }
        _notify(msg);
    }

    [RelayCommand]
    public async Task CoinAsync()
    {
        if (Detail is null) return;
        var (ok, msg) = await _api.CoinVideoAsync(Detail.Aid, multiply: 2, selectLike: true);
        if (ok)
        {
            if (!IsLiked)
            {
                IsLiked = true;
                Detail.LikeCount++;
            }
            if (!IsCoined)
            {
                IsCoined = true;
                Detail.CoinCount += 2;
            }
            RaiseStatPropertiesChanged();
        }
        _notify(msg);
    }

    [RelayCommand]
    public async Task TripleAsync()
    {
        if (Detail is null) return;
        var (ok, liked, coined, fav, msg) = await _api.TripleVideoAsync(Detail.Bvid);
        if (ok)
        {
            if (liked && !IsLiked) { IsLiked = true; Detail.LikeCount++; }
            if (coined && !IsCoined) { IsCoined = true; Detail.CoinCount += 2; }
            if (fav && !IsFavorited) { IsFavorited = true; Detail.FavoriteCount++; }
            RaiseStatPropertiesChanged();
        }
        _notify(msg);
    }

    [RelayCommand]
    public async Task OpenFavoritePickerAsync()
    {
        if (Detail is null) return;
        var user = _userProvider();
        if (user is null || !user.IsLogin)
        {
            _notify("请先登录 B 站账号后再收藏视频");
            return;
        }

        if (IsFavoritePickerOpen)
        {
            IsFavoritePickerOpen = false;
            return;
        }

        try
        {
            var folders = await _api.GetFavoriteFoldersAsync(user.Mid, Detail.Aid);
            FavoritePickerFolders.Clear();
            foreach (var f in folders)
            {
                FavoritePickerFolders.Add(new SelectableFolderItem
                {
                    Id = f.Id,
                    Title = f.Title,
                    MediaCount = f.MediaCount,
                    OriginallySelected = f.IsSelected,
                    IsSelected = f.IsSelected
                });
            }
            IsSharePanelOpen = false;
            IsFavoritePickerOpen = true;
        }
        catch (Exception ex)
        {
            _notify($"获取收藏夹失败：{ex.Message}");
        }
    }

    [RelayCommand]
    public async Task SaveFavoritesAsync()
    {
        if (Detail is null) return;
        var toAdd = FavoritePickerFolders.Where(f => f.IsSelected && !f.OriginallySelected).Select(f => f.Id).ToList();
        var toDel = FavoritePickerFolders.Where(f => !f.IsSelected && f.OriginallySelected).Select(f => f.Id).ToList();

        if (toAdd.Count == 0 && toDel.Count == 0)
        {
            IsFavoritePickerOpen = false;
            return;
        }

        var (ok, msg) = await _api.UpdateVideoFavoritesAsync(Detail.Aid, toAdd, toDel);
        if (ok)
        {
            var wasFav = IsFavorited;
            var nowFav = FavoritePickerFolders.Any(f => f.IsSelected);
            IsFavorited = nowFav;
            if (wasFav != nowFav)
            {
                Detail.FavoriteCount = Math.Max(0, Detail.FavoriteCount + (nowFav ? 1 : -1));
                OnPropertyChanged(nameof(FavoriteCountText));
            }
            IsFavoritePickerOpen = false;
        }
        _notify(msg);
    }

    [RelayCommand]
    public void CloseFavoritePicker() => IsFavoritePickerOpen = false;

    [RelayCommand]
    public async Task ToggleFollowOwnerAsync()
    {
        if (Detail is null) return;
        if (Detail.IsBangumi && Detail.SeasonId > 0)
        {
            var nextFollow = !IsFollowingOwner;
            var (okFollow, msgFollow) = await _api.ModifyBangumiFollowAsync(Detail.SeasonId, nextFollow);
            if (okFollow)
            {
                IsFollowingOwner = nextFollow;
                BangumiFollowChanged?.Invoke();
            }
            _notify(msgFollow);
            return;
        }

        if (Detail.OwnerMid <= 0) return;
        var next = !IsFollowingOwner;
        var (ok, msg) = await _api.ModifyFollowAsync(Detail.OwnerMid, next);
        if (ok) IsFollowingOwner = next;
        _notify(msg);
    }

    [RelayCommand]
    public async Task AddToWatchLaterAsync()
    {
        if (Detail is null) return;
        var (_, msg) = await _api.AddWatchLaterAsync(Detail.Bvid);
        _notify(msg);
    }

    private string GetCanonicalShareUrl()
    {
        if (Detail is null) return string.Empty;
        if (Detail.IsBangumi && CurrentPage is { EpId: > 0 })
        {
            return $"https://www.bilibili.com/bangumi/play/ep{CurrentPage.EpId}";
        }
        return $"https://www.bilibili.com/video/{Detail.Bvid}";
    }

    [RelayCommand]
    public void CopyVideoLink()
    {
        if (Detail is null) return;
        var url = GetCanonicalShareUrl();
        Clipboard.SetText(url);
        IsSharePanelOpen = false;
        _notify(Detail.IsBangumi && CurrentPage is { EpId: > 0 }
            ? $"已复制番剧链接：ep{CurrentPage.EpId}"
            : $"已复制链接：{Detail.Bvid}");
    }

    [RelayCommand]
    public void CopyShareSummary()
    {
        if (Detail is null) return;
        var url = GetCanonicalShareUrl();
        Clipboard.SetText($"【{Detail.Title}】{url}");
        IsSharePanelOpen = false;
        _notify("已复制标题与分享链接");
    }

    [RelayCommand]
    public void CopyTimestampLink()
    {
        if (Detail is null) return;
        var sec = Math.Max(0, (int)Math.Floor(CurrentTimeProvider?.Invoke() ?? 0));
        var url = GetCanonicalShareUrl();
        var timedUrl = sec > 0 ? $"{url}?t={sec}" : url;
        Clipboard.SetText(timedUrl);
        IsSharePanelOpen = false;
        _notify(sec > 0 ? $"已复制当前进度链接 ({VideoCard.FormatDuration(sec)})" : "已复制视频链接");
    }

    [RelayCommand]
    public void CopyIdentifier()
    {
        if (Detail is null) return;
        var id = Detail.IsBangumi && CurrentPage is { EpId: > 0 }
            ? $"ep{CurrentPage.EpId}"
            : Detail.Bvid;
        Clipboard.SetText(id);
        IsSharePanelOpen = false;
        _notify($"已复制编号：{id}");
    }

    [RelayCommand]
    public void OpenInBrowser()
    {
        if (Detail is null) return;
        IsSharePanelOpen = false;
        ExternalAuthService.OpenInExternalBrowser(GetCanonicalShareUrl());
    }
}
