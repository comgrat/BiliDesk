using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BiliDesk.Models;
using BiliDesk.ViewModels;

namespace BiliDesk.Views;

public partial class PlayerView : UserControl
{
    private PlayerViewModel? _boundVm;

    public PlayerView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
    }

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
            _boundVm.DanmakuUpdated -= OnDanmakuUpdated;
            _boundVm.LocalDanmakuAppended -= OnLocalDanmakuAppended;
            _boundVm.SeekRequested -= OnSeekRequested;
            _boundVm.FocusCommentBoxRequested -= OnFocusCommentBoxRequested;
            _boundVm.FocusThreadBoxRequested -= OnFocusThreadBoxRequested;
            _boundVm.TogglePlayRequested -= OnTogglePlayRequested;
            _boundVm.StopRequested -= OnStopRequested;
            _boundVm.CurrentTimeProvider = null;
        }

        _boundVm = e.NewValue as PlayerViewModel;
        if (_boundVm is not null)
        {
            _boundVm.PropertyChanged += OnBoundVmPropertyChanged;
            _boundVm.PlayerLoadRequested += OnPlayerLoadRequested;
            _boundVm.DanmakuUpdated += OnDanmakuUpdated;
            _boundVm.LocalDanmakuAppended += OnLocalDanmakuAppended;
            _boundVm.SeekRequested += OnSeekRequested;
            _boundVm.FocusCommentBoxRequested += OnFocusCommentBoxRequested;
            _boundVm.FocusThreadBoxRequested += OnFocusThreadBoxRequested;
            _boundVm.TogglePlayRequested += OnTogglePlayRequested;
            _boundVm.StopRequested += OnStopRequested;
            _boundVm.CurrentTimeProvider = () => PlayerHost.CurrentPlaybackSeconds;
        }

        PlayerHost.QualityChangeRequested -= OnQualityChangeRequested;
        PlayerHost.StreamExpiredRequested -= OnStreamExpiredRequested;
        PlayerHost.HeartbeatReported -= OnHeartbeatReported;
        PlayerHost.PlayStateChanged -= OnPlayStateChanged;
        PlayerHost.FullscreenToggleRequested -= OnFullscreenToggleRequested;
        PlayerHost.FullscreenExitRequested -= OnFullscreenExitRequested;
        PlayerHost.MiniPlayerToggleRequested -= OnMiniPlayerToggleRequested;
        PlayerHost.SidebarToggleRequested -= OnSidebarToggleRequested;
        PlayerHost.PlaybackEnded -= OnPlaybackEnded;
        PlayerHost.PlayerSettingsChanged -= OnPlayerSettingsChanged;

        PlayerHost.QualityChangeRequested += OnQualityChangeRequested;
        PlayerHost.StreamExpiredRequested += OnStreamExpiredRequested;
        PlayerHost.HeartbeatReported += OnHeartbeatReported;
        PlayerHost.PlayStateChanged += OnPlayStateChanged;
        PlayerHost.FullscreenToggleRequested += OnFullscreenToggleRequested;
        PlayerHost.FullscreenExitRequested += OnFullscreenExitRequested;
        PlayerHost.MiniPlayerToggleRequested += OnMiniPlayerToggleRequested;
        PlayerHost.SidebarToggleRequested += OnSidebarToggleRequested;
        PlayerHost.PlaybackEnded += OnPlaybackEnded;
        PlayerHost.PlayerSettingsChanged += OnPlayerSettingsChanged;
    }

    private void OnBoundVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerViewModel.Detail))
        {
            WatchScrollViewer.ScrollToTop();
        }
    }

    private void OnPlayerLoadRequested(object payload) => PlayerHost.SendMessage(payload);
    private void OnDanmakuUpdated(object payload) => PlayerHost.SendMessage(payload);
    private void OnLocalDanmakuAppended(string text, string color) => PlayerHost.AppendLocalDanmaku(text, color);
    private void OnSeekRequested(double seconds) => PlayerHost.SeekTo(seconds);
    private void OnFocusCommentBoxRequested()
    {
        CommentInputBox.BringIntoView();
        CommentInputBox.Focus();
    }
    private void OnFocusThreadBoxRequested()
    {
        ThreadInputBox.BringIntoView();
        ThreadInputBox.Focus();
    }
    private void OnTogglePlayRequested() => PlayerHost.TogglePlayPause();
    private void OnStopRequested() => PlayerHost.StopPlayback();
    private void OnPlayStateChanged(bool isPlaying)
    {
        if (_boundVm is not null) _boundVm.IsPlaying = isPlaying;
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
        if (_boundVm is not null)
        {
            _ = _boundVm.PlayNextPageIfAvailableAsync();
        }
    }

    private void OnPlayerSettingsChanged(System.Text.Json.JsonElement el) => _boundVm?.OnPlayerSettingsChanged(el);

    private void RelatedCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: VideoCard card }
            && Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            mainVm.OpenVideoCommand.Execute(card);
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

    private void DanmakuBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _boundVm?.SendDanmakuCommand.Execute(null);
        }
    }

    private void CommentBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _boundVm?.SendCommentCommand.Execute(null);
        }
    }

    private void ThreadCommentBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _boundVm?.SendThreadCommentCommand.Execute(null);
        }
    }

    private void CommentAuthor_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CommentItem item } && item.AuthorMid > 0
            && Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            _ = mainVm.OpenUserSpaceAsync(item.AuthorMid, item.AuthorName);
        }
    }
}
