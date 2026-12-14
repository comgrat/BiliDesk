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
    private readonly Stack<string> _navBackStack = new();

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
    public bool ShowVideoSurface => ActiveSection == "player" || (ShowNowPlayingBar && ActiveMediaKind == "video");
    public bool ShowLiveSurface => ActiveSection == "liveplayer" || (ShowNowPlayingBar && IsNowPlayingLive);
    public bool NowPlayingIsPlaying => ActiveMediaKind == "live" ? LivePlayerVm.IsPlaying : PlayerVm.IsPlaying;
    public string NowPlayingTitle => ActiveMediaKind == "live"
        ? (LivePlayerVm.Detail?.Title ?? "正在直播")
        : (PlayerVm.Detail?.Title ?? "正在播放");
    public string NowPlayingSubtitle => ActiveMediaKind == "live"
        ? $"{LivePlayerVm.Detail?.AnchorName} · 房间 {LivePlayerVm.Detail?.RoomId}"
        : (PlayerVm.Detail?.IsBangumi == true
            ? $"{PlayerVm.CurrentPage?.DisplayTitle} · {PlayerVm.Detail.TypeName}"
            : $"{PlayerVm.Detail?.OwnerName} · {PlayerVm.Detail?.Bvid}");
    public string NowPlayingCover => ActiveMediaKind == "live"
        ? (LivePlayerVm.Detail?.CoverUrl ?? string.Empty)
        : (PlayerVm.Detail?.CoverUrl ?? string.Empty);

    public string ActiveMiniTitle => ActiveSection == "liveplayer"
        ? (LivePlayerVm.Detail?.Title ?? "BiliDesk 直播小窗")
        : (PlayerVm.Detail?.Title ?? "BiliDesk 置顶小窗");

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
            if (e.PropertyName is nameof(PlayerViewModel.IsPlaying) or nameof(PlayerViewModel.Detail) or nameof(PlayerViewModel.CurrentPage))
            {
                RaiseNowPlayingProperties();
            }
        };
        LivePlayerVm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(LivePlayerViewModel.IsPlaying) or nameof(LivePlayerViewModel.Detail))
            {
                RaiseNowPlayingProperties();
            }
        };
    }

    private void RaiseNowPlayingProperties()
    {
        RaiseSurfaceProperties();
        OnPropertyChanged(nameof(IsNowPlayingLive));
        OnPropertyChanged(nameof(NowPlayingIsPlaying));
        OnPropertyChanged(nameof(NowPlayingTitle));
        OnPropertyChanged(nameof(NowPlayingSubtitle));
        OnPropertyChanged(nameof(NowPlayingCover));
        OnPropertyChanged(nameof(ActiveMiniTitle));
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

    [RelayCommand]
    public async Task NavigateAsync(string section)
    {
        ExitWindowModesForNavigation();

        if (ActiveSection != section && ActiveSection is not ("player" or "liveplayer"))
        {
            _navBackStack.Push(ActiveSection);
            CanGoBack = _navBackStack.Count > 0;
        }

        ActiveSection = section;

        switch (section)
        {
            case "home":
                await HomeVm.EnsureLoadedAsync();
                break;
            case "popular":
                ActiveSection = "home";
                await HomeVm.SwitchFeedTabAsync("popular");
                break;
            case "dynamic":
                await DynamicVm.EnsureLoadedAsync();
                break;
            case "live":
                await LiveVm.EnsureLoadedAsync();
                break;
            case "bangumi":
                await BangumiVm.EnsureLoadedAsync();
                break;
            case "watchlater":
                await LibraryVm.OpenTabAsync("watchlater");
                break;
            case "history":
                await LibraryVm.OpenTabAsync("history");
                break;
            case "favorites":
                await LibraryVm.OpenTabAsync("favorites");
                break;
        }
    }

    [RelayCommand]
    public void GoBack()
    {
        ExitWindowModesForNavigation();

        if (_navBackStack.Count > 0)
        {
            ActiveSection = _navBackStack.Pop();
            CanGoBack = _navBackStack.Count > 0;
        }
        else
        {
            ActiveSection = "home";
            CanGoBack = false;
        }
    }

    [RelayCommand]
    public async Task SubmitSearchAsync()
    {
        var text = SearchInput.Trim();
        if (string.IsNullOrEmpty(text)) return;

        // Instant live room open if user pasted live.bilibili.com/12345 or live:12345
        var liveRoomId = BiliApiService.TryExtractLiveRoomId(text);
        if (liveRoomId.HasValue)
        {
            await OpenLiveRoomByIdAsync(liveRoomId.Value);
            return;
        }

        // Instant bangumi open if user pasted ss12345 / ep12345 / bangumi/play/...
        var bangumiId = BiliApiService.TryExtractBangumiId(text);
        if (bangumiId.HasValue)
        {
            await OpenBangumiByIdAsync(bangumiId.Value.SeasonId, bangumiId.Value.EpId);
            return;
        }

        var resolved = await _api.ResolveVideoIdentifierAsync(text);
        if (!string.IsNullOrEmpty(resolved))
        {
            await OpenVideoByIdAsync(resolved);
            return;
        }

        ExitWindowModesForNavigation();

        if (ActiveSection != "search" && ActiveSection is not ("player" or "liveplayer"))
        {
            _navBackStack.Push(ActiveSection);
            CanGoBack = _navBackStack.Count > 0;
        }

        ActiveSection = "search";
        await SearchVm.SearchAsync(text);
    }

    [RelayCommand]
    public async Task OpenVideoAsync(VideoCard? card)
    {
        if (card is null || string.IsNullOrWhiteSpace(card.Bvid)) return;
        await OpenVideoByIdAsync(card.Bvid, card.Cid > 0 ? card.Cid : null);
    }

    public async Task OpenVideoByIdAsync(string bvidOrAid, long? cid = null)
    {
        if (ActiveSection is not ("player" or "liveplayer"))
        {
            _navBackStack.Push(ActiveSection);
            CanGoBack = _navBackStack.Count > 0;
        }

        // If the exact same video is already playing in background, resume it instantly with ZERO reload!
        if (ActiveMediaKind == "video"
            && PlayerVm.Detail is not null
            && string.Equals(PlayerVm.Detail.Bvid, bvidOrAid, StringComparison.OrdinalIgnoreCase)
            && (!cid.HasValue || PlayerVm.CurrentPage?.Cid == cid.Value))
        {
            ActiveSection = "player";
            return;
        }

        if (ActiveMediaKind == "live")
        {
            LivePlayerVm.Stop();
        }

        ActiveSection = "player";
        ActiveMediaKind = "video";
        LibraryVm.InvalidateHistory();
        await PlayerVm.LoadVideoAsync(bvidOrAid, cid);
        RaiseNowPlayingProperties();
    }

    [RelayCommand]
    public async Task OpenBangumiAsync(BangumiCard? card)
    {
        if (card is null || (card.SeasonId <= 0 && card.EpisodeId <= 0)) return;
        await OpenBangumiByIdAsync(
            card.SeasonId > 0 ? card.SeasonId : null,
            card.EpisodeId > 0 ? card.EpisodeId : null);
    }

    public async Task OpenBangumiByIdAsync(long? seasonId, long? epId = null)
    {
        if (seasonId is not > 0 && epId is not > 0) return;

        if (ActiveSection is not ("player" or "liveplayer"))
        {
            _navBackStack.Push(ActiveSection);
            CanGoBack = _navBackStack.Count > 0;
        }

        // Instant zero-reload resume if this exact bangumi season/episode is already playing in background
        if (ActiveMediaKind == "video"
            && PlayerVm.Detail is { IsBangumi: true } d
            && ((seasonId is > 0 && d.SeasonId == seasonId.Value) || (epId is > 0 && PlayerVm.CurrentPage?.EpId == epId.Value))
            && (epId is not > 0 || PlayerVm.CurrentPage?.EpId == epId.Value))
        {
            ActiveSection = "player";
            return;
        }

        if (ActiveMediaKind == "live")
        {
            LivePlayerVm.Stop();
        }

        ActiveSection = "player";
        ActiveMediaKind = "video";
        LibraryVm.InvalidateHistory();
        await PlayerVm.LoadBangumiAsync(seasonId, epId);
        RaiseNowPlayingProperties();
    }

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

    public async Task OpenLiveRoomByIdAsync(long roomId)
    {
        if (roomId <= 0) return;
        if (ActiveSection is not ("player" or "liveplayer"))
        {
            _navBackStack.Push(ActiveSection);
            CanGoBack = _navBackStack.Count > 0;
        }

        // If the exact same live room is already streaming in background, resume instantly with ZERO reload!
        if (ActiveMediaKind == "live"
            && LivePlayerVm.Detail is not null
            && (LivePlayerVm.Detail.RoomId == roomId || LivePlayerVm.Detail.ShortId == roomId))
        {
            ActiveSection = "liveplayer";
            return;
        }

        if (ActiveMediaKind == "video")
        {
            PlayerVm.Stop();
        }

        ActiveSection = "liveplayer";
        ActiveMediaKind = "live";
        await LivePlayerVm.LoadRoomAsync(roomId);
        RaiseNowPlayingProperties();
    }

    [RelayCommand]
    public void TogglePreviewSide() => PreviewOnLeft = !PreviewOnLeft;

    [RelayCommand]
    public void ReturnToActivePlayer()
    {
        if (ActiveMediaKind == "none") return;
        if (ActiveSection is not ("player" or "liveplayer"))
        {
            _navBackStack.Push(ActiveSection);
            CanGoBack = _navBackStack.Count > 0;
        }
        ActiveSection = ActiveMediaKind == "live" ? "liveplayer" : "player";
    }

    [RelayCommand]
    public void ToggleNowPlayingPause()
    {
        if (ActiveMediaKind == "live") LivePlayerVm.TogglePlayPause();
        else if (ActiveMediaKind == "video") PlayerVm.TogglePlayPause();
    }

    [RelayCommand]
    public void OpenNowPlayingMiniPlayer()
    {
        if (ActiveMediaKind == "none") return;
        ActiveSection = ActiveMediaKind == "live" ? "liveplayer" : "player";
        if (!IsMiniPlayer) ToggleMiniPlayer();
    }

    [RelayCommand]
    public void CloseBackgroundMedia()
    {
        if (ActiveMediaKind == "live") LivePlayerVm.Stop();
        else if (ActiveMediaKind == "video") PlayerVm.Stop();
        ActiveMediaKind = "none";
        ShowToast("已停止后台播放");
    }

    public async Task OpenUserSpaceAsync(long mid, string? fallbackName = null)
    {
        if (mid <= 0) return;

        ExitWindowModesForNavigation();

        if (ActiveSection != "space" && ActiveSection is not ("player" or "liveplayer"))
        {
            _navBackStack.Push(ActiveSection);
            CanGoBack = _navBackStack.Count > 0;
        }

        ActiveSection = "space";
        await UserSpaceVm.LoadSpaceAsync(mid, fallbackName);
    }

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

    public void ToggleFullscreen()
    {
        if (ShowNowPlayingBar) ReturnToActivePlayer();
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
        if (ShowNowPlayingBar) ReturnToActivePlayer();
        if (ActiveSection is not ("player" or "liveplayer")) return;
        if (IsFullscreen) ExitFullscreen();
        IsMiniPlayer = !IsMiniPlayer;
        OnPropertyChanged(nameof(ActiveMiniTitle));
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
