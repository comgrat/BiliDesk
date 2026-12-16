using System.Windows;
using System.Windows.Controls;
using BiliDesk.Controls.Watch;
using BiliDesk.ViewModels;

namespace BiliDesk.Views;

public partial class PlayerView : UserControl
{
    private PlayerViewModel? _boundVm;

    private readonly WatchDescriptionModule _descriptionModule = new();
    private readonly WatchCommentsModule _commentsModule = new();
    private readonly WatchRelatedModule _relatedModule = new();
    private readonly WatchDanmakuModule _danmakuModule = new();
    private readonly WatchPlaylistModule _playlistModule = new();

    public PlayerView()
    {
        InitializeComponent();
        // Register CommentInputBox into PlayerView's namescope so shortcut/UI checks resolve it cleanly
        // regardless of whether comments are placed in Bottom or Side.
        RegisterName("CommentInputBox", _commentsModule.CommentInputBox);
        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
    }

    internal Controls.PlayerHostControl Host => PlayerHost;
    public void SetMiniMode(bool enabled) => PlayerHost.SetMiniMode(enabled);
    public void SetFullscreenMode(bool enabled) => PlayerHost.SetFullscreenMode(enabled);
    public void RefreshHostBounds() => PlayerHost.RefreshHostBounds();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            PlayerHost.ConfigureServerUrl(mainVm.MediaServer.PlayerPageUrl);
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_boundVm is not null)
        {
            _boundVm.PropertyChanged -= OnBoundVmPropertyChanged;
            _boundVm.PlayerLoadRequested -= OnPlayerLoadRequested;
            _boundVm.PlayerSettingsPushed -= OnPlayerSettingsPushed;
            _boundVm.RelatedVideosUpdated -= OnRelatedVideosUpdated;
            _boundVm.OpenVideoRequested -= OnOpenVideoRequested;
            _boundVm.DanmakuUpdated -= OnDanmakuUpdated;
            _boundVm.SubtitlesUpdated -= OnSubtitlesUpdated;
            _boundVm.LocalDanmakuAppended -= OnLocalDanmakuAppended;
            _boundVm.SeekRequested -= OnSeekRequested;
            _boundVm.FocusCommentBoxRequested -= OnFocusCommentBoxRequested;
            _boundVm.FocusThreadBoxRequested -= OnFocusThreadBoxRequested;
            _boundVm.TogglePlayRequested -= OnTogglePlayRequested;
            _boundVm.StopRequested -= OnStopRequested;
            _boundVm.LayoutPreferencesChanged -= SyncModuleHosts;
            _boundVm.ActivePlaylistItemChanged -= OnActivePlaylistItemChanged;
            _boundVm.CurrentTimeProvider = null;
        }

        _boundVm = e.NewValue as PlayerViewModel;
        if (_boundVm is not null)
        {
            _boundVm.PropertyChanged += OnBoundVmPropertyChanged;
            _boundVm.PlayerLoadRequested += OnPlayerLoadRequested;
            _boundVm.PlayerSettingsPushed += OnPlayerSettingsPushed;
            _boundVm.RelatedVideosUpdated += OnRelatedVideosUpdated;
            _boundVm.OpenVideoRequested += OnOpenVideoRequested;
            _boundVm.DanmakuUpdated += OnDanmakuUpdated;
            _boundVm.SubtitlesUpdated += OnSubtitlesUpdated;
            _boundVm.LocalDanmakuAppended += OnLocalDanmakuAppended;
            _boundVm.SeekRequested += OnSeekRequested;
            _boundVm.FocusCommentBoxRequested += OnFocusCommentBoxRequested;
            _boundVm.FocusThreadBoxRequested += OnFocusThreadBoxRequested;
            _boundVm.TogglePlayRequested += OnTogglePlayRequested;
            _boundVm.StopRequested += OnStopRequested;
            _boundVm.LayoutPreferencesChanged += SyncModuleHosts;
            _boundVm.ActivePlaylistItemChanged += OnActivePlaylistItemChanged;
            _boundVm.CurrentTimeProvider = () => PlayerHost.CurrentPlaybackSeconds;
            SyncModuleHosts();
        }

        PlayerHost.QualityChangeRequested -= OnQualityChangeRequested;
        PlayerHost.StreamExpiredRequested -= OnStreamExpiredRequested;
        PlayerHost.HeartbeatReported -= OnHeartbeatReported;
        PlayerHost.PlayStateChanged -= OnPlayStateChanged;
        PlayerHost.VideoDimensionsChanged -= OnVideoDimensionsChanged;
        PlayerHost.SendDanmakuRequested -= OnSendDanmakuRequested;
        PlayerHost.FullscreenToggleRequested -= OnFullscreenToggleRequested;
        PlayerHost.FullscreenExitRequested -= OnFullscreenExitRequested;
        PlayerHost.MiniPlayerToggleRequested -= OnMiniPlayerToggleRequested;
        PlayerHost.SidebarToggleRequested -= OnSidebarToggleRequested;
        PlayerHost.PlaybackEnded -= OnPlaybackEnded;
        PlayerHost.PlayVideoRequested -= OnPlayVideoRequested;
        PlayerHost.PlayNextRequested -= OnPlayNextRequested;
        PlayerHost.SubtitleTrackRequested -= OnSubtitleTrackRequested;
        PlayerHost.PlayerSettingsChanged -= OnPlayerSettingsChanged;

        PlayerHost.QualityChangeRequested += OnQualityChangeRequested;
        PlayerHost.StreamExpiredRequested += OnStreamExpiredRequested;
        PlayerHost.HeartbeatReported += OnHeartbeatReported;
        PlayerHost.PlayStateChanged += OnPlayStateChanged;
        PlayerHost.VideoDimensionsChanged += OnVideoDimensionsChanged;
        PlayerHost.SendDanmakuRequested += OnSendDanmakuRequested;
        PlayerHost.FullscreenToggleRequested += OnFullscreenToggleRequested;
        PlayerHost.FullscreenExitRequested += OnFullscreenExitRequested;
        PlayerHost.MiniPlayerToggleRequested += OnMiniPlayerToggleRequested;
        PlayerHost.SidebarToggleRequested += OnSidebarToggleRequested;
        PlayerHost.PlaybackEnded += OnPlaybackEnded;
        PlayerHost.PlayVideoRequested += OnPlayVideoRequested;
        PlayerHost.PlayNextRequested += OnPlayNextRequested;
        PlayerHost.SubtitleTrackRequested += OnSubtitleTrackRequested;
        PlayerHost.PlayerSettingsChanged += OnPlayerSettingsChanged;
    }

    private UIElement? ResolveModule(string? key) => key switch
    {
        PlayerViewModel.ModuleDescription => _descriptionModule,
        PlayerViewModel.ModuleComments => _commentsModule,
        PlayerViewModel.ModuleRelated => _relatedModule,
        PlayerViewModel.ModuleDanmaku => _danmakuModule,
        PlayerViewModel.ModulePlaylist => _playlistModule,
        _ => null
    };

    private void SyncModuleHosts()
    {
        if (_boundVm is null) return;

        UIElement? wantBottomDesc = _boundVm.IsDescriptionInBottom ? _descriptionModule : null;
        UIElement? wantBottomFeed = ResolveModule(_boundVm.ActiveBottomTab);
        UIElement? wantSide = ResolveModule(_boundVm.ActiveSideTab);

        if (ReferenceEquals(wantBottomFeed, wantBottomDesc)) wantBottomFeed = null;
        if (ReferenceEquals(wantSide, wantBottomDesc) || ReferenceEquals(wantSide, wantBottomFeed)) wantSide = null;

        // Pass 1: detach moved modules before re-attaching so no element ever has two logical parents.
        if (!ReferenceEquals(BottomDescriptionSlot.Content, wantBottomDesc)) BottomDescriptionSlot.Content = null;
        if (!ReferenceEquals(BottomFeedSlot.Content, wantBottomFeed)) BottomFeedSlot.Content = null;
        if (!ReferenceEquals(SideModuleSlot.Content, wantSide)) SideModuleSlot.Content = null;

        // Pass 2: mount into target slots.
        if (!ReferenceEquals(BottomDescriptionSlot.Content, wantBottomDesc)) BottomDescriptionSlot.Content = wantBottomDesc;
        if (!ReferenceEquals(BottomFeedSlot.Content, wantBottomFeed)) BottomFeedSlot.Content = wantBottomFeed;
        if (!ReferenceEquals(SideModuleSlot.Content, wantSide)) SideModuleSlot.Content = wantSide;
    }

    private void ScrollActivePlaylistIntoView(bool? preferCollection = null)
    {
        if (_boundVm is null || !_boundVm.HasPlaylist) return;
        if (ReferenceEquals(SideModuleSlot.Content, _playlistModule))
        {
            _playlistModule.ScrollCurrentIntoView(SideScrollViewer, preferCollection);
        }
        else if (ReferenceEquals(BottomFeedSlot.Content, _playlistModule))
        {
            _playlistModule.ScrollCurrentIntoView(WatchScrollViewer, preferCollection);
        }
    }

    private void OnActivePlaylistItemChanged(bool preferCollection)
    {
        ScrollActivePlaylistIntoView(preferCollection);
    }

    private void OnBoundVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerViewModel.Detail))
        {
            if (_boundVm?.ActiveBottomTab != PlayerViewModel.ModulePlaylist)
                WatchScrollViewer.ScrollToTop();
            if (_boundVm?.ActiveSideTab != PlayerViewModel.ModulePlaylist)
                SideScrollViewer.ScrollToTop();
            ScrollActivePlaylistIntoView(_boundVm?.HasCollection == true && _boundVm?.HasMultiplePages != true);
        }
        else if (e.PropertyName is nameof(PlayerViewModel.ActiveSideTab)
                 or nameof(PlayerViewModel.ActiveBottomTab)
                 or nameof(PlayerViewModel.IsDescriptionInBottom))
        {
            SyncModuleHosts();
            if (e.PropertyName == nameof(PlayerViewModel.ActiveSideTab))
            {
                if (_boundVm?.ActiveSideTab == PlayerViewModel.ModulePlaylist)
                    ScrollActivePlaylistIntoView();
                else
                    SideScrollViewer.ScrollToTop();
            }
            else if (e.PropertyName == nameof(PlayerViewModel.ActiveBottomTab)
                     && _boundVm?.ActiveBottomTab == PlayerViewModel.ModulePlaylist)
            {
                ScrollActivePlaylistIntoView();
            }
        }
    }

    private void OnPlayerLoadRequested(object payload)
    {
        PlayerHost.SendMessage(payload);
        if (_boundVm != null) PlayerHost.SendMessage(_boundVm.BuildPlaylistNavigation());
    }
    private void OnPlayerSettingsPushed(object payload) => PlayerHost.SendMessageIfReady(payload);
    private void OnRelatedVideosUpdated(object payload) => PlayerHost.SendMessage(payload);
    private void OnOpenVideoRequested(string bvid, long? cid) => OnPlayVideoRequested(bvid, cid);
    private void OnDanmakuUpdated(object payload) => PlayerHost.SendMessage(payload);
    private void OnSubtitlesUpdated(object payload) => PlayerHost.SendMessage(payload);
    private void OnLocalDanmakuAppended(string text, string color) => PlayerHost.AppendLocalDanmaku(text, color);
    private void OnSeekRequested(double seconds) => PlayerHost.SeekTo(seconds);
    private void OnFocusCommentBoxRequested() => _commentsModule.FocusCommentBox();
    private void OnFocusThreadBoxRequested() => _commentsModule.FocusThreadBox();
    private void OnTogglePlayRequested() => PlayerHost.TogglePlayPause();
    private void OnStopRequested() => PlayerHost.StopPlayback();

    private void OnPlayStateChanged(bool isPlaying)
    {
        if (_boundVm is not null) _boundVm.IsPlaying = isPlaying;
    }

    private void OnVideoDimensionsChanged(int width, int height)
    {
        _boundVm?.UpdateVideoDimensions(width, height);
    }

    private async void OnSendDanmakuRequested(string text, int requestId, double currentTime)
    {
        if (_boundVm is null)
        {
            PlayerHost.SendDanmakuResult(requestId, false, "播放器未就绪");
            return;
        }
        var (ok, msg) = await _boundVm.SendDanmakuFromPlayerAsync(text, currentTime);
        PlayerHost.SendDanmakuResult(requestId, ok, msg);
    }

    private void OnQualityChangeRequested(int qualityId, double currentTime)
    {
        if (_boundVm is not null)
        {
            _ = _boundVm.SwitchQualityAsync(qualityId, currentTime);
        }
    }

    private void OnStreamExpiredRequested(double currentTime)
    {
        if (_boundVm is not null)
        {
            _ = _boundVm.RefreshStreamAtAsync(currentTime);
        }
    }

    private void OnHeartbeatReported(int playedSeconds)
    {
        if (_boundVm is not null)
        {
            _ = _boundVm.ReportHeartbeatAsync(playedSeconds);
        }
    }

    private void OnFullscreenToggleRequested()
    {
        if (Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            mainVm.ToggleFullscreen();
        }
    }

    private void OnFullscreenExitRequested()
    {
        if (Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            if (mainVm.ClosePlayerDrawer()) return;
            if (mainVm.IsFullscreen) mainVm.ExitFullscreen();
            else if (mainVm.IsMiniPlayer) mainVm.ExitMiniPlayer();
        }
    }

    private void OnMiniPlayerToggleRequested()
    {
        if (Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            mainVm.ToggleMiniPlayer();
        }
    }

    private void OnSidebarToggleRequested() => _boundVm?.ToggleSidePanel();

    private void OnPlaybackEnded()
    {
        // End-screen overlay inside PlayerHost coordinates auto-play countdown and emits playNext/playVideo.
    }

    private void OnPlayNextRequested()
    {
        if (_boundVm is not null)
        {
            _ = _boundVm.PlayNextPageIfAvailableAsync();
        }
    }

    private void OnPlayVideoRequested(string bvid, long? cid)
    {
        if (string.IsNullOrWhiteSpace(bvid)) return;
        if (Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            _ = mainVm.PlayFromPlayerAsync(bvid, cid);
        }
    }

    private void OnPlayerSettingsChanged(System.Text.Json.JsonElement el) => _boundVm?.OnPlayerSettingsChanged(el);

    private void OnSubtitleTrackRequested(string trackId, string url, string lan)
    {
        if (_boundVm is not null)
        {
            _ = _boundVm.SelectSubtitleTrackAsync(trackId, url);
        }
    }

    private void OwnerChip_Click(object sender, RoutedEventArgs e)
    {
        if (_boundVm?.Detail is { OwnerMid: > 0 } d
            && Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            _ = mainVm.OpenUserSpaceAsync(d.OwnerMid, d.OwnerName);
        }
    }
}
