using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BiliDesk.ViewModels;

namespace BiliDesk.Views;

public partial class LivePlayerView : UserControl
{
    private LivePlayerViewModel? _boundVm;

    public LivePlayerView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
    }

    internal Controls.PlayerHostControl Host => LivePlayerHost;
    public void SetMiniMode(bool enabled) => LivePlayerHost.SetMiniMode(enabled);
    public void SetFullscreenMode(bool enabled) => LivePlayerHost.SetFullscreenMode(enabled);
    public void RefreshHostBounds() => LivePlayerHost.RefreshHostBounds();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            LivePlayerHost.ConfigureServerUrl(mainVm.MediaServer.PlayerPageUrl);
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_boundVm is not null)
        {
            _boundVm.PropertyChanged -= OnBoundVmPropertyChanged;
            _boundVm.LiveLoadRequested -= OnLiveLoadRequested;
            _boundVm.PlayerSettingsPushed -= OnPlayerSettingsPushed;
            _boundVm.LiveDanmakuPushed -= OnLiveDanmakuPushed;
            _boundVm.ChatAppended -= OnChatAppended;
            _boundVm.TogglePlayRequested -= OnTogglePlayRequested;
            _boundVm.StopRequested -= OnStopRequested;
        }

        _boundVm = e.NewValue as LivePlayerViewModel;
        if (_boundVm is not null)
        {
            _boundVm.PropertyChanged += OnBoundVmPropertyChanged;
            _boundVm.LiveLoadRequested += OnLiveLoadRequested;
            _boundVm.PlayerSettingsPushed += OnPlayerSettingsPushed;
            _boundVm.LiveDanmakuPushed += OnLiveDanmakuPushed;
            _boundVm.ChatAppended += OnChatAppended;
            _boundVm.TogglePlayRequested += OnTogglePlayRequested;
            _boundVm.StopRequested += OnStopRequested;
        }

        LivePlayerHost.QualityChangeRequested -= OnQualityChangeRequested;
        LivePlayerHost.PlayStateChanged -= OnPlayStateChanged;
        LivePlayerHost.VideoDimensionsChanged -= OnVideoDimensionsChanged;
        LivePlayerHost.SendDanmakuRequested -= OnSendDanmakuRequested;
        LivePlayerHost.FullscreenToggleRequested -= OnFullscreenToggleRequested;
        LivePlayerHost.FullscreenExitRequested -= OnFullscreenExitRequested;
        LivePlayerHost.MiniPlayerToggleRequested -= OnMiniPlayerToggleRequested;
        LivePlayerHost.ReloadLiveRequested -= OnReloadLiveRequested;
        LivePlayerHost.SidebarToggleRequested -= OnSidebarToggleRequested;
        LivePlayerHost.PlayerSettingsChanged -= OnPlayerSettingsChanged;

        LivePlayerHost.QualityChangeRequested += OnQualityChangeRequested;
        LivePlayerHost.PlayStateChanged += OnPlayStateChanged;
        LivePlayerHost.VideoDimensionsChanged += OnVideoDimensionsChanged;
        LivePlayerHost.SendDanmakuRequested += OnSendDanmakuRequested;
        LivePlayerHost.FullscreenToggleRequested += OnFullscreenToggleRequested;
        LivePlayerHost.FullscreenExitRequested += OnFullscreenExitRequested;
        LivePlayerHost.MiniPlayerToggleRequested += OnMiniPlayerToggleRequested;
        LivePlayerHost.ReloadLiveRequested += OnReloadLiveRequested;
        LivePlayerHost.SidebarToggleRequested += OnSidebarToggleRequested;
        LivePlayerHost.PlayerSettingsChanged += OnPlayerSettingsChanged;
    }

    private void OnBoundVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LivePlayerViewModel.Detail))
        {
            LiveBelowScrollViewer.ScrollToTop();
        }
    }

    private void OnLiveLoadRequested(object payload)
    {
        LivePlayerHost.SendMessage(payload);
        LivePlayerHost.SendMessage(new { type = "playlistNav", visible = false });
    }
    private void OnPlayerSettingsPushed(object payload) => LivePlayerHost.SendMessageIfReady(payload);
    private void OnLiveDanmakuPushed(string text, string color, bool isSelf) => LivePlayerHost.PushLiveDanmaku(text, color, isSelf);
    private void OnTogglePlayRequested() => LivePlayerHost.TogglePlayPause();
    private void OnStopRequested() => LivePlayerHost.StopPlayback();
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
            LivePlayerHost.SendDanmakuResult(requestId, false, "直播间未就绪");
            return;
        }
        var (ok, msg) = await _boundVm.SendChatFromPlayerAsync(text);
        LivePlayerHost.SendDanmakuResult(requestId, ok, msg);
    }

    private void OnChatAppended()
    {
        // Auto-scroll only when user is already near the bottom of chat,
        // deferred until layout measures the newly added item.
        bool nearBottom = ChatScroll.ScrollableHeight <= 0 || ChatScroll.VerticalOffset >= ChatScroll.ScrollableHeight - 80;
        if (nearBottom)
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                ChatScroll.ScrollToEnd();
            });
        }
    }

    private void OnQualityChangeRequested(int qualityId, double currentTime)
    {
        if (_boundVm is not null) _ = _boundVm.SwitchQualityAsync(qualityId);
    }

    private void OnReloadLiveRequested()
    {
        if (_boundVm is not null) _ = _boundVm.ReloadStreamAsync();
    }

    private void OnFullscreenToggleRequested()
    {
        if (Window.GetWindow(this)?.DataContext is MainViewModel mainVm) mainVm.ToggleFullscreen();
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
        if (Window.GetWindow(this)?.DataContext is MainViewModel mainVm) mainVm.ToggleMiniPlayer();
    }

    private void OnSidebarToggleRequested() => _boundVm?.ToggleChatPanel();

    private void OnPlayerSettingsChanged(System.Text.Json.JsonElement el) => _boundVm?.OnPlayerSettingsChanged(el);

    private void AnchorChip_Click(object sender, RoutedEventArgs e)
    {
        if (_boundVm?.Detail is { Uid: > 0 } d
            && Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            _ = mainVm.OpenUserSpaceAsync(d.Uid, d.AnchorName);
        }
    }

    private void ChatBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _boundVm?.SendChatCommand.Execute(null);
        }
    }
}
