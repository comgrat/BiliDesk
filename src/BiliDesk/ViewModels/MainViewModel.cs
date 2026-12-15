using System.Windows;
using BiliDesk.Models;
using BiliDesk.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliDesk.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly BiliApiService _api;
    private readonly CredentialStore _store;
    private readonly LocalMediaServer _mediaServer;
    private readonly ExternalAuthService _externalAuth;
    private readonly ThemeService _themeService;
    private readonly AppSettings _settings;
    private readonly NavigationHistory _history = new();
    private NavigationEntry? _currentMedia;
    private int _searchRequest;

    private CancellationTokenSource? _toastCts;

    [ObservableProperty] private string _activeSection = "home"; // home | dynamic | live | search | watchlater | history | favorites | player | liveplayer | space | settings
    [ObservableProperty] private string _activeMediaKind = "none"; // none | video | live
    [ObservableProperty] private bool _isSidebarCollapsed;
    [ObservableProperty] private bool _isFullscreen;
    [ObservableProperty] private bool _isMiniPlayer;
    [ObservableProperty] private bool _previewOnLeft;
    [ObservableProperty] private string _searchInput = string.Empty;
    [ObservableProperty] private UserNavInfo? _currentUser;
    [ObservableProperty] private bool _isLoggedIn;
    [ObservableProperty] private string _toastMessage = string.Empty;
    [ObservableProperty] private bool _isToastVisible;
    [ObservableProperty] private bool _canGoBack;
    [ObservableProperty] private bool _canGoForward;
    public string BackHint => HistoryHint("后退", "←", _history.BackTitle);
    public string ForwardHint => HistoryHint("前进", "→", _history.ForwardTitle);
    public bool IsPlayerPage => ActiveSection is "player" or "liveplayer";

    public HomeViewModel HomeVm { get; }
    public DynamicViewModel DynamicVm { get; }
    public LiveViewModel LiveVm { get; }
    public BangumiViewModel BangumiVm { get; }
    public SearchViewModel SearchVm { get; }
    public LibraryViewModel LibraryVm { get; }
    public PlayerViewModel PlayerVm { get; }
    public LivePlayerViewModel LivePlayerVm { get; }
    public UserSpaceViewModel UserSpaceVm { get; }
    public SettingsViewModel SettingsVm { get; }

    public BiliApiService Api => _api;
    public ExternalAuthService ExternalAuth => _externalAuth;
    public CredentialStore Store => _store;
    public LocalMediaServer MediaServer => _mediaServer;
    public ThemeService ThemeService => _themeService;

    public double SidebarWidth => IsSidebarCollapsed ? 68 : 212;
    public bool IsLibrarySection => ActiveSection is "watchlater" or "history" or "favorites";
    public bool IsChromeHidden => IsFullscreen || IsMiniPlayer;
    public bool ShowLogoutButton => IsLoggedIn && !IsSidebarCollapsed;
    public bool ShowNowPlayingBar => ActiveMediaKind != "none"
        && ActiveSection is not ("player" or "liveplayer")
        && !IsChromeHidden;
    public bool IsNowPlayingLive => ActiveMediaKind == "live";
    public bool HidePlayerChrome => IsChromeHidden || ShowNowPlayingBar;
    public bool ShowVideoSurface => IsPlayerPage ? ActiveSection == "player" : ActiveMediaKind == "video";
    public bool ShowLiveSurface => IsPlayerPage ? ActiveSection == "liveplayer" : IsNowPlayingLive;
    public string NowPlayingTitle
    {
        get
        {
            if (IsNowPlayingLive) return LivePlayerVm.Detail?.Title ?? "直播间";
            var title = PlayerVm.Detail?.Title ?? "视频";
            return PlayerVm.Pages.Count > 1 && PlayerVm.CurrentPage is { } page
                ? $"{title} · {page.DisplayTitle}"
                : title;
        }
    }

    public string UserDisplayName => IsLoggedIn && CurrentUser is not null ? CurrentUser.UserName : "点击登录 B 站";
    public string UserSubLabel => IsLoggedIn && CurrentUser is not null
        ? (CurrentUser.IsVip && !string.IsNullOrEmpty(CurrentUser.VipLabel)
            ? $"LV{CurrentUser.Level} · {CurrentUser.VipLabel}"
            : $"LV{CurrentUser.Level} · 硬币 {CurrentUser.Coins:0.#}")
        : "扫码秒登 / 官方网页直登";
    public string AccountCardToolTip => IsLoggedIn
        ? "进入我的个人主页"
        : "点击登录 B 站账号";
    public bool IsViewingMySpace => ActiveSection == "space"
        && IsLoggedIn
        && CurrentUser is { Mid: > 0 }
        && UserSpaceVm.CurrentMid == CurrentUser.Mid;

    public event Action? LoginDialogRequested;
    public event Action<string>? PlayerToastRequested;
    public event Action<bool>? FullscreenChanged;
    public event Action<bool>? MiniPlayerChanged;

    public MainViewModel(
        BiliApiService api,
        CredentialStore store,
        LocalMediaServer mediaServer,
        ExternalAuthService externalAuth,
        ThemeService themeService,
        AppSettings settings)
    {
        _api = api;
        _store = store;
        _mediaServer = mediaServer;
        _externalAuth = externalAuth;
        _themeService = themeService;
        _settings = settings;
        _isSidebarCollapsed = settings.SidebarCollapsed;

        HomeVm = new HomeViewModel(api, () => _settings, store.AppDataDirectory);
        DynamicVm = new DynamicViewModel(api, () => IsLoggedIn);
        LiveVm = new LiveViewModel(api, () => IsLoggedIn);
        BangumiVm = new BangumiViewModel(api, () => CurrentUser);
        SearchVm = new SearchViewModel(api);
        LibraryVm = new LibraryViewModel(api, () => CurrentUser);
        PlayerVm = new PlayerViewModel(api, mediaServer, () => _settings, _store.SaveSettings, () => CurrentUser, ShowToast);
        LivePlayerVm = new LivePlayerViewModel(api, mediaServer, () => _settings, _store.SaveSettings, () => CurrentUser, ShowToast);
        UserSpaceVm = new UserSpaceViewModel(api, () => CurrentUser, ShowToast);
        SettingsVm = new SettingsViewModel(
            settings,
            store,
            themeService,
            HomeVm.ReapplyFilters,
            preferredSideTab => PlayerVm.RefreshLayoutPreferences(false, preferredSideTab),
            ShowToast,
            () =>
            {
                PlayerVm.SyncFromSettings();
                LivePlayerVm.PushCurrentSettingsToPlayer();
            });

        PlayerVm.PlaybackSettingsChanged += () =>
        {
            SettingsVm.SyncFromSettings();
            LivePlayerVm.PushCurrentSettingsToPlayer();
        };
        LivePlayerVm.PlaybackSettingsChanged += () =>
        {
            SettingsVm.SyncFromSettings();
            PlayerVm.SyncFromSettings();
        };
        PlayerVm.CollectionVideoRequested = PlayFromPlayerAsync;
        PlayerVm.EpisodeChanging += epId =>
        {
            if (IsPlayerPage && PlayerVm.Detail is { IsBangumi: true } series)
                RecordNavigation(new SeriesEntry(series.SeasonId, epId));
        };
        PlayerVm.BangumiFollowChanged += () => BangumiVm.InvalidateMyFollowCaches();

        UserSpaceVm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(UserSpaceViewModel.CurrentMid))
            {
                OnPropertyChanged(nameof(IsViewingMySpace));
            }
        };

        PlayerVm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PlayerViewModel.CurrentPage) &&
                PlayerVm.Detail is { } detail && PlayerVm.CurrentPage is { } page)
            {
                SetCurrentMedia(detail.IsBangumi
                    ? new SeriesEntry(detail.SeasonId, page.EpId)
                    : new VideoEntry(detail.Bvid, page.Cid));
            }
            if (e.PropertyName is nameof(PlayerViewModel.Detail) or nameof(PlayerViewModel.CurrentPage))
            {
                RaiseNowPlayingProperties();
            }
        };
        LivePlayerVm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LivePlayerViewModel.Detail) && LivePlayerVm.Detail is { } room)
                SetCurrentMedia(new LiveEntry(room.RoomId));
            if (e.PropertyName is nameof(LivePlayerViewModel.Detail))
            {
                RaiseNowPlayingProperties();
            }
        };
    }

    private void SetCurrentMedia(NavigationEntry entry)
    {
        if (!IsPlayerPage)
        {
            _history.UpdatePreview(_currentMedia, entry, NowPlayingTitle);
            UpdateHistoryButtons();
        }
        _currentMedia = entry;
    }

    private void RaiseNowPlayingProperties()
    {
        RaiseSurfaceProperties();
        OnPropertyChanged(nameof(IsNowPlayingLive));
        OnPropertyChanged(nameof(NowPlayingTitle));
    }

    private void RaiseSurfaceProperties()
    {
        OnPropertyChanged(nameof(ShowNowPlayingBar));
        OnPropertyChanged(nameof(HidePlayerChrome));
        OnPropertyChanged(nameof(ShowVideoSurface));
        OnPropertyChanged(nameof(ShowLiveSurface));
    }

    partial void OnActiveMediaKindChanged(string value) => RaiseNowPlayingProperties();

    partial void OnActiveSectionChanged(string value)
    {
        OnPropertyChanged(nameof(IsLibrarySection));
        OnPropertyChanged(nameof(IsPlayerPage));
        OnPropertyChanged(nameof(IsViewingMySpace));
        RaiseNowPlayingProperties();
    }

    partial void OnIsFullscreenChanged(bool value)
    {
        OnPropertyChanged(nameof(IsChromeHidden));
        RaiseSurfaceProperties();
    }

    partial void OnIsMiniPlayerChanged(bool value)
    {
        OnPropertyChanged(nameof(IsChromeHidden));
        RaiseSurfaceProperties();
    }

    partial void OnIsSidebarCollapsedChanged(bool value)
    {
        _settings.SidebarCollapsed = value;
        _store.SaveSettings(_settings);
        OnPropertyChanged(nameof(SidebarWidth));
        OnPropertyChanged(nameof(ShowLogoutButton));
    }

    partial void OnCurrentUserChanged(UserNavInfo? value)
    {
        IsLoggedIn = value?.IsLogin == true;
        OnPropertyChanged(nameof(UserDisplayName));
        OnPropertyChanged(nameof(UserSubLabel));
        OnPropertyChanged(nameof(AccountCardToolTip));
        OnPropertyChanged(nameof(ShowLogoutButton));
        OnPropertyChanged(nameof(IsViewingMySpace));
        UserSpaceVm.RefreshSelfState();
    }

    public async Task InitializeAsync()
    {
        var saved = _store.LoadSession();
        if (saved is not null)
        {
            _api.ApplySession(saved);
        }

        try
        {
            var nav = await _api.GetNavAsync();
            CurrentUser = nav.IsLogin ? nav : null;
        }
        catch
        {
            CurrentUser = null;
        }

        await HomeVm.EnsureLoadedAsync();
    }

    [RelayCommand]
    public void ToggleSidebar() => IsSidebarCollapsed = !IsSidebarCollapsed;

    private void ExitWindowModesForNavigation()
    {
        // Keep video/live playback alive in the background! Only restore normal window chrome if in fullscreen/mini mode.
        ExitFullscreen();
        ExitMiniPlayer();
    }

    private BrowseEntry BrowseState(string section) => section switch
    {
        "home" => new("home", HomeVm.ActiveFeedTab),
        "popular" => new("home", "popular"),
        "live" => new(section, LiveVm.ActiveTab, Filter: LiveVm.SelectedAreaId),
        "bangumi" => new(section, BangumiVm.ActiveTab, Filter: BangumiVm.ActiveTab switch
        {
            "timeline" => BangumiVm.TimelineType,
            "popular" => BangumiVm.PopularSeasonType,
            _ => BangumiVm.FollowStatusFilter
        }),
        "search" => new(section, SearchVm.SortOrder, SearchVm.Keyword),
        "space" => new(section, UserSpaceVm.SortOrder, Mid: UserSpaceVm.CurrentMid),
        _ => new(section)
    };

    // Snapshot the actual tab/part when leaving. A part change only edits the
    // current video entry, while a new video or series episode creates a visit.
    private NavigationEntry CurrentEntry => IsPlayerPage
        ? _currentMedia ?? new BrowseEntry("home")
        : BrowseState(ActiveSection);

    private static string HistoryHint(string verb, string arrow, string? title) =>
        string.IsNullOrWhiteSpace(title) ? $"{verb} (Alt+{arrow})" : $"{verb}到「{title}」 (Alt+{arrow})";

    private string CurrentTitle => ActiveSection switch
    {
        "player" or "liveplayer" => NowPlayingTitle,
        "search" => $"搜索 · {SearchVm.Keyword}",
        "space" => UserSpaceVm.Profile?.Name is { Length: > 0 } name ? $"{name}的空间" : "个人空间",
        "settings" => "偏好设置",
        "dynamic" => "关注动态",
        "live" => "正在直播",
        "bangumi" => "追番追剧",
        "watchlater" => "稍后再看",
        "history" => "观看历史",
        "favorites" => "我的收藏夹",
        _ => "首页推荐"
    };

    private void UpdateHistoryButtons()
    {
        CanGoBack = _history.CanGoBack;
        CanGoForward = _history.CanGoForward;
        OnPropertyChanged(nameof(BackHint));
        OnPropertyChanged(nameof(ForwardHint));
    }

    private void RecordNavigation(NavigationEntry next)
    {
        _searchRequest++;
        _history.Visit(CurrentEntry, next, CurrentTitle);
        UpdateHistoryButtons();
    }

    [RelayCommand]
    public Task NavigateAsync(string section) => OpenBrowseAsync(BrowseState(section));

    private async Task OpenBrowseAsync(BrowseEntry next, bool recordHistory = true, string? fallbackName = null)
    {
        ExitWindowModesForNavigation();
        if (recordHistory) RecordNavigation(next);
        ActiveSection = next.Section;

        switch (next.Section)
        {
            case "home":
                if (next.Tab != null && next.Tab != HomeVm.ActiveFeedTab)
                    await HomeVm.SwitchFeedTabAsync(next.Tab);
                else if (recordHistory) await HomeVm.EnsureLoadedAsync();
                break;
            case "dynamic":
                if (recordHistory) await DynamicVm.EnsureLoadedAsync();
                break;
            case "live":
                LiveVm.SelectedAreaId = next.Filter;
                LiveVm.ActiveTab = next.Tab ?? "discover";
                await LiveVm.EnsureLoadedAsync();
                break;
            case "bangumi":
                if (next.Tab != null && next.Tab != BangumiVm.ActiveTab)
                {
                    if (next.Tab == "timeline") BangumiVm.TimelineType = next.Filter;
                    else if (next.Tab == "popular") BangumiVm.PopularSeasonType = next.Filter;
                    else BangumiVm.FollowStatusFilter = next.Filter;
                    await BangumiVm.SwitchTabAsync(next.Tab);
                }
                else if (next.Filter != BrowseState("bangumi").Filter)
                {
                    var filter = next.Filter.ToString();
                    await (next.Tab switch
                    {
                        "timeline" => BangumiVm.SelectTimelineTypeAsync(filter),
                        "popular" => BangumiVm.SelectPopularTypeAsync(filter),
                        _ => BangumiVm.SelectFollowStatusAsync(filter)
                    });
                }
                else await BangumiVm.EnsureLoadedAsync();
                break;
            case "watchlater":
            case "history":
            case "favorites":
                await LibraryVm.OpenTabAsync(next.Section);
                break;
            case "search":
                SearchInput = next.Keyword;
                if (recordHistory || next.Keyword != SearchVm.Keyword || next.Tab != SearchVm.SortOrder)
                {
                    SearchVm.SortOrder = next.Tab ?? "totalrank";
                    await SearchVm.SearchAsync(next.Keyword);
                }
                break;
            case "space":
                if (recordHistory || next.Mid != UserSpaceVm.CurrentMid || next.Tab != UserSpaceVm.SortOrder)
                    await UserSpaceVm.LoadSpaceAsync(next.Mid, fallbackName, next.Tab ?? "pubdate");
                break;
        }
    }

    [RelayCommand]
    public Task GoBackAsync() => RestoreEntryAsync(_history.Back(CurrentEntry, CurrentTitle));

    [RelayCommand]
    public Task GoForwardAsync() => RestoreEntryAsync(_history.Forward(CurrentEntry, CurrentTitle));

    private Task RestoreEntryAsync(NavigationEntry? entry)
    {
        UpdateHistoryButtons();
        if (entry == null) return Task.CompletedTask;
        _searchRequest++;
        return entry is BrowseEntry browse
            ? OpenBrowseAsync(browse, recordHistory: false)
            : OpenMediaAsync(entry, recordHistory: false);
    }

    [RelayCommand]
    public Task MinimizePlayerAsync()
    {
        if (!IsPlayerPage) return Task.CompletedTask;
        PreviewOnLeft = false;
        return RestoreEntryAsync(_history.Collapse(CurrentEntry, CurrentTitle));
    }

    [RelayCommand]
    public async Task SubmitSearchAsync()
    {
        var text = SearchInput.Trim();
        if (string.IsNullOrEmpty(text)) return;

        var request = ++_searchRequest;
        var resolved = await _api.ResolveInputAsync(text);
        if (request != _searchRequest) return;

        if (resolved is not null)
        {
            switch (resolved.Kind)
            {
                case "live" when resolved.RoomId is > 0:
                    await OpenLiveRoomByIdAsync(resolved.RoomId.Value);
                    return;
                case "bangumi" when resolved.SeasonId is > 0 || resolved.EpId is > 0:
                    await OpenBangumiByIdAsync(resolved.SeasonId, resolved.EpId);
                    return;
                case "video" when !string.IsNullOrEmpty(resolved.BvidOrAid):
                    await OpenVideoByIdAsync(resolved.BvidOrAid, resolved.Cid, resolved.Page);
                    return;
                case "space" when resolved.Mid is > 0:
                    await OpenUserSpaceAsync(resolved.Mid.Value);
                    return;
            }
        }

        await OpenBrowseAsync(new BrowseEntry("search", SearchVm.SortOrder, text));
    }

    [RelayCommand]
    public async Task OpenVideoAsync(VideoCard? card)
    {
        if (card is null || string.IsNullOrWhiteSpace(card.Bvid)) return;
        await OpenVideoByIdAsync(card.Bvid, card.Cid > 0 ? card.Cid : null);
    }

    // Commands from the player can also arrive while it floats above a list.
    public Task PlayFromPlayerAsync(string bvid, long? cid) =>
        OpenMediaAsync(new VideoEntry(bvid, cid), background: !IsPlayerPage && ActiveMediaKind == "video");

    public Task OpenVideoByIdAsync(string bvidOrAid, long? cid = null, int? page = null) =>
        OpenMediaAsync(new VideoEntry(bvidOrAid, cid, page));

    [RelayCommand]
    public async Task OpenBangumiAsync(BangumiCard? card)
    {
        if (card is null || (card.SeasonId <= 0 && card.EpisodeId <= 0)) return;
        await OpenBangumiByIdAsync(
            card.SeasonId > 0 ? card.SeasonId : null,
            card.EpisodeId > 0 ? card.EpisodeId : null);
    }

    public Task OpenBangumiByIdAsync(long? seasonId, long? epId = null) =>
        seasonId is > 0 || epId is > 0 ? OpenMediaAsync(new SeriesEntry(seasonId, epId)) : Task.CompletedTask;

    [RelayCommand]
    public void BangumiCardCopyLink(BangumiCard? card)
    {
        if (card is null) return;
        var url = card.EpisodeId > 0
            ? $"https://www.bilibili.com/bangumi/play/ep{card.EpisodeId}"
            : $"https://www.bilibili.com/bangumi/play/ss{card.SeasonId}";
        Clipboard.SetText(url);
        ShowToast($"已复制番剧链接：{(card.EpisodeId > 0 ? $"ep{card.EpisodeId}" : $"ss{card.SeasonId}")}");
    }

    [RelayCommand]
    public void BangumiCardOpenInBrowser(BangumiCard? card)
    {
        if (card is null) return;
        var url = card.EpisodeId > 0
            ? $"https://www.bilibili.com/bangumi/play/ep{card.EpisodeId}"
            : $"https://www.bilibili.com/bangumi/play/ss{card.SeasonId}";
        ExternalAuthService.OpenInExternalBrowser(url);
    }

    [RelayCommand]
    public async Task OpenLiveRoomAsync(LiveRoomCard? card)
    {
        if (card is null || card.RoomId <= 0) return;
        await OpenLiveRoomByIdAsync(card.RoomId);
    }

    public Task OpenLiveRoomByIdAsync(long roomId) =>
        roomId > 0 ? OpenMediaAsync(new LiveEntry(roomId)) : Task.CompletedTask;

    private async Task OpenMediaAsync(NavigationEntry next, bool recordHistory = true, bool background = false)
    {
        var current = _currentMedia;
        if (next is VideoEntry target && current is VideoEntry loaded &&
            PlayerVm.Detail is { Aid: > 0 } detail && detail.Bvid == loaded.Bvid &&
            target.Bvid.Equals($"av{detail.Aid}", StringComparison.OrdinalIgnoreCase))
            next = target with { Bvid = loaded.Bvid };
        var resume = ActiveMediaKind != "none" && (current, next) switch
        {
            (VideoEntry a, VideoEntry b) => a.SameVideo(b)
                && (b.Cid is not > 0 || a.Cid == b.Cid)
                && (b.Page is not > 0 || PlayerVm.CurrentPage?.Page == b.Page),
            (SeriesEntry a, SeriesEntry b) => b.EpId is > 0 ? a.EpId == b.EpId : a.SeasonId == b.SeasonId,
            (LiveEntry a, LiveEntry b) => a.RoomId == b.RoomId ||
                (LivePlayerVm.Detail?.RoomId == a.RoomId && LivePlayerVm.Detail.ShortId == b.RoomId),
            _ => false
        };
        // A failed request may have no matching stream. Let a retry fetch it.
        if (resume && (next is LiveEntry
            ? !LivePlayerVm.IsLoading && !string.IsNullOrEmpty(LivePlayerVm.StatusMessage)
            : !PlayerVm.IsLoading && !string.IsNullOrEmpty(PlayerVm.StatusMessage)))
            resume = false;
        if (resume) next = current!;
        if (!background)
        {
            if (recordHistory) RecordNavigation(next);
            ActiveSection = next is LiveEntry ? "liveplayer" : "player";
        }
        if (resume) return;

        if (next is LiveEntry room)
        {
            if (ActiveMediaKind == "video") PlayerVm.Stop();
            ActiveMediaKind = "live";
            _currentMedia = next;
            await LivePlayerVm.LoadRoomAsync(room.RoomId);
        }
        else
        {
            if (ActiveMediaKind == "live") LivePlayerVm.Stop();
            ActiveMediaKind = "video";
            if (background)
            {
                _history.UpdatePreview(current, next, "正在加载…");
                UpdateHistoryButtons();
            }
            _currentMedia = next;
            LibraryVm.InvalidateHistory();
            switch (next)
            {
                case VideoEntry video:
                    if (current is VideoEntry previous && previous.SameVideo(video) &&
                        PlayerVm.Detail?.Bvid == video.Bvid)
                    {
                        var part = video.Cid is > 0
                            ? PlayerVm.Pages.FirstOrDefault(p => p.Cid == video.Cid)
                            : video.Page is > 0
                                ? PlayerVm.Pages.FirstOrDefault(p => p.Page == video.Page)
                                  ?? (video.Page.Value <= PlayerVm.Pages.Count ? PlayerVm.Pages[video.Page.Value - 1] : null)
                                : null;
                        if (part is not null && PlayerVm.CurrentPage?.Cid != part.Cid)
                        {
                            await PlayerVm.RestorePageAsync(part);
                            break;
                        }
                    }
                    await PlayerVm.LoadVideoAsync(video.Bvid, video.Cid, video.Page);
                    break;
                case SeriesEntry series:
                    if (current is SeriesEntry && PlayerVm.Detail?.IsBangumi == true && PlayerVm.CurrentPage?.EpId != series.EpId &&
                        PlayerVm.Pages.FirstOrDefault(p => p.EpId == series.EpId) is { } ep)
                        await PlayerVm.RestorePageAsync(ep);
                    else await PlayerVm.LoadBangumiAsync(series.SeasonId, series.EpId);
                    break;
            }
        }
        RaiseNowPlayingProperties();
    }

    [RelayCommand]
    public void TogglePreviewSide() => PreviewOnLeft = !PreviewOnLeft;

    [RelayCommand]
    public void ReturnToActivePlayer()
    {
        if (ActiveMediaKind == "none") return;
        if (_currentMedia is not null) RecordNavigation(_currentMedia);
        ActiveSection = ActiveMediaKind == "live" ? "liveplayer" : "player";
    }

    [RelayCommand]
    public void ToggleNowPlayingPause()
    {
        if (ActiveMediaKind == "live") LivePlayerVm.TogglePlayPause();
        else if (ActiveMediaKind == "video") PlayerVm.TogglePlayPause();
    }

    [RelayCommand]
    public void CloseBackgroundMedia()
    {
        if (ActiveMediaKind == "live") LivePlayerVm.Stop();
        else if (ActiveMediaKind == "video") PlayerVm.Stop();
        _currentMedia = null;
        ActiveMediaKind = "none";
        ShowToast("已停止后台播放");
    }

    public Task OpenUserSpaceAsync(long mid, string? fallbackName = null) =>
        mid > 0 ? OpenBrowseAsync(new BrowseEntry("space", "pubdate", Mid: mid), fallbackName: fallbackName)
                : Task.CompletedTask;

    [RelayCommand]
    public async Task HandleAccountCardClickAsync()
    {
        if (IsLoggedIn && CurrentUser is { Mid: > 0 })
        {
            await OpenUserSpaceAsync(CurrentUser.Mid, CurrentUser.UserName);
        }
        else
        {
            OpenLoginDialog();
        }
    }

    [RelayCommand]
    public void OpenLoginDialog() => LoginDialogRequested?.Invoke();

    public async Task OnLoginSuccessAsync(UserNavInfo nav)
    {
        var wasViewingSelfSpace = IsViewingMySpace;
        CurrentUser = nav;
        ShowToast($"已登录：{nav.UserName}");
        HomeVm.InvalidateAllCaches();
        DynamicVm.InvalidateCache();
        LiveVm.InvalidateAllCaches();
        BangumiVm.InvalidateAllCaches();
        LibraryVm.InvalidateAll();
        UserSpaceVm.InvalidateCache();

        await HomeVm.RefreshAsync();
        if (ActiveSection == "dynamic") await DynamicVm.RefreshAsync();
        if (ActiveSection == "live") await LiveVm.RefreshAsync();
        if (ActiveSection == "bangumi") await BangumiVm.RefreshAsync();
        if (IsLibrarySection) await LibraryVm.RefreshAsync();
        if (wasViewingSelfSpace && nav.Mid > 0) await UserSpaceVm.LoadSpaceAsync(nav.Mid, nav.UserName);
        if (ActiveMediaKind == "video") await PlayerVm.RefreshRelationStatusAsync();
        if (ActiveMediaKind == "live") await LivePlayerVm.RefreshAfterLoginAsync();
    }

    [RelayCommand]
    public async Task LogoutAsync()
    {
        _externalAuth.CancelAllAttempts();
        _api.ClearCookies();
        _store.ClearSession();
        CurrentUser = null;
        ShowToast("已退出登录");

        HomeVm.InvalidateAllCaches();
        DynamicVm.InvalidateCache();
        LiveVm.InvalidateAllCaches();
        BangumiVm.InvalidateAllCaches();
        LibraryVm.InvalidateAll();
        UserSpaceVm.InvalidateCache();
        await HomeVm.RefreshAsync();
    }

    [RelayCommand]
    public void CycleTheme()
    {
        var next = _settings.ThemeMode switch
        {
            AppThemeMode.Dark => AppThemeMode.Light,
            AppThemeMode.Light => AppThemeMode.System,
            _ => AppThemeMode.Dark
        };
        SettingsVm.SelectedTheme = next;
        ShowToast(next switch
        {
            AppThemeMode.Dark => "已切换：深色剧场风",
            AppThemeMode.Light => "已切换：清爽浅色风",
            _ => "已切换：跟随 Windows 系统"
        });
    }

    [RelayCommand]
    public async Task CardAddWatchLaterAsync(VideoCard? card)
    {
        if (card is null) return;
        var (ok, msg) = await _api.AddWatchLaterAsync(card.Bvid);
        if (ok) LibraryVm.InvalidateWatchLater();
        ShowToast(msg);
    }

    [RelayCommand]
    public async Task CardOpenAuthorSpaceAsync(VideoCard? card)
    {
        if (card is null || card.AuthorMid <= 0) return;
        await OpenUserSpaceAsync(card.AuthorMid, card.AuthorName);
    }

    [RelayCommand]
    public void CardCopyBvid(VideoCard? card)
    {
        if (card is null) return;
        Clipboard.SetText($"https://www.bilibili.com/video/{card.Bvid}");
        ShowToast($"已复制：{card.Bvid}");
    }

    [RelayCommand]
    public void CardOpenInBrowser(VideoCard? card)
    {
        if (card is null) return;
        ExternalAuthService.OpenInExternalBrowser($"https://www.bilibili.com/video/{card.Bvid}");
    }

    [RelayCommand]
    public void CardBlockAuthor(VideoCard? card)
    {
        if (card is null || string.IsNullOrWhiteSpace(card.AuthorName)) return;
        SettingsVm.BlockAuthorFromCard(card.AuthorName);
    }

    [RelayCommand]
    public async Task LiveCardOpenAnchorSpaceAsync(LiveRoomCard? card)
    {
        if (card is null || card.Uid <= 0) return;
        await OpenUserSpaceAsync(card.Uid, card.AnchorName);
    }

    [RelayCommand]
    public void LiveCardCopyLink(LiveRoomCard? card)
    {
        if (card is null) return;
        Clipboard.SetText($"https://live.bilibili.com/{card.RoomId}");
        ShowToast($"已复制直播间链接：{card.RoomId}");
    }

    [RelayCommand]
    public void LiveCardOpenInBrowser(LiveRoomCard? card)
    {
        if (card is null) return;
        ExternalAuthService.OpenInExternalBrowser($"https://live.bilibili.com/{card.RoomId}");
    }

    public bool ClosePlayerDrawer()
    {
        if (IsNowPlayingLive)
        {
            if (!LivePlayerVm.IsSharePanelOpen) return false;
            LivePlayerVm.CloseSharePanel();
        }
        else
        {
            if (!PlayerVm.IsSharePanelOpen && !PlayerVm.IsFavoritePickerOpen) return false;
            PlayerVm.CloseSharePanel();
            PlayerVm.CloseFavoritePicker();
        }
        return true;
    }

    public void ExecutePlayerAction(string action)
    {
        System.Windows.Input.ICommand? command = (IsNowPlayingLive, action) switch
        {
            (false, "like") => PlayerVm.ToggleLikeCommand,
            (false, "triple") => PlayerVm.TripleCommand,
            (false, "coin") => PlayerVm.CoinCommand,
            (false, "favorite") => PlayerVm.OpenFavoritePickerCommand,
            (false, "share") => PlayerVm.ToggleSharePanelCommand,
            (false, "follow") => PlayerVm.ToggleFollowOwnerCommand,
            (true, "follow") => LivePlayerVm.ToggleFollowAnchorCommand,
            (true, "share") => LivePlayerVm.ToggleSharePanelCommand,
            _ => null
        };
        if (command?.CanExecute(null) != true) return;
        if (action is "share" or "favorite")
        {
            ExitWindowModesForNavigation();
            if (ShowNowPlayingBar) ReturnToActivePlayer();
        }
        command.Execute(null);
    }

    public void ToggleFullscreen()
    {
        if (IsMiniPlayer) ExitMiniPlayer();
        IsFullscreen = !IsFullscreen;
        FullscreenChanged?.Invoke(IsFullscreen);
    }

    public void ExitFullscreen()
    {
        if (!IsFullscreen) return;
        IsFullscreen = false;
        FullscreenChanged?.Invoke(false);
    }

    [RelayCommand]
    public void ToggleMiniPlayer()
    {
        if (!IsPlayerPage && ActiveMediaKind == "none") return;
        if (IsFullscreen) ExitFullscreen();
        IsMiniPlayer = !IsMiniPlayer;
        MiniPlayerChanged?.Invoke(IsMiniPlayer);
    }

    public void ExitMiniPlayer()
    {
        if (!IsMiniPlayer) return;
        IsMiniPlayer = false;
        MiniPlayerChanged?.Invoke(false);
    }

    public void ShowToast(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        Application.Current?.Dispatcher.Invoke(() =>
        {
            // The native WebView2 window covers WPF toasts in fullscreen and mini mode.
            if (IsChromeHidden && PlayerToastRequested != null)
            {
                PlayerToastRequested(message);
                return;
            }
            ToastMessage = message;
            IsToastVisible = true;
            _toastCts?.Cancel();
            _toastCts = new CancellationTokenSource();
            var ct = _toastCts.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(2600, ct);
                    Application.Current?.Dispatcher.Invoke(() => IsToastVisible = false);
                }
                catch
                {
                    // Superseded
                }
            }, ct);
        });
    }
}
