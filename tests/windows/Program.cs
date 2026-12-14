using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BiliDesk.Controls;
using BiliDesk.Models;
using BiliDesk.Services;
using BiliDesk.ViewModels;
using BiliDesk.Views;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        // Keep WPF image and feed caches isolated, including for local runs.
        AppContext.SetData("BiliDesk.DataRoot", Path.Combine(AppContext.BaseDirectory, "test-data"));

        // Use WPF resources without running App.OnStartup or showing a window.
        // Loaded would start authentication, network requests and WebView2.
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "ThemeDark", "Icons", "Controls" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri($"/BiliDesk;component/Styles/{name}.xaml", UriKind.Relative)
            });

        using var api = new BiliApiService();
        using var media = new LocalMediaServer();
        var store = new CredentialStore();
        var vm = new MainViewModel(api, store, media, new ExternalAuthService(api, store, media),
            new ThemeService(), new AppSettings());
        var window = new MainWindow(vm) { Left = 0, Top = 0 };
        var surface = (Grid)window.FindName("PlaybackSurface");
        var video = (PlayerView)window.FindName("PlayerViewControl");
        var live = (LivePlayerView)window.FindName("LivePlayerViewControl");
        var header = surface.Children.OfType<Border>().Single();
        var size = new Size(window.Width, window.Height);
        window.ApplyTemplate();

        void Layout()
        {
            // Resolve ancestor bindings and lay out the content offscreen.
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            var root = (FrameworkElement)window.Content;
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            Check(!window.IsLoaded, "The test must never activate the app window");
        }

        void CheckSurface(string kind, string section, UserControl active, UserControl inactive, string hostName)
        {
            var host = (PlayerHostControl)active.FindName(hostName);
            vm.ActiveMediaKind = kind;
            vm.ActiveSection = section;
            Layout();
            Check(!vm.ShowNowPlayingBar && !vm.HidePlayerChrome, "Foreground controls visible");
            Check(active.Visibility == Visibility.Visible && inactive.Visibility == Visibility.Collapsed,
                $"Only the {kind} surface is visible");
            Check(double.IsNaN(surface.Width) && header.Visibility == Visibility.Collapsed, "Foreground expands");
            if (kind == "video") CheckShortcuts(video, vm);

            foreach (var list in new[] { "home", "search", "settings" })
            {
                vm.ActiveSection = list;
                Layout();
                Check(vm.ShowNowPlayingBar && vm.HidePlayerChrome, $"Preview in {list}");
                Check(active.Visibility == Visibility.Visible && inactive.Visibility == Visibility.Collapsed,
                    $"Keep {kind} visible in {list}");
                Check(surface.Width == 320 && surface.Height == 212 &&
                    header.Visibility == Visibility.Visible && header.ActualHeight == 32, "Preview header");
                Check(host.RenderSize == new Size(320, 180), $"Expected 320x180 preview, got {host.RenderSize}");
                Check(surface.VerticalAlignment == VerticalAlignment.Bottom, "Preview aligned to bottom");
                var left = vm.PreviewOnLeft;
                vm.TogglePreviewSideCommand.Execute(null);
                Layout();
                Check(vm.PreviewOnLeft != left && surface.HorizontalAlignment ==
                    (left ? HorizontalAlignment.Right : HorizontalAlignment.Left), "Preview changes sides");
                vm.ReturnToActivePlayerCommand.Execute(null);
                Layout();
                Check(vm.ActiveSection == section && !vm.ShowNowPlayingBar && !vm.HidePlayerChrome,
                    "Return to the full player");
                Check(double.IsNaN(surface.Width) && host.ActualWidth > 320 && host.ActualHeight > 180,
                    "Restore foreground dimensions");
                Check(ReferenceEquals(host, active.FindName(hostName)) && surface.Children.Contains(active),
                    "Preserve the original host and controls");
            }
            vm.ActiveSection = "home";
            vm.CloseBackgroundMediaCommand.Execute(null);
            Layout();
            Check(vm.ActiveMediaKind == "none" && !vm.ShowNowPlayingBar && !vm.HidePlayerChrome &&
                active.Visibility == Visibility.Collapsed && inactive.Visibility == Visibility.Collapsed,
                "Closing playback removes the preview");
            Console.WriteLine($"PASS WPF {kind}: foreground, 320x180 preview, change sides, return, close");
        }

        CheckSurface("video", "player", video, live, "PlayerHost");
        CheckSurface("live", "liveplayer", live, video, "LivePlayerHost");
        CheckPlayerInteractions(video, live, vm, Layout);
        var back = Descendants(window).OfType<Button>()
            .Where(b => Descendants(b).OfType<TextBlock>().Any(t => t.Text == "返回主窗")).Single();
        Check(back.Command == vm.ToggleMiniPlayerCommand, "The mini title bar has a restore action");
        var assets = Path.Combine(AppContext.BaseDirectory, "Assets", "Player");
        foreach (var file in new[] { "player.html", "player.js" })
            Check(!File.ReadAllText(Path.Combine(assets, file)).Contains("btnExitMiniTop"),
                "The web player must not duplicate the native restore button");
        var playerHtml = File.ReadAllText(Path.Combine(assets, "player.html"));
        var playerJs = File.ReadAllText(Path.Combine(assets, "player.js"));
        Check(playerHtml.Contains("dmComposeInput") && playerJs.Contains("sendDanmaku") && playerJs.Contains("danmakuSendResult"),
            "Player HUD integrates danmaku input for windowed and fullscreen playback");
        Check(playerJs.Contains("buildSprite") && playerJs.Contains("scratchCanvas") && playerJs.Contains("syncOpacity"),
            "Danmaku engine flattens strokes onto offscreen sprites with unified layer opacity");
        Check(playerJs.Contains("videoDimensions"), "Player reports decoded video dimensions to host");
        Console.WriteLine("PASS WPF mini player has a single restore action and player HUD checks");
        vm.LivePlayerVm.Dispose();
        return 0;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static void CheckShortcuts(PlayerView player, MainViewModel vm)
    {
        int toggles = 0;
        vm.PlayerVm.TogglePlayRequested += () => toggles++;
        var source = new OffscreenSource();
        var episode = new VideoPageItem { Cid = 12, Page = 2 };
        var button = new Button
        {
            DataContext = episode, Command = vm.PlayerVm.SelectPageCommand, CommandParameter = episode
        };
        var panel = (Grid)player.Content;
        panel.Children.Add(button);
        var input = (TextBox)player.FindName("CommentInputBox");
        bool Press(UIElement target, Key key)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent
            };
            target.RaiseEvent(args);
            return args.Handled;
        }
        foreach (var key in new[] { Key.Space, Key.K })
        {
            var before = toggles;
            Check(Press(button, key) && toggles == before + 1, $"{key} toggles playback once on an episode");
            Check(!Press(input, key) && toggles == before + 1, $"{key} remains editable in a text box");
        }
        panel.Children.Remove(button);
        Console.WriteLine("PASS WPF routed Space/K shortcuts and text input");
    }

    private static void CheckPlayerInteractions(PlayerView video, LivePlayerView live, MainViewModel vm, Action layout)
    {
        vm.ActiveMediaKind = "video";
        vm.ActiveSection = "player";
        vm.PlayerVm.Detail = new VideoDetail
        {
            Aid = 1,
            Bvid = "BV1xx411c7mD",
            Title = "Test Video",
            LikeCount = 100,
            CoinCount = 50,
            FavoriteCount = 25,
            ShareCount = 12
        };
        layout();

        var likeBtn = (Button)video.FindName("LikeActionButton");
        var coinBtn = (Button)video.FindName("CoinActionButton");
        var favBtn = (Button)video.FindName("FavoriteActionButton");
        var shareBtn = (Button)video.FindName("ShareActionButton");
        var tripleBtn = (Button)video.FindName("TripleActionButton");
        var sharePanel = (Border)video.FindName("SharePanel");

        var likeOffBg = likeBtn.Background;
        var coinOffBg = coinBtn.Background;
        var favOffBg = favBtn.Background;
        var tripleOffBg = tripleBtn.Background;

        vm.PlayerVm.IsLiked = true;
        vm.PlayerVm.IsCoined = true;
        vm.PlayerVm.IsFavorited = true;
        layout();

        Check(!Equals(likeBtn.Background, likeOffBg), "Like button changes color when liked");
        Check(!Equals(coinBtn.Background, coinOffBg), "Coin button changes color when coined");
        Check(!Equals(favBtn.Background, favOffBg), "Favorite button changes color when favorited");
        Check(vm.PlayerVm.IsTripled && !Equals(tripleBtn.Background, tripleOffBg), "Triple button reflects completed state");
        Check(sharePanel.Visibility == Visibility.Collapsed, "Share panel starts collapsed");
        Check(vm.PlayerVm.ActiveSideTab == PlayerViewModel.ModuleComments, "Single video defaults to side comments tab");
        Check(vm.PlayerVm.IsDescriptionInBottom, "Description defaults to bottom slot");
        Check(!vm.PlayerVm.IsDescriptionExpanded && vm.PlayerVm.DescriptionToggleLabel == "展开全部", "Description starts collapsed");

        // Verify customizable module placement presets and individual panel moves
        vm.SettingsVm.ApplyWatchLayoutPresetCommand.Execute("youtube");
        layout();
        Check(vm.PlayerVm.ActiveBottomTab == PlayerViewModel.ModuleComments, "YouTube preset moves comments to bottom");
        Check(vm.PlayerVm.ActiveSideTab == PlayerViewModel.ModuleRelated, "YouTube preset defaults side to related");
        vm.SettingsVm.PanelPlacementDescription = "side";
        layout();
        Check(!vm.PlayerVm.IsDescriptionInBottom && vm.PlayerVm.SideTabs.Any(t => t.Key == PlayerViewModel.ModuleDescription),
            "Description moves cleanly to side");
        vm.SettingsVm.ApplyWatchLayoutPresetCommand.Execute("sidebar");
        layout();
        Check(vm.PlayerVm.ActiveSideTab == PlayerViewModel.ModuleComments && vm.PlayerVm.IsDescriptionInBottom,
            "Sidebar preset restores comments to side and description to bottom");

        // Verify WatchAdaptivePanel exact real-aspect ratio & portrait 3-column layout
        var adaptive = (WatchAdaptivePanel)video.FindName("AdaptiveLayout");
        vm.PlayerVm.UpdateVideoDimensions(1920, 1080);
        layout();
        var rects16x9 = adaptive.ComputeRects(new Size(1148, 806));
        Check(!rects16x9.IsPortrait && Math.Abs((rects16x9.Stage.Width / rects16x9.Stage.Height) - (16.0 / 9.0)) < 0.02,
            $"16:9 stage fits exact video ratio without black bars, got {rects16x9.Stage}");
        Check(Math.Abs(rects16x9.Side.Left - (rects16x9.Stage.Right + 14)) < 2.0,
            "Stage right padding meets sidebar seamlessly");

        // 4:3 video on wide viewport: height clamps bottom to min, side expands beyond SideMinWidth
        vm.PlayerVm.UpdateVideoDimensions(1200, 900);
        layout();
        var rects4x3 = adaptive.ComputeRects(new Size(1600, 820));
        Check(!rects4x3.IsPortrait && rects4x3.Side.Width > adaptive.SideMinWidth + 50,
            $"Wide viewport 4:3 lets sidebar expand to absorb leftover horizontal space, got sideW={rects4x3.Side.Width}");
        Check(Math.Abs((rects4x3.Stage.Width / rects4x3.Stage.Height) - (4.0 / 3.0)) < 0.02,
            "4:3 stage preserves exact aspect ratio");

        // 9:16 portrait video on wide viewport: switches to 3-column layout (Bottom on Left, Video Center, Side Right)
        vm.PlayerVm.UpdateVideoDimensions(1080, 1920);
        layout();
        Check(adaptive.IsPortraitLayout, "9:16 portrait video activates 3-column layout");
        var rectsPortrait = adaptive.ComputeRects(new Size(1148, 806));
        Check(rectsPortrait.IsPortrait
              && rectsPortrait.Bottom.Left == 0
              && rectsPortrait.Stage.Left >= rectsPortrait.Bottom.Right
              && rectsPortrait.Stage.Right <= rectsPortrait.Side.Left
              && Math.Abs((rectsPortrait.Stage.Width / rectsPortrait.Stage.Height) - (9.0 / 16.0)) < 0.02,
            $"Portrait 3-column layout places Bottom left, 9:16 video center, Side right: {rectsPortrait}");
        vm.PlayerVm.UpdateVideoDimensions(1920, 1080);
        layout();
        Check(!adaptive.IsPortraitLayout, "Restoring landscape exits 3-column layout");

        // Verify UGC Collection + Multi-P playlist recognition
        vm.PlayerVm.CollectionTitle = "测试合集";
        vm.PlayerVm.CollectionEpisodes.Add(new VideoCollectionEpisode { Index = 1, Bvid = "BV1xx411c7mD", Title = "合集 1", IsCurrent = true });
        vm.PlayerVm.CollectionEpisodes.Add(new VideoCollectionEpisode { Index = 2, Bvid = "BV1GJ411x7h7", Title = "合集 2" });
        vm.PlayerVm.RefreshLayoutPreferences(preferPlaylistWhenPresent: true);
        layout();
        Check(vm.PlayerVm.HasCollection && vm.PlayerVm.HasPlaylist && vm.PlayerVm.ActiveSideTab == PlayerViewModel.ModulePlaylist,
            "UGC collection activates playlist tab");
        vm.PlayerVm.CollectionEpisodes.Clear();
        vm.PlayerVm.RefreshLayoutPreferences();
        layout();

        vm.PlayerVm.ToggleDescriptionCommand.Execute(null);
        layout();
        Check(vm.PlayerVm.IsDescriptionExpanded && vm.PlayerVm.DescriptionToggleLabel == "收起简介", "Description expands cleanly");

        vm.PlayerVm.ToggleSharePanelCommand.Execute(null);
        layout();
        Check(sharePanel.Visibility == Visibility.Visible, "Share button opens share drawer");
        Check(!Equals(shareBtn.Background, likeOffBg), "Share button highlights while open");
        Check(vm.PlayerVm.IsDescriptionExpanded, "Opening share drawer keeps YouTube description card expanded");
        vm.PlayerVm.CloseSharePanelCommand.Execute(null);
        vm.PlayerVm.ToggleDescriptionCommand.Execute(null);
        layout();
        Check(!vm.PlayerVm.IsDescriptionExpanded, "Description collapses cleanly");

        // Verify sidebar tab switching & collapse toggle
        vm.PlayerVm.SwitchSideTabCommand.Execute("danmaku");
        Check(vm.PlayerVm.ActiveSideTab == "danmaku", "Switches to danmaku list tab");
        vm.PlayerVm.TotalDanmakuCount = 128;
        Check(vm.PlayerVm.DanmakuCountBadge == "已装填 128 条弹幕", "Danmaku loaded badge reflects total count");
        vm.PlayerVm.ToggleSidePanelCommand.Execute(null);
        Check(!vm.PlayerVm.IsSidePanelOpen && vm.PlayerVm.SidePanelToggleLabel == "展开侧栏", "Sidebar collapses");
        vm.PlayerVm.ToggleSidePanelCommand.Execute(null);
        Check(vm.PlayerVm.IsSidePanelOpen && vm.PlayerVm.SidePanelToggleLabel == "收起侧栏", "Sidebar restores");

        // Verify comment reply target banner and clear
        var sampleComment = new CommentItem { Rpid = 101, AuthorName = "Tester", Message = "Hello" };
        vm.PlayerVm.StartReplyToCommentCommand.Execute(sampleComment);
        Check(vm.PlayerVm.HasReplyTarget && vm.PlayerVm.ReplyTargetBanner.Contains("Tester"), "Sets reply target banner");
        vm.PlayerVm.ClearReplyTargetCommand.Execute(null);
        Check(!vm.PlayerVm.HasReplyTarget, "Clears reply target banner");

        vm.ActiveMediaKind = "live";
        vm.ActiveSection = "liveplayer";
        layout();
        var liveShareBtn = (Button)live.FindName("LiveShareButton");
        Check(liveShareBtn is not null, "Live player has share button");
        vm.LivePlayerVm.ToggleSharePanelCommand.Execute(null);
        layout();
        Check(vm.LivePlayerVm.IsSharePanelOpen, "Live share drawer toggles cleanly");
        vm.LivePlayerVm.CloseSharePanelCommand.Execute(null);
        vm.LivePlayerVm.ToggleChatPanelCommand.Execute(null);
        Check(!vm.LivePlayerVm.IsChatPanelOpen, "Live chat card collapses");
        vm.LivePlayerVm.ToggleChatPanelCommand.Execute(null);
        Check(vm.LivePlayerVm.IsChatPanelOpen, "Live chat card restores");
        vm.LivePlayerVm.ChatConnectionState = "connected";
        Check(vm.LivePlayerVm.ChatStatusText == "弹幕已连接" && vm.LivePlayerVm.IsChatConnected, "Live chat connected status");
        vm.ActiveSection = "home";
        vm.CloseBackgroundMediaCommand.Execute(null);
        layout();
        Console.WriteLine("PASS WPF triple-action active colors, YouTube layout interactions, and video/live share buttons");
    }

    private static void Check(bool ok, string context)
    {
        if (!ok) throw new InvalidOperationException(context);
    }

    // KeyEventArgs needs a PresentationSource, but never attach an HWND.
    private sealed class OffscreenSource : PresentationSource
    {
        public override Visual RootVisual { get; set; } = null!;
        public override bool IsDisposed => false;
        protected override CompositionTarget GetCompositionTargetCore() => null!;
    }
}
