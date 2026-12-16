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

public sealed partial class WatchModuleTab : ObservableObject
{
    public string Key { get; init; } = string.Empty;
    [ObservableProperty] private string _label = string.Empty;
    [ObservableProperty] private bool _isActive;
}

public partial class PlayerViewModel : ObservableObject
{
    public const string ModulePlaylist = "playlist";
    public const string ModuleComments = "comments";
    public const string ModuleDescription = "description";
    public const string ModuleRelated = "related";
    public const string ModuleDanmaku = "danmaku";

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
    private int _commentRequest;
    private int _streamRequest;
    private int _threadPage = 1;
    private bool _isSyncingSettings;

    [ObservableProperty] private VideoDetail? _detail;
    [ObservableProperty] private VideoPageItem? _currentPage;
    [ObservableProperty] private double _videoAspectRatio = 16.0 / 9.0;
    [ObservableProperty] private string _collectionTitle = string.Empty;
    [ObservableProperty] private int _totalDanmakuCount;
    [ObservableProperty] private bool _autoPlayNext = true;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private bool _isSidePanelOpen = true;
    [ObservableProperty] private string _activeSideTab = ModuleComments;
    [ObservableProperty] private string _activeBottomTab = string.Empty;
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
    public ObservableCollection<VideoCollectionEpisode> CollectionEpisodes { get; } = [];
    public ObservableCollection<CommentItem> Comments { get; } = [];
    public ObservableCollection<CommentItem> ThreadReplies { get; } = [];
    public ObservableCollection<DanmakuItem> DanmakuList { get; } = [];
    public ObservableCollection<VideoCard> RelatedVideos { get; } = [];
    public ObservableCollection<SelectableFolderItem> FavoritePickerFolders { get; } = [];
    public ObservableCollection<WatchModuleTab> SideTabs { get; } = [];
    public ObservableCollection<WatchModuleTab> BottomTabs { get; } = [];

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
    public event Action<object>? PlayerSettingsPushed;
    public event Action<object>? RelatedVideosUpdated;
    public event Action<string, long?>? OpenVideoRequested;
    public Func<string, long?, Task>? CollectionVideoRequested { get; set; }
    public event Action<long>? EpisodeChanging;
    public event Action? PlaybackSettingsChanged;
    public event Action<object>? DanmakuUpdated;
    public event Action<object>? SubtitlesUpdated;
    public event Action<string, string>? LocalDanmakuAppended;
    public event Action<double>? SeekRequested;
    public event Action? FocusCommentBoxRequested;
    public event Action? FocusThreadBoxRequested;
    public event Action? TogglePlayRequested;
    public event Action? StopRequested;
    public event Action? BangumiFollowChanged;
    public event Action? LayoutPreferencesChanged;
    public event Action<bool>? ActivePlaylistItemChanged;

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
    public bool HasCollection => CollectionEpisodes.Count > 1;
    public bool HasPlaylist => HasMultiplePages || HasCollection;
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
    public string DanmakuCountBadge => TotalDanmakuCount > 0 ? $"已装填 {TotalDanmakuCount} 条弹幕" : "暂无弹幕";
    public string DanmakuTabLabel => TotalDanmakuCount > 0 ? $"弹幕 ({VideoCard.FormatCount(TotalDanmakuCount)})" : "弹幕列表";
    public string DescriptionToggleLabel => IsDescriptionExpanded ? "收起简介" : "展开全部";
    public string PagesCountLabel => Pages.Count > 1 ? $"分P ({Pages.Count})" : "选集";
    public string CollectionCountLabel => CollectionEpisodes.Count > 1 ? $"合集 ({CollectionEpisodes.Count})" : "合集";
    public string PlaylistTabLabel => (HasMultiplePages, HasCollection) switch
    {
        (true, true) => "分P / 合集",
        (false, true) => $"合集 ({CollectionEpisodes.Count})",
        (true, false) => IsBangumi ? $"选集 ({Pages.Count})" : $"分P ({Pages.Count})",
        _ => "选集"
    };
    public string SidePanelToggleLabel => IsSidePanelOpen ? "收起侧栏" : "展开侧栏";

    public bool IsDescriptionInBottom => GetModulePlacement(ModuleDescription) == "bottom";
    public bool HasSideModules => SideTabs.Count > 0;
    public bool ShowSidePanel => IsSidePanelOpen && HasSideModules;
    public bool ShowBottomTabBar => BottomTabs.Count > 1;
    public bool HasBottomFeedModules => BottomTabs.Count > 0;
    public double RecommendedBottomMinHeight => HasBottomFeedModules
        ? 236
        : (IsDescriptionInBottom ? 176 : 112);

    partial void OnAutoPlayNextChanged(bool value)
    {
        if (_isSyncingSettings) return;
        var settings = _settingsProvider();
        settings.AutoPlayNext = value;
        _saveSettings(settings);
        PushCurrentSettingsToPlayer();
        PlaybackSettingsChanged?.Invoke();
    }

    partial void OnIsDescriptionExpandedChanged(bool value) => OnPropertyChanged(nameof(DescriptionToggleLabel));
    partial void OnIsSidePanelOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(SidePanelToggleLabel));
        OnPropertyChanged(nameof(ShowSidePanel));
    }
    partial void OnTotalDanmakuCountChanged(int value)
    {
        OnPropertyChanged(nameof(DanmakuCountBadge));
        OnPropertyChanged(nameof(DanmakuTabLabel));
        UpdateTabLabels();
    }
    partial void OnActiveSideTabChanged(string value) => SyncTabActiveStates();
    partial void OnActiveBottomTabChanged(string value) => SyncTabActiveStates();

    public string GetModulePlacement(string moduleKey)
    {
        var s = _settingsProvider();
        return moduleKey switch
        {
            ModuleComments => AppSettings.NormalizePlacement(s.PanelPlacementComments, "side"),
            ModuleDescription => AppSettings.NormalizePlacement(s.PanelPlacementDescription, "bottom"),
            ModuleRelated => AppSettings.NormalizePlacement(s.PanelPlacementRelated, "side"),
            ModuleDanmaku => AppSettings.NormalizePlacement(s.PanelPlacementDanmaku, "side"),
            ModulePlaylist or "parts" => AppSettings.NormalizePlacement(s.PanelPlacementPlaylist, "side"),
            _ => "side"
        };
    }

    public static string NormalizeModuleKey(string? key) => key switch
    {
        "parts" => ModulePlaylist,
        ModulePlaylist => ModulePlaylist,
        ModuleComments => ModuleComments,
        ModuleDescription => ModuleDescription,
        ModuleRelated => ModuleRelated,
        ModuleDanmaku => ModuleDanmaku,
        _ => ModuleComments
    };

    public string GetModuleTabLabel(string key) => key switch
    {
        ModulePlaylist => PlaylistTabLabel,
        ModuleComments => CommentTabLabel,
        ModuleDescription => "简介",
        ModuleRelated => "相关推荐",
        ModuleDanmaku => DanmakuTabLabel,
        _ => key
    };

    public void RefreshLayoutPreferences(bool preferPlaylistWhenPresent = false, string? preferredSideTab = null)
    {
        var sideOrder = new[] { ModulePlaylist, ModuleComments, ModuleRelated, ModuleDanmaku, ModuleDescription };
        var bottomOrder = new[] { ModulePlaylist, ModuleComments, ModuleRelated, ModuleDanmaku };

        var nextSide = new List<string>();
        foreach (var k in sideOrder)
        {
            if (k == ModulePlaylist && !HasPlaylist) continue;
            if (GetModulePlacement(k) == "side") nextSide.Add(k);
        }

        var nextBottom = new List<string>();
        foreach (var k in bottomOrder)
        {
            if (k == ModulePlaylist && !HasPlaylist) continue;
            if (GetModulePlacement(k) == "bottom") nextBottom.Add(k);
        }

        RebuildTabCollection(SideTabs, nextSide);
        RebuildTabCollection(BottomTabs, nextBottom);

        if (!string.IsNullOrEmpty(preferredSideTab) && nextSide.Contains(preferredSideTab))
        {
            ActiveSideTab = preferredSideTab;
        }
        else if (preferPlaylistWhenPresent && HasPlaylist)
        {
            if (nextSide.Contains(ModulePlaylist)) ActiveSideTab = ModulePlaylist;
            else if (nextBottom.Contains(ModulePlaylist)) ActiveBottomTab = ModulePlaylist;
        }

        if (nextSide.Count == 0)
        {
            ActiveSideTab = string.Empty;
        }
        else if (!nextSide.Contains(ActiveSideTab))
        {
            ActiveSideTab = nextSide.Contains(ModuleComments)
                ? ModuleComments
                : nextSide[0];
        }

        if (nextBottom.Count == 0)
        {
            ActiveBottomTab = string.Empty;
        }
        else if (!nextBottom.Contains(ActiveBottomTab))
        {
            ActiveBottomTab = nextBottom.Contains(ModuleComments)
                ? ModuleComments
                : nextBottom[0];
        }

        SyncTabActiveStates();
        OnPropertyChanged(nameof(IsDescriptionInBottom));
        OnPropertyChanged(nameof(HasSideModules));
        OnPropertyChanged(nameof(ShowSidePanel));
        OnPropertyChanged(nameof(ShowBottomTabBar));
        OnPropertyChanged(nameof(HasBottomFeedModules));
        OnPropertyChanged(nameof(RecommendedBottomMinHeight));
        LayoutPreferencesChanged?.Invoke();
    }

    private void RebuildTabCollection(ObservableCollection<WatchModuleTab> target, List<string> keys)
    {
        bool same = target.Count == keys.Count;
        if (same)
        {
            for (int i = 0; i < keys.Count; i++)
            {
                if (target[i].Key != keys[i]) { same = false; break; }
            }
        }
        if (same)
        {
            foreach (var tab in target) tab.Label = GetModuleTabLabel(tab.Key);
            return;
        }
        target.Clear();
        foreach (var k in keys)
        {
            target.Add(new WatchModuleTab { Key = k, Label = GetModuleTabLabel(k) });
        }
    }

    private void UpdateTabLabels()
    {
        foreach (var t in SideTabs) t.Label = GetModuleTabLabel(t.Key);
        foreach (var t in BottomTabs) t.Label = GetModuleTabLabel(t.Key);
    }

    private void SyncTabActiveStates()
    {
        foreach (var t in SideTabs) t.IsActive = t.Key == ActiveSideTab;
        foreach (var t in BottomTabs) t.IsActive = t.Key == ActiveBottomTab;
    }

    public void UpdateVideoDimensions(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        var ratio = Math.Clamp((double)width / height, 0.42, 2.5);
        if (Math.Abs(ratio - VideoAspectRatio) > 0.005)
        {
            VideoAspectRatio = ratio;
        }
    }

    private void ApplyInitialAspectRatio(VideoDetail detail, VideoPageItem? page)
    {
        if (page is { DimensionWidth: > 0, DimensionHeight: > 0 })
        {
            UpdateVideoDimensions(page.DimensionWidth, page.DimensionHeight);
        }
        else if (detail is { DimensionWidth: > 0, DimensionHeight: > 0 })
        {
            UpdateVideoDimensions(detail.DimensionWidth, detail.DimensionHeight);
        }
        else
        {
            VideoAspectRatio = 16.0 / 9.0;
        }
    }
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
        _autoPlayNext = settingsProvider().AutoPlayNext;
        RefreshLayoutPreferences();
    }

    public async Task LoadVideoAsync(string bvidOrAid, long? preferredCid = null, int? preferredPage = null)
    {
        _streamRequest++;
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
            ct.ThrowIfCancellationRequested();
            if (detail is null)
            {
                StatusMessage = "未找到该视频或视频已被删除。";
                return;
            }

            Detail = detail;
            RaiseStatPropertiesChanged();

            Pages.Clear();
            foreach (var p in detail.Pages) Pages.Add(p);

            CollectionEpisodes.Clear();
            RelatedVideos.Clear();
            CollectionTitle = detail.Collection?.Title ?? string.Empty;
            if (detail.Collection is not null)
            {
                foreach (var sec in detail.Collection.Sections)
                {
                    foreach (var ep in sec.Episodes)
                    {
                        CollectionEpisodes.Add(ep);
                    }
                }
            }

            OnPropertyChanged(nameof(HasMultiplePages));
            OnPropertyChanged(nameof(HasCollection));
            OnPropertyChanged(nameof(HasPlaylist));
            OnPropertyChanged(nameof(PagesCountLabel));
            OnPropertyChanged(nameof(CollectionCountLabel));
            OnPropertyChanged(nameof(PlaylistTabLabel));

            var targetPage = preferredCid is > 0
                ? Pages.FirstOrDefault(p => p.Cid == preferredCid.Value) ?? Pages.FirstOrDefault()
                : preferredPage is > 0
                    ? Pages.FirstOrDefault(p => p.Page == preferredPage.Value)
                      ?? (preferredPage.Value <= Pages.Count ? Pages[preferredPage.Value - 1] : Pages.FirstOrDefault())
                    : Pages.FirstOrDefault();

            CurrentPage = targetPage ?? new VideoPageItem
            {
                Cid = detail.Cid,
                Page = 1,
                PartTitle = detail.Title,
                DurationSeconds = detail.DurationSeconds,
                DimensionWidth = detail.DimensionWidth,
                DimensionHeight = detail.DimensionHeight
            };

            SyncCollectionCurrentFlags();

            ApplyInitialAspectRatio(detail, CurrentPage);
            TotalDanmakuCount = 0;
            DanmakuList.Clear();
            RefreshLayoutPreferences(preferPlaylistWhenPresent: HasPlaylist);
            if (HasPlaylist) ActivePlaylistItemChanged?.Invoke(HasCollection && !HasMultiplePages);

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
            if (!ct.IsCancellationRequested) IsLoading = false;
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
        OnPropertyChanged(nameof(DanmakuTabLabel));
        OnPropertyChanged(nameof(PagesCountLabel));
        OnPropertyChanged(nameof(CollectionCountLabel));
        OnPropertyChanged(nameof(PlaylistTabLabel));
        UpdateTabLabels();
    }

    public async Task LoadBangumiAsync(long? seasonId, long? preferredEpId = null)
    {
        _streamRequest++;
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
            ct.ThrowIfCancellationRequested();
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
            CollectionEpisodes.Clear();
            RelatedVideos.Clear();
            CollectionTitle = string.Empty;
            OnPropertyChanged(nameof(HasMultiplePages));
            OnPropertyChanged(nameof(HasCollection));
            OnPropertyChanged(nameof(HasPlaylist));
            OnPropertyChanged(nameof(PagesCountLabel));
            OnPropertyChanged(nameof(CollectionCountLabel));
            OnPropertyChanged(nameof(PlaylistTabLabel));

            CurrentPage = targetPage;
            VideoAspectRatio = 16.0 / 9.0;
            TotalDanmakuCount = 0;
            DanmakuList.Clear();
            RefreshLayoutPreferences(preferPlaylistWhenPresent: HasPlaylist);
            if (HasPlaylist) ActivePlaylistItemChanged?.Invoke(false);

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
            if (!ct.IsCancellationRequested) IsLoading = false;
        }
    }

    private async Task LoadRelationStatusAsync(VideoDetail detail, CancellationToken ct, bool preserveFollow = false)
    {
        try
        {
            var aid = detail.Aid;
            var rel = await _api.GetVideoRelationStatusAsync(aid, detail.Bvid, preserveFollow ? 0 : detail.OwnerMid, ct);
            if (ct.IsCancellationRequested || Detail?.Aid != aid) return;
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
    public Task SelectPageAsync(VideoPageItem? page) => SwitchPageAsync(page, recordHistory: true);

    internal Task RestorePageAsync(VideoPageItem page) => SwitchPageAsync(page, recordHistory: false);

    private async Task SwitchPageAsync(VideoPageItem? page, bool recordHistory)
    {
        if (page is null || Detail is null || (page.Cid == CurrentPage?.Cid && page.EpId == CurrentPage?.EpId)) return;
        if (Detail.IsBangumi && recordHistory) EpisodeChanging?.Invoke(page.EpId);
        CurrentPage = page;
        SyncCollectionCurrentFlags();
        ApplyInitialAspectRatio(Detail, page);
        if (HasPlaylist) ActivePlaylistItemChanged?.Invoke(false);

        if (Detail.IsBangumi)
        {
            Detail.Aid = page.Aid;
            Detail.Bvid = page.Bvid;
            Detail.Cid = page.Cid;
            Detail.DurationSeconds = page.DurationSeconds;
            RelatedVideos.Clear();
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
                    tasks.Add(LoadRelatedAsync(page.Bvid, CancellationToken.None));
                }
            }
            await Task.WhenAll(tasks);
            return;
        }

        await LoadStreamForCurrentPageAsync(_settingsProvider().PreferredQuality, startTime: 0, CancellationToken.None);
    }

    [RelayCommand]
    public async Task SelectCollectionEpisodeAsync(VideoCollectionEpisode? episode)
    {
        if (episode is null) return;
        if (Detail is not null
            && !string.IsNullOrWhiteSpace(episode.Bvid)
            && string.Equals(Detail.Bvid, episode.Bvid, StringComparison.OrdinalIgnoreCase)
            && (episode.Cid <= 0 || CurrentPage?.Cid == episode.Cid))
        {
            return;
        }

        var targetId = !string.IsNullOrWhiteSpace(episode.Bvid) ? episode.Bvid : $"av{episode.Aid}";
        long? cid = episode.Cid > 0 ? episode.Cid : null;
        if (CollectionVideoRequested is { } navigate) await navigate(targetId, cid);
        else await LoadVideoAsync(targetId, cid);
    }

    private int FindCurrentPageIndex()
    {
        if (CurrentPage is null || Pages.Count == 0) return -1;
        for (int i = 0; i < Pages.Count; i++)
        {
            var p = Pages[i];
            if (ReferenceEquals(p, CurrentPage) || (p.Cid == CurrentPage.Cid && p.EpId == CurrentPage.EpId))
            {
                return i;
            }
        }
        return -1;
    }

    private int FindCurrentCollectionEpisodeIndex()
    {
        if (!HasCollection || Detail is null) return -1;
        var curCid = CurrentPage?.Cid ?? Detail.Cid;

        // Pass 1: exact match on both video identity (bvid/aid) and cid (for multi-P episodes listed inside ugc_season)
        if (curCid > 0)
        {
            for (int i = 0; i < CollectionEpisodes.Count; i++)
            {
                var ep = CollectionEpisodes[i];
                bool sameVideo = (!string.IsNullOrWhiteSpace(ep.Bvid) && string.Equals(ep.Bvid, Detail.Bvid, StringComparison.OrdinalIgnoreCase))
                                 || (ep.Aid > 0 && ep.Aid == Detail.Aid);
                if (sameVideo && ep.Cid > 0 && ep.Cid == curCid)
                {
                    return i;
                }
            }
        }

        // Pass 2: match by bvid or aid
        for (int i = 0; i < CollectionEpisodes.Count; i++)
        {
            var ep = CollectionEpisodes[i];
            if ((!string.IsNullOrWhiteSpace(ep.Bvid) && string.Equals(ep.Bvid, Detail.Bvid, StringComparison.OrdinalIgnoreCase))
                || (ep.Aid > 0 && ep.Aid == Detail.Aid))
            {
                return i;
            }
        }

        // Pass 3: fallback to pre-marked IsCurrent
        for (int i = 0; i < CollectionEpisodes.Count; i++)
        {
            if (CollectionEpisodes[i].IsCurrent) return i;
        }
        return -1;
    }

    private void SyncCollectionCurrentFlags()
    {
        var curIdx = FindCurrentCollectionEpisodeIndex();
        for (int i = 0; i < CollectionEpisodes.Count; i++)
        {
            CollectionEpisodes[i].IsCurrent = i == curIdx;
        }
    }

    private sealed record EpisodeTarget(string Title, Func<Task> Play);

    private EpisodeTarget? Neighbor(int direction)
    {
        int part = FindCurrentPageIndex();
        if (part >= 0 && part + direction >= 0 && part + direction < Pages.Count)
        {
            var page = Pages[part + direction];
            return new(page.DisplayTitle, () => SelectPageAsync(page));
        }

        int index = FindCurrentCollectionEpisodeIndex();
        if (index >= 0 && index + direction >= 0 && index + direction < CollectionEpisodes.Count)
        {
            var episode = CollectionEpisodes[index + direction];
            if (episode.Aid > 0 || !string.IsNullOrWhiteSpace(episode.Bvid))
                return new(episode.DisplayTitle, () => SelectCollectionEpisodeAsync(episode));
        }
        return null;
    }

    public object BuildPlaylistNavigation()
    {
        var prev = Neighbor(-1);
        var next = Neighbor(1);
        return new
        {
            type = "playlistNav", visible = HasPlaylist,
            hasPrev = prev != null, hasNext = next != null,
            prevTitle = prev?.Title, nextTitle = next?.Title
        };
    }

    public Task PlayPrevEpisodeAsync() => Neighbor(-1)?.Play() ?? Task.CompletedTask;
    public Task PlayNextEpisodeAsync() => Neighbor(1)?.Play() ?? Task.CompletedTask;

    public async Task PlayNextPageIfAvailableAsync()
    {
        if (Neighbor(1) is { } next)
        {
            await next.Play();
            return;
        }

        // Priority 3: First related video only after multi-P & collection finish
        var nextRelated = RelatedVideos.FirstOrDefault(v =>
            !string.IsNullOrWhiteSpace(v.Bvid)
            && !string.Equals(v.Bvid, Detail?.Bvid, StringComparison.OrdinalIgnoreCase));
        if (nextRelated is not null)
        {
            OpenVideoRequested?.Invoke(nextRelated.Bvid, nextRelated.Cid > 0 ? nextRelated.Cid : null);
        }
    }

    private static object BuildPlayerSettingsPayload(AppSettings settings) => new
    {
        volume = Math.Round(Math.Clamp(settings.DefaultVolume, 0.0, 1.0), 2),
        muted = settings.DefaultMuted,
        playbackRate = Math.Clamp(settings.DefaultPlaybackRate, 0.5, 2.0),
        danmakuEnabled = settings.DanmakuEnabled,
        advancedDanmakuEnabled = settings.AdvancedDanmakuEnabled,
        danmakuOpacity = Math.Clamp(settings.DanmakuOpacity, 0.2, 1.0),
        danmakuScale = Math.Clamp(settings.DanmakuScale, 0.7, 1.4),
        danmakuSpeed = Math.Round(Math.Clamp(settings.DanmakuSpeed, 0.5, 2.0), 1),
        danmakuArea = Math.Clamp(settings.DanmakuAreaRatio, 0.2, 1.0),
        danmakuStroke = string.IsNullOrWhiteSpace(settings.DanmakuStroke) ? "heavy" : settings.DanmakuStroke,
        subtitleEnabled = settings.SubtitleEnabled,
        subtitleScale = Math.Round(Math.Clamp(settings.SubtitleScale, 0.7, 1.6), 1),
        subtitleBgOpacity = Math.Round(Math.Clamp(settings.SubtitleBgOpacity, 0.0, 0.95), 2),
        autoPlayNext = settings.AutoPlayNext,
        loopSingle = settings.LoopSingle,
        autoPlayCountdownSeconds = settings.AutoPlayCountdownSeconds
    };

    public void PushCurrentSettingsToPlayer()
    {
        var settings = _settingsProvider();
        PlayerSettingsPushed?.Invoke(new
        {
            type = "updateSettings",
            settings = BuildPlayerSettingsPayload(settings)
        });
    }

    public void SyncFromSettings()
    {
        var settings = _settingsProvider();
        _isSyncingSettings = true;
        try
        {
            AutoPlayNext = settings.AutoPlayNext;
        }
        finally
        {
            _isSyncingSettings = false;
        }
        PushCurrentSettingsToPlayer();
    }

    public void PushRelatedVideosToPlayer()
    {
        var currentBvid = Detail?.Bvid;
        var pageIdx = FindCurrentPageIndex();
        var epIdx = FindCurrentCollectionEpisodeIndex();

        var relatedPool = RelatedVideos
            .Where(v => !string.IsNullOrWhiteSpace(v.Bvid)
                        && !string.Equals(v.Bvid, currentBvid, StringComparison.OrdinalIgnoreCase))
            .ToList();

        object? nextItem = null;
        string? nextKind = null;
        string? nextBvid = null;

        // Priority 1: Next P / Bangumi episode
        if (Pages.Count > 1 && pageIdx >= 0 && pageIdx + 1 < Pages.Count)
        {
            var nextPage = Pages[pageIdx + 1];
            nextKind = "page";
            nextBvid = nextPage.Bvid;
            nextItem = new
            {
                kind = "page",
                badge = Detail?.IsBangumi == true
                    ? $"下一集 ({pageIdx + 2}/{Pages.Count})"
                    : $"下一P (P{pageIdx + 2}/{Pages.Count})",
                title = nextPage.DisplayTitle,
                subtitle = Detail?.Title ?? string.Empty,
                coverUrl = string.IsNullOrEmpty(Detail?.CoverUrl) ? null : _mediaServer.BuildProxyUrl(Detail.CoverUrl),
                durationText = nextPage.DurationText,
                bvid = nextPage.Bvid,
                cid = nextPage.Cid
            };
        }

        // Priority 2: Next episode inside the current UGC collection (合集内连播优先)
        if (nextItem is null && HasCollection && Detail is not null && epIdx >= 0 && epIdx + 1 < CollectionEpisodes.Count)
        {
            var nextEp = CollectionEpisodes[epIdx + 1];
            var cover = !string.IsNullOrEmpty(nextEp.CoverUrl) ? nextEp.CoverUrl : Detail.CoverUrl;
            nextKind = "collection";
            nextBvid = nextEp.Bvid;
            nextItem = new
            {
                kind = "collection",
                badge = $"合集下一集 ({epIdx + 2}/{CollectionEpisodes.Count})",
                title = nextEp.DisplayTitle,
                subtitle = string.IsNullOrWhiteSpace(CollectionTitle) ? "视频合集" : CollectionTitle,
                coverUrl = string.IsNullOrEmpty(cover) ? null : _mediaServer.BuildProxyUrl(cover),
                durationText = nextEp.DurationText,
                bvid = nextEp.Bvid,
                cid = nextEp.Cid
            };
        }

        // Priority 3: First related video only after multi-P & collection finish
        bool collectionFinished = HasCollection && epIdx >= 0 && epIdx == CollectionEpisodes.Count - 1;
        if (nextItem is null && relatedPool.Count > 0)
        {
            var first = relatedPool[0];
            nextKind = "related";
            nextBvid = first.Bvid;
            nextItem = new
            {
                kind = "related",
                badge = collectionFinished ? "合集已播完 · 相关推荐" : "即将播放 · 相关推荐",
                title = first.Title,
                subtitle = string.IsNullOrWhiteSpace(first.ViewCountText)
                    ? first.AuthorName
                    : $"{first.AuthorName} · {first.ViewCountText} 播放",
                coverUrl = string.IsNullOrEmpty(first.CoverUrl) ? null : _mediaServer.BuildProxyUrl(first.CoverUrl),
                durationText = first.DurationText,
                bvid = first.Bvid,
                cid = first.Cid
            };
        }

        // Build end-screen cards: prioritize remaining collection episodes before related recommendations
        var cards = new List<object>();
        var seenBvids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(currentBvid)) seenBvids.Add(currentBvid);

        int collectionCardCount = 0;
        if (HasCollection && Detail is not null && epIdx >= 0)
        {
            // Skip epIdx + 1 if it is already featured in the top nextItem banner
            int startEp = nextKind == "collection" ? epIdx + 2 : epIdx + 1;
            for (int i = startEp; i < CollectionEpisodes.Count && cards.Count < 6; i++)
            {
                var ep = CollectionEpisodes[i];
                var targetId = !string.IsNullOrWhiteSpace(ep.Bvid) ? ep.Bvid : (ep.Aid > 0 ? $"av{ep.Aid}" : string.Empty);
                if (string.IsNullOrWhiteSpace(targetId)) continue;
                seenBvids.Add(targetId);
                var cover = !string.IsNullOrEmpty(ep.CoverUrl) ? ep.CoverUrl : Detail.CoverUrl;
                cards.Add(new
                {
                    bvid = targetId,
                    cid = ep.Cid,
                    badge = $"合集 {i + 1}/{CollectionEpisodes.Count}",
                    title = ep.DisplayTitle,
                    authorName = string.IsNullOrWhiteSpace(CollectionTitle) ? "视频合集" : CollectionTitle,
                    coverUrl = string.IsNullOrEmpty(cover) ? null : _mediaServer.BuildProxyUrl(cover),
                    durationText = ep.DurationText,
                    viewCountText = string.Empty
                });
                collectionCardCount++;
            }
        }

        int relatedCardCount = 0;
        bool skipNextRelated = nextKind == "related" && relatedPool.Count > 6 && !string.IsNullOrWhiteSpace(nextBvid);
        foreach (var v in relatedPool)
        {
            if (cards.Count >= 6) break;
            if (skipNextRelated && string.Equals(v.Bvid, nextBvid, StringComparison.OrdinalIgnoreCase)) continue;
            if (!seenBvids.Add(v.Bvid)) continue;
            cards.Add(new
            {
                bvid = v.Bvid,
                cid = v.Cid,
                badge = string.Empty,
                title = v.Title,
                authorName = v.AuthorName,
                coverUrl = string.IsNullOrEmpty(v.CoverUrl) ? null : _mediaServer.BuildProxyUrl(v.CoverUrl),
                durationText = v.DurationText,
                viewCountText = v.ViewCountText
            });
            relatedCardCount++;
        }

        string sectionTitle = (collectionCardCount > 0, relatedCardCount > 0) switch
        {
            (true, false) => string.IsNullOrWhiteSpace(CollectionTitle) ? "合集后续内容" : $"合集后续 · {CollectionTitle}",
            (true, true) => "合集后续 · 相关推荐",
            _ => collectionFinished ? "合集已播完 · 相关推荐" : "接下来看什么 · 相关推荐"
        };

        RelatedVideosUpdated?.Invoke(new
        {
            type = "relatedVideos",
            sectionTitle,
            items = cards.ToArray(),
            nextItem
        });
    }

    private async Task LoadStreamForCurrentPageAsync(
        int preferredQuality,
        double startTime,
        CancellationToken ct,
        bool reloadDanmaku = true)
    {
        if (Detail is null || CurrentPage is null) return;

        int request = ++_streamRequest;
        PlayUrlInfo? playInfo = Detail.IsBangumi && CurrentPage.EpId > 0
            ? await _api.GetBangumiPlayUrlAsync(CurrentPage.EpId, CurrentPage.Cid, CurrentPage.Bvid, preferredQuality, ct)
            : await _api.GetPlayUrlAsync(Detail.Bvid, CurrentPage.Cid, preferredQuality, ct);
        if (request != _streamRequest || ct.IsCancellationRequested) return;
        if (playInfo is null)
        {
            StatusMessage = Detail.IsBangumi
                ? "无法获取该集播放流（该集可能需要大会员或受地区版权限制）。"
                : "无法获取播放流（可能需要登录大会员或该视频受地区限制）。";
            return;
        }
        StatusMessage = string.Empty;

        var targetQ = PickBestAvailableQuality(playInfo, preferredQuality);
        var bestVideoStream = playInfo.VideoStreams.FirstOrDefault(s => s.Id == targetQ && s.Width > 0 && s.Height > 0)
                              ?? playInfo.VideoStreams.FirstOrDefault(s => s.Width > 0 && s.Height > 0);
        if (bestVideoStream is not null
            && (CurrentPage.DimensionWidth <= 0 || CurrentPage.DimensionHeight <= 0)
            && (Detail.DimensionWidth <= 0 || Detail.DimensionHeight <= 0))
        {
            UpdateVideoDimensions(bestVideoStream.Width, bestVideoStream.Height);
        }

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
                settings = BuildPlayerSettingsPayload(settings)
            }
        };

        PlayerLoadRequested?.Invoke(payload);
        PushRelatedVideosToPlayer();

        if (reloadDanmaku)
        {
            var pageAid = Detail.IsBangumi && CurrentPage.Aid > 0 ? CurrentPage.Aid : Detail.Aid;
            var pageBvid = Detail.IsBangumi && !string.IsNullOrWhiteSpace(CurrentPage.Bvid) ? CurrentPage.Bvid : Detail.Bvid;
            _ = LoadDanmakuAsync(CurrentPage.Cid, CurrentPage.DurationSeconds > 0 ? CurrentPage.DurationSeconds : Detail.DurationSeconds, pageAid, ct);
            _ = LoadSubtitlesAsync(pageAid, pageBvid, CurrentPage.Cid, ct);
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

    private async Task LoadDanmakuAsync(long cid, int durationSec, long aid, CancellationToken ct)
    {
        try
        {
            var items = await _api.GetDanmakuAsync(cid, durationSec, aid, ct);
            if (ct.IsCancellationRequested || CurrentPage?.Cid != cid) return;

            Application.Current?.Dispatcher.Invoke(() =>
            {
                TotalDanmakuCount = items.Count;
                DanmakuList.Clear();
                foreach (var d in items.Take(600)) DanmakuList.Add(d);
            });

            var jsItems = items.Select(d => new
            {
                t = d.TimeSeconds,
                m = d.Mode,
                s = d.FontSize,
                c = d.HexColor,
                p = d.Pool,
                text = d.Content
            }).ToArray();

            DanmakuUpdated?.Invoke(new { type = "danmaku", items = jsItems });
        }
        catch
        {
            // Non-fatal
        }
    }

    private async Task LoadSubtitlesAsync(long aid, string bvid, long cid, CancellationToken ct)
    {
        try
        {
            var tracks = await _api.GetPlayerSubtitlesAsync(aid, bvid, cid, ct);
            if (ct.IsCancellationRequested || CurrentPage?.Cid != cid) return;

            var isLoggedIn = _userProvider()?.IsLogin == true;
            var jsTracks = tracks.Select(t => new
            {
                id = t.Id > 0 ? t.Id.ToString() : t.Lan,
                lan = t.Lan,
                lanDoc = t.LanDoc,
                subtitleUrl = t.SubtitleUrl,
                isAi = t.IsAi
            }).ToArray();

            SubtitlesUpdated?.Invoke(new { type = "subtitles", tracks = jsTracks, isLoggedIn });
        }
        catch
        {
            // Non-fatal
        }
    }

    public async Task SelectSubtitleTrackAsync(string trackId, string url)
    {
        var cid = CurrentPage?.Cid ?? 0;
        if (cid <= 0 || string.IsNullOrWhiteSpace(url)) return;
        try
        {
            var cues = await _api.GetSubtitleCuesAsync(url, _loadCts?.Token ?? CancellationToken.None);
            if (CurrentPage?.Cid != cid) return;
            var jsCues = cues.Select(c => new
            {
                from = c.From,
                to = c.To,
                location = c.Location,
                content = c.Content
            }).ToArray();
            SubtitlesUpdated?.Invoke(new { type = "subtitleCues", trackId, cues = jsCues });
        }
        catch
        {
            // Non-fatal
        }
    }

    private async Task LoadCommentsAsync(long aid, bool reset, CancellationToken ct)
    {
        if (_isLoadingComments && !reset) return;
        int request = ++_commentRequest;
        _isLoadingComments = true;
        try
        {
            if (reset) _commentPage = 1;
            var items = await _api.GetCommentsAsync(aid, mode: CommentSortMode, page: _commentPage, ct);
            if (ct.IsCancellationRequested || request != _commentRequest || Detail?.Aid != aid) return;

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
            if (request == _commentRequest) _isLoadingComments = false;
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
    public Task LoadMoreActiveCommentFeedAsync(string? region = null)
    {
        if (string.Equals(region, "side", StringComparison.OrdinalIgnoreCase) && ActiveSideTab != ModuleComments)
            return Task.CompletedTask;
        if (string.Equals(region, "bottom", StringComparison.OrdinalIgnoreCase) && ActiveBottomTab != ModuleComments)
            return Task.CompletedTask;
        return IsCommentThreadOpen ? LoadMoreThreadRepliesAsync() : LoadMoreCommentsAsync();
    }

    [RelayCommand]
    public void StartReplyToComment(CommentItem? target)
    {
        if (target is null) return;
        ReplyTargetComment = target;
        ActivateModule(ModuleComments);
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
        if (string.IsNullOrWhiteSpace(DanmakuInput)) return;
        var (ok, _) = await SendDanmakuFromPlayerAsync(DanmakuInput, null);
        if (ok) DanmakuInput = string.Empty;
    }

    public async Task<(bool Ok, string Message)> SendDanmakuFromPlayerAsync(string rawText, double? progressSec)
    {
        if (Detail is null || CurrentPage is null || IsSendingDanmaku)
            return (false, "当前视频尚未就绪");
        var text = (rawText ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(text))
            return (false, "弹幕内容不能为空");

        IsSendingDanmaku = true;
        try
        {
            var curSec = progressSec ?? CurrentTimeProvider?.Invoke() ?? 0;
            var (ok, msg) = await _api.SendDanmakuAsync(Detail.Aid, CurrentPage.Cid, text, (int)(Math.Max(0, curSec) * 1000));
            _notify(msg);
            if (ok)
            {
                LocalDanmakuAppended?.Invoke(text, "#FFFFFF");
                DanmakuList.Insert(0, new DanmakuItem
                {
                    TimeSeconds = curSec,
                    Content = text,
                    Color = 0xFFFFFF
                });
                TotalDanmakuCount++;
            }
            return (ok, msg);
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
            if (ct.IsCancellationRequested || Detail?.Bvid != bvid) return;
            Application.Current?.Dispatcher.Invoke(() =>
            {
                RelatedVideos.Clear();
                foreach (var v in items.Take(20)) RelatedVideos.Add(v);
                PushRelatedVideosToPlayer();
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
            settings.DefaultVolume = Math.Round(Math.Clamp(v.GetDouble(), 0.0, 1.0), 2);
            changed = true;
        }
        if (root.TryGetProperty("muted", out var mu) && mu.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            settings.DefaultMuted = mu.GetBoolean();
            changed = true;
        }
        if (root.TryGetProperty("playbackRate", out var r) && r.ValueKind == JsonValueKind.Number)
        {
            settings.DefaultPlaybackRate = Math.Clamp(r.GetDouble(), 0.5, 2.0);
            changed = true;
        }
        if (root.TryGetProperty("danmakuEnabled", out var de) && de.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            settings.DanmakuEnabled = de.GetBoolean();
            changed = true;
        }
        if (root.TryGetProperty("advancedDanmakuEnabled", out var ade) && ade.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            settings.AdvancedDanmakuEnabled = ade.GetBoolean();
            changed = true;
        }
        if (root.TryGetProperty("subtitleEnabled", out var se) && se.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            settings.SubtitleEnabled = se.GetBoolean();
            changed = true;
        }
        if (root.TryGetProperty("subtitleScale", out var ss) && ss.ValueKind == JsonValueKind.Number)
        {
            settings.SubtitleScale = Math.Round(Math.Clamp(ss.GetDouble(), 0.7, 1.6), 1);
            changed = true;
        }
        if (root.TryGetProperty("subtitleBgOpacity", out var sbo) && sbo.ValueKind == JsonValueKind.Number)
        {
            settings.SubtitleBgOpacity = Math.Round(Math.Clamp(sbo.GetDouble(), 0.0, 0.95), 2);
            changed = true;
        }
        if (root.TryGetProperty("danmakuOpacity", out var dop) && dop.ValueKind == JsonValueKind.Number)
        {
            settings.DanmakuOpacity = Math.Clamp(dop.GetDouble(), 0.2, 1.0);
            changed = true;
        }
        if (root.TryGetProperty("danmakuScale", out var ds) && ds.ValueKind == JsonValueKind.Number)
        {
            settings.DanmakuScale = Math.Clamp(ds.GetDouble(), 0.7, 1.4);
            changed = true;
        }
        if (root.TryGetProperty("danmakuSpeed", out var dspd) && dspd.ValueKind == JsonValueKind.Number)
        {
            settings.DanmakuSpeed = Math.Round(Math.Clamp(dspd.GetDouble(), 0.5, 2.0), 1);
            changed = true;
        }
        if (root.TryGetProperty("danmakuArea", out var da) && da.ValueKind == JsonValueKind.Number)
        {
            settings.DanmakuAreaRatio = Math.Clamp(da.GetDouble(), 0.2, 1.0);
            changed = true;
        }
        if (root.TryGetProperty("danmakuStroke", out var dst) && dst.ValueKind == JsonValueKind.String)
        {
            settings.DanmakuStroke = dst.GetString() ?? "heavy";
            changed = true;
        }
        if (root.TryGetProperty("loopSingle", out var ls) && ls.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            settings.LoopSingle = ls.GetBoolean();
            changed = true;
        }
        if (root.TryGetProperty("autoPlayNext", out var ap) && ap.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            var nextAuto = ap.GetBoolean();
            settings.AutoPlayNext = nextAuto;
            _isSyncingSettings = true;
            try
            {
                AutoPlayNext = nextAuto;
            }
            finally
            {
                _isSyncingSettings = false;
            }
            changed = true;
        }

        if (changed)
        {
            _saveSettings(settings);
            PlaybackSettingsChanged?.Invoke();
        }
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
        _streamRequest++;
        IsLoading = false;
        _loadCts?.Cancel();
        IsPlaying = false;
        StopRequested?.Invoke();
    }

    [RelayCommand]
    public void ToggleSidePanel() => IsSidePanelOpen = !IsSidePanelOpen;

    [RelayCommand]
    public void SwitchSideTab(string tab)
    {
        var key = NormalizeModuleKey(tab);
        if (SideTabs.Any(t => t.Key == key))
        {
            ActiveSideTab = key;
        }
        else if (BottomTabs.Any(t => t.Key == key))
        {
            ActiveBottomTab = key;
        }
        else
        {
            ActiveSideTab = key;
        }
    }

    [RelayCommand]
    public void SwitchBottomTab(string tab)
    {
        var key = NormalizeModuleKey(tab);
        if (BottomTabs.Any(t => t.Key == key))
        {
            ActiveBottomTab = key;
        }
    }

    public void ActivateModule(string moduleKey)
    {
        var key = NormalizeModuleKey(moduleKey);
        if (SideTabs.Any(t => t.Key == key))
        {
            if (!IsSidePanelOpen) IsSidePanelOpen = true;
            ActiveSideTab = key;
        }
        else if (BottomTabs.Any(t => t.Key == key))
        {
            ActiveBottomTab = key;
        }
    }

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
        var baseUrl = $"https://www.bilibili.com/video/{Detail.Bvid}";
        if (Pages.Count > 1 && CurrentPage is { Page: > 1 })
        {
            return $"{baseUrl}?p={CurrentPage.Page}";
        }
        return baseUrl;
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
        var timedUrl = sec > 0 ? $"{url}{(url.Contains('?') ? "&" : "?")}t={sec}" : url;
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
