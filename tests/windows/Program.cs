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
    private static int Main(string[] args)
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
        // The optional integration probe uses an isolated profile and local
        // assets only. Default CI still requires neither WebView2 nor an HWND.
        if (args.Contains("--webview")) return WebViewChecks.Run(app, vm, media);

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
            var buttons = Descendants(window).OfType<Button>().ToList();
            var backButton = buttons.Single(b => b.Command == vm.GoBackCommand);
            var forwardButton = buttons.Single(b => b.Command == vm.GoForwardCommand);
            var collapse = buttons.Single(b => b.Command == vm.MinimizePlayerCommand);
            double LeftEdge(Button button) => button.TranslatePoint(new Point(), (UIElement)window.Content).X;
            var arrows = (LeftEdge(backButton), LeftEdge(forwardButton));
            Check(arrows.Item1 < arrows.Item2 && arrows.Item2 < LeftEdge(collapse),
                "History buttons precede the conditional collapse action");
            Check(buttons.Count(b => b.Command == vm.ToggleMiniPlayerCommand) == 1 &&
                buttons.Count(b => b.Command == vm.ReturnToActivePlayerCommand) == 1,
                "One desktop restore and one in-app preview restore, with no duplicate buttons");
            if (kind == "video") CheckShortcuts(video, vm);

            foreach (var list in new[] { "home", "search", "settings" })
            {
                vm.ActiveSection = list;
                Layout();
                Check(vm.ShowNowPlayingBar && vm.HidePlayerChrome, $"Preview in {list}");
                Check(collapse.Visibility == Visibility.Collapsed &&
                    (LeftEdge(backButton), LeftEdge(forwardButton)) == arrows, "Navigation arrows stay in place");
                Check(header.TranslatePoint(new Point(), surface).Y == 180, "One preview strip below the video");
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
        CheckHistory(vm, video, Layout);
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
        Check(playerHtml.Contains("dmSpeed") && playerHtml.Contains("dmAdvancedEnabled") && playerHtml.Contains("btnSubtitle") && playerHtml.Contains("subtitleLayer") && playerHtml.Contains("statsPanel") && playerHtml.Contains("btnLoop") && playerHtml.Contains("endOverlay") && playerHtml.Contains("btnAutoPlay") && playerHtml.Contains("endAutoPlayToggle") && playerHtml.Contains("ui-switch-track"),
            "Player HTML includes danmaku speed slider, advanced danmaku toggle, subtitle overlay/popover, stats panel, loop single toggle, unified autoplay toggle switches, and post-playback recommendations overlay");
        Check(playerJs.Contains("applyUserVolume") && playerJs.Contains("speedScale") && playerJs.Contains("parseMode7Item") && playerJs.Contains("parseBasScript") && playerJs.Contains("subtitleEngine") && playerJs.Contains("toggleStatsPanel") && playerJs.Contains("setLoopSingle") && playerJs.Contains("showEndOverlay") && playerJs.Contains("playVideo") && playerJs.Contains("playNext") && playerJs.Contains("updateSettings"),
            "Player JS supports unified volume/mute persistence, danmaku speed, advanced Mode 7/9 BAS danmaku, CC/AI subtitles, GPU stats panel, loop single, autoplay toggle, and end-screen recommendations");
        CheckPlaybackSettingsAndEndScreen(store, vm);
        CheckLinkResolutionAndSearchPaste(window);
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
        foreach (var key in new[] { Key.Q, Key.W, Key.E, Key.S, Key.G, Key.M, Key.L, Key.O, Key.R, Key.A, Key.D, Key.C, Key.I,
                 Key.Right, Key.OemOpenBrackets, Key.OemCloseBrackets, Key.OemQuestion })
        {
            Check(Press(button, key), $"{key} is forwarded from an episode button");
            Check(!Press(input, key), $"{key} does not override text entry");
        }
        Check(!Press(input, Key.F12) && !vm.IsFullscreen, "F12 leaves text input alone");
        Check(Press(button, Key.F12) && vm.IsFullscreen, "F12 enters fullscreen from native focus");
        Check(Press(button, Key.F12) && !vm.IsFullscreen, "F12 restores the previous window");
        panel.Children.Remove(button);
        Console.WriteLine("PASS WPF routed playback, action keys, F12 and text input");
    }

    private static void CheckHistory(MainViewModel vm, PlayerView video, Action layout)
    {
        var history = new NavigationHistory();
        var search = new BrowseEntry("search", "click", "Linux");
        var p1 = new VideoEntry("BV1col000001", 11);
        var p2 = p1 with { Cid = 12 };
        var next = new VideoEntry("BV1col000002", 21);
        var episode = new SeriesEntry(17, 1221);
        var live = new LiveEntry(95);
        history.Visit(search, p1);
        history.Visit(p1, p2);
        history.Visit(p2, next);
        history.Visit(next, next);
        history.Visit(next, episode);
        history.Visit(episode, live);
        Check(history.Collapse(live, "直播间") == search && !history.CanGoBack && history.ForwardTitle == "直播间",
            "Collapse skips the playback run, keeping only the prior browsing history behind it");
        Check(history.Forward(search) == live && !history.CanGoForward, "Forward resumes the current stream directly");
        Check(history.Back(live) == episode && history.Back(episode) == next && history.Back(next) == p2,
            "Back preserves distinct live, series and collection media IDs without duplicates");
        Check(history.Back(p2) == search && !history.CanGoBack, "P2 goes directly back to search");
        Check(history.Forward(search) == p2 && history.Forward(p2) == next, "Forward restores exact parts");
        history.Visit(next, new BrowseEntry("space", "stow", Mid: 42));
        Check(!history.CanGoForward, "A new visit clears the forward history");

        history = new NavigationHistory();
        var home = new BrowseEntry("home");
        history.Visit(home, search);
        history.Visit(search, p2);
        history.Visit(p2, next);
        history.Visit(next, episode);
        Check(history.Back(episode) == next, "Leave an episode ahead of the current video");
        for (var i = 0; i < 3; i++)
        {
            Check(history.Collapse(next, "第二集") == search && history.Back(search) == home,
                "Collapsing never duplicates a visit to the same list");
            Check(history.Forward(home) == search && history.ForwardTitle == "第二集",
                "Forward from the prior browse page returns to the list");
            history.Visit(search, next);
        }
        Check(history.Forward(next) == episode && history.Back(episode) == next && history.Back(next) == p2,
            "Expanding preserves both the previous videos and the original forward branch");
        history.Collapse(p2, "第二集");
        history.UpdatePreview(p2, p1, "第一集");
        history.UpdatePreview(p1, next, "另一条视频");
        Check(history.Forward(search) == next && !history.CanGoForward && history.Back(next) == p1 && history.Back(p1) == search,
            "A preview can advance in place and only keeps one entry for the current part");

        vm.ActiveSection = "search";
        vm.SearchVm.Keyword = "Linux";
        vm.SearchVm.SortOrder = "click";
        vm.ActiveMediaKind = "video";
        vm.PlayerVm.Detail = new VideoDetail { Bvid = p1.Bvid, Cid = 11 };
        vm.PlayerVm.CurrentPage = new VideoPageItem { Cid = 11 };
        vm.ReturnToActivePlayer();
        vm.PlayerVm.CurrentPage = new VideoPageItem { Cid = 12 };
        int loads = 0, stops = 0;
        vm.PlayerVm.PlayerLoadRequested += _ => loads++;
        vm.PlayerVm.StopRequested += () => stops++;
        vm.GoBackCommand.Execute(null);
        layout();
        Check(vm.ShowNowPlayingBar && vm.SearchInput == "Linux" && vm.CanGoForward, "Search and forward button restored");
        vm.GoForwardCommand.Execute(null);
        layout();
        Check(vm.IsPlayerPage && vm.PlayerVm.CurrentPage.Cid == 12 && !vm.CanGoForward, "Forward keeps exact playing part");
        vm.PreviewOnLeft = true;
        vm.MinimizePlayerCommand.Execute(null);
        layout();
        var host = (PlayerHostControl)video.FindName("PlayerHost");
        Check(vm.ActiveSection == "search" && !vm.PreviewOnLeft && host.RenderSize == new Size(320, 180),
            "Minimize restores last search with a bottom-right 320x180 preview");
        vm.ToggleMiniPlayer();
        layout();
        Check(vm.IsMiniPlayer && vm.ShowVideoSurface && vm.ActiveSection == "search" && !vm.ShowNowPlayingBar,
            "Desktop mini mode opens without leaving the browsing route");
        vm.ToggleMiniPlayer();
        layout();
        Check(vm.ShowNowPlayingBar && vm.ActiveSection == "search" && host.RenderSize == new Size(320, 180),
            "Returning from desktop mini restores the same preview");
        Check(!vm.CanGoBack && vm.CanGoForward, "Collapse leaves no duplicate player behind the original search");
        vm.GoForwardCommand.Execute(null);
        layout();
        Check(vm.IsPlayerPage && vm.BackHint.Contains("Linux") && stops == 0 && loads == 0,
            "Forward after collapse preserves the loaded host and names the previous search");
        vm.MinimizePlayerCommand.Execute(null);
        layout();
        vm.ReturnToActivePlayerCommand.Execute(null);
        vm.GoBackCommand.Execute(null);
        layout();
        Check(vm.ShowNowPlayingBar && !vm.CanGoBack && vm.CanGoForward && stops == 0 && loads == 0,
            "Repeated collapse and expand creates no extra history entries");
        vm.GoForwardCommand.Execute(null);
        layout();
        vm.ExecutePlayerAction("share");
        Check(vm.PlayerVm.IsSharePanelOpen && vm.ClosePlayerDrawer(), "Native keyboard actions use the same sharing drawer");
        vm.ActiveSection = "home";
        vm.CloseBackgroundMedia();
        Console.WriteLine("PASS WPF history, part deduplication, exact resume and minimize to corner");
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

        // Verify UGC Collection + Multi-P playlist recognition and auto-scroll to active episode
        vm.PlayerVm.CollectionTitle = "测试合集";
        vm.PlayerVm.CollectionEpisodes.Clear();
        for (int i = 1; i <= 30; i++)
        {
            vm.PlayerVm.CollectionEpisodes.Add(new VideoCollectionEpisode
            {
                Index = i,
                Bvid = $"BV1col{i:D7}",
                Title = $"合集第 {i} 集",
                IsCurrent = i == 25
            });
        }
        vm.PlayerVm.RefreshLayoutPreferences(preferPlaylistWhenPresent: true);
        layout();
        Check(vm.PlayerVm.HasCollection && vm.PlayerVm.HasPlaylist && vm.PlayerVm.ActiveSideTab == PlayerViewModel.ModulePlaylist,
            "UGC collection activates playlist tab");
        var sideScroll = (ScrollViewer)video.FindName("SideScrollViewer");
        var sideSlot = (ContentControl)video.FindName("SideModuleSlot");
        var playlistMod = sideSlot.Content as BiliDesk.Controls.Watch.WatchPlaylistModule;
        Check(playlistMod is not null && playlistMod.TryScrollCurrentIntoView(sideScroll, preferCollection: true),
            "Playlist module locates and scrolls active collection episode container");
        layout();
        Check(sideScroll.VerticalOffset > 200,
            $"Collection panel auto-scrolls to episode 25 (got VerticalOffset={sideScroll.VerticalOffset})");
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

    private static void CheckPlaybackSettingsAndEndScreen(CredentialStore store, MainViewModel vm)
    {
        var defaults = new AppSettings();
        Check(Math.Abs(defaults.DefaultVolume - 0.85) < 0.001 && !defaults.DefaultMuted
              && Math.Abs(defaults.DanmakuSpeed - 1.0) < 0.001 && defaults.AutoPlayNext,
            "AppSettings defaults are valid");
        Check(defaults.AutoPlayCountdownSeconds == 5, "Countdown defaults to five seconds");
        foreach (int value in new[] { -1, 20 })
        {
            defaults.AutoPlayCountdownSeconds = value;
            store.SaveSettings(defaults);
            Check(store.LoadSettings().AutoPlayCountdownSeconds == Math.Clamp(value, 3, 15), "Countdown bounds");
        }
        object? update = null;
        vm.PlayerVm.PlayerSettingsPushed += payload => update = payload;
        vm.SettingsVm.AutoPlayCountdownSeconds = 9;
        Check(store.LoadSettings().AutoPlayCountdownSeconds == 9 &&
            System.Text.Json.JsonSerializer.SerializeToElement(update).GetProperty("settings")
                .GetProperty("autoPlayCountdownSeconds").GetInt32() == 9, "Countdown persisted and pushed live");
        vm.SettingsVm.AutoPlayCountdownSeconds = 5;

        // Player settingsChanged updates settings, persists atomically, and syncs SettingsVm & LivePlayerVm
        int livePushCount = 0;
        vm.LivePlayerVm.PlayerSettingsPushed += _ => livePushCount++;
        using (var doc = System.Text.Json.JsonDocument.Parse("{\"volume\":0.42,\"muted\":true,\"danmakuSpeed\":1.6,\"autoPlayNext\":false}"))
        {
            vm.PlayerVm.OnPlayerSettingsChanged(doc.RootElement);
        }
        var reloaded = store.LoadSettings();
        Check(Math.Abs(reloaded.DefaultVolume - 0.42) < 0.001 && reloaded.DefaultMuted,
            "Volume and mute persist atomically through CredentialStore");
        Check(Math.Abs(reloaded.DanmakuSpeed - 1.6) < 0.001 && !reloaded.AutoPlayNext,
            "DanmakuSpeed and AutoPlayNext persist atomically through CredentialStore");
        Check(Math.Abs(vm.SettingsVm.DanmakuSpeed - 1.6) < 0.001 && !vm.SettingsVm.AutoPlayNext && !vm.PlayerVm.AutoPlayNext,
            "Player changes sync back to SettingsVm and PlayerVm");
        Check(livePushCount > 0, "Player setting changes push live sync to LivePlayerVm");

        // Verify zero volume persists as 0.0 (never resets to 0.85)
        using (var docZero = System.Text.Json.JsonDocument.Parse("{\"volume\":0,\"muted\":false}"))
        {
            vm.PlayerVm.OnPlayerSettingsChanged(docZero.RootElement);
        }
        var reloadedZero = store.LoadSettings();
        Check(Math.Abs(reloadedZero.DefaultVolume) < 0.001 && !reloadedZero.DefaultMuted,
            "Zero volume persists as 0.0 instead of falling back to default");

        // Verify SettingsVm changes push back to PlayerVm and restore defaults cleanly
        int playerPushCount = 0;
        vm.PlayerVm.PlayerSettingsPushed += _ => playerPushCount++;
        vm.SettingsVm.DanmakuSpeed = 1.2;
        vm.SettingsVm.AutoPlayNext = true;
        Check(playerPushCount >= 2 && vm.PlayerVm.AutoPlayNext, "SettingsVm updates propagate live to PlayerVm");

        // Verify related videos payload + collection-first priority + PlayNext fallback
        object? lastRelatedPayload = null;
        vm.PlayerVm.RelatedVideosUpdated += p => lastRelatedPayload = p;
        vm.PlayerVm.Detail = new VideoDetail { Aid = 10, Bvid = "BV1cur000001", Cid = 101, Title = "Current Video" };
        vm.PlayerVm.CurrentPage = new VideoPageItem { Cid = 101, Page = 1, PartTitle = "P1" };
        vm.PlayerVm.Pages.Clear();
        vm.PlayerVm.CollectionTitle = "测试系列合集";
        vm.PlayerVm.CollectionEpisodes.Clear();
        vm.PlayerVm.CollectionEpisodes.Add(new VideoCollectionEpisode { Index = 1, Aid = 10, Cid = 101, Bvid = "BV1cur000001", Title = "合集第1集", IsCurrent = true });
        vm.PlayerVm.CollectionEpisodes.Add(new VideoCollectionEpisode { Index = 2, Aid = 11, Cid = 102, Bvid = "BV1col000002", Title = "合集第2集" });
        vm.PlayerVm.CollectionEpisodes.Add(new VideoCollectionEpisode { Index = 3, Aid = 12, Cid = 103, Bvid = "BV1col000003", Title = "合集第3集" });
        vm.PlayerVm.RelatedVideos.Clear();
        vm.PlayerVm.RelatedVideos.Add(new VideoCard { Bvid = "BV1cur000001", Title = "Same Video" });
        vm.PlayerVm.RelatedVideos.Add(new VideoCard { Bvid = "BV1next00002", Title = "Next Related", AuthorName = "UP", DurationSeconds = 95 });
        vm.PlayerVm.PushRelatedVideosToPlayer();
        Check(lastRelatedPayload is not null, "PushRelatedVideosToPlayer emits relatedVideos payload");
        var relaxedJson = new System.Text.Json.JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        var collectionJson = System.Text.Json.JsonSerializer.Serialize(lastRelatedPayload, relaxedJson);
        Check(collectionJson.Contains("\"kind\":\"collection\"")
              && collectionJson.Contains("BV1col000002")
              && collectionJson.Contains("BV1col000003")
              && collectionJson.Contains("合集 3/3")
              && collectionJson.Contains("合集后续"),
            $"Collection-first priority picks next collection episode first and shows remaining collection cards before related: {collectionJson}");

        var nav = System.Text.Json.JsonSerializer.SerializeToElement(vm.PlayerVm.BuildPlaylistNavigation());
        Check(nav.GetProperty("visible").GetBoolean() && !nav.GetProperty("hasPrev").GetBoolean() &&
            nav.GetProperty("nextTitle").GetString() == "合集第2集", "Collection navigation at first episode");
        var navigate = vm.PlayerVm.CollectionVideoRequested;
        var targets = new List<(string, long?)>();
        vm.PlayerVm.CollectionVideoRequested = (id, cid) => { targets.Add((id, cid)); return Task.CompletedTask; };
        vm.PlayerVm.PlayPrevEpisodeAsync().GetAwaiter().GetResult();
        vm.PlayerVm.PlayNextEpisodeAsync().GetAwaiter().GetResult();
        Check(targets.Count == 1 && targets[0] == ("BV1col000002", 102L), "Only next collection episode can be selected");

        // On last collection episode, fall through to related video with clear label
        vm.PlayerVm.Detail = new VideoDetail { Aid = 12, Bvid = "BV1col000003", Cid = 103, Title = "合集第3集" };
        vm.PlayerVm.CurrentPage = new VideoPageItem { Cid = 103, Page = 1, PartTitle = "P1" };
        vm.PlayerVm.PushRelatedVideosToPlayer();
        var lastEpJson = System.Text.Json.JsonSerializer.Serialize(lastRelatedPayload, relaxedJson);
        Check(lastEpJson.Contains("\"kind\":\"related\"") && lastEpJson.Contains("BV1next00002") && lastEpJson.Contains("合集已播完"),
            $"Last collection episode falls through to related video: {lastEpJson}");

        string? manualRelated = null;
        vm.PlayerVm.OpenVideoRequested += (id, _) => manualRelated = id;
        vm.PlayerVm.PlayNextEpisodeAsync().GetAwaiter().GetResult();
        vm.PlayerVm.PlayPrevEpisodeAsync().GetAwaiter().GetResult();
        Check(targets.Count == 2 && targets[1] == ("BV1col000002", 102L) && manualRelated == null,
            "Manual episode actions cannot cross into related recommendations");
        vm.PlayerVm.CollectionVideoRequested = navigate;

        // Single video (no collection) falls through cleanly to related video on PlayNext
        vm.PlayerVm.CollectionEpisodes.Clear();
        vm.PlayerVm.Detail = new VideoDetail { Aid = 10, Bvid = "BV1cur000001", Cid = 101, Title = "Current Video" };
        vm.PlayerVm.PushRelatedVideosToPlayer();
        var relatedJson = System.Text.Json.JsonSerializer.Serialize(lastRelatedPayload, relaxedJson);
        Check(relatedJson.Contains("BV1next00002") && !relatedJson.Contains("BV1cur000001") && relatedJson.Contains("\"kind\":\"related\""),
            $"Related overlay filters current video and picks next related item: {relatedJson}");

        nav = System.Text.Json.JsonSerializer.SerializeToElement(vm.PlayerVm.BuildPlaylistNavigation());
        Check(!nav.GetProperty("visible").GetBoolean(), "No manual episode buttons on a single video");
        vm.PlayerVm.PlayNextEpisodeAsync().GetAwaiter().GetResult();
        Check(manualRelated == null, "Manual next stays on the single video");

        string? openedBvid = null;
        vm.PlayerVm.OpenVideoRequested += (bvid, _) => openedBvid = bvid;
        vm.PlayerVm.PlayNextPageIfAvailableAsync().GetAwaiter().GetResult();
        Check(openedBvid == "BV1next00002", "PlayNext falls back to first related video when no next page/collection exists");

        // Verify advanced danmaku, loopSingle & subtitle settings persistence and DisplayContent formatting
        using (var advDoc = System.Text.Json.JsonDocument.Parse("{\"advancedDanmakuEnabled\":false,\"loopSingle\":true,\"subtitleEnabled\":false,\"subtitleScale\":1.3,\"subtitleBgOpacity\":0.45}"))
        {
            vm.PlayerVm.OnPlayerSettingsChanged(advDoc.RootElement);
        }
        var advLoaded = store.LoadSettings();
        Check(!advLoaded.AdvancedDanmakuEnabled && advLoaded.LoopSingle && !advLoaded.SubtitleEnabled
              && Math.Abs(advLoaded.SubtitleScale - 1.3) < 0.001
              && Math.Abs(advLoaded.SubtitleBgOpacity - 0.45) < 0.001,
            "Advanced danmaku, loopSingle, and subtitle preferences persist across reload");
        Check(DanmakuItem.FormatDisplayContent(7, """["0.5","0.5","1-0","3","高级/n弹幕"]""") == "[高级] 高级 弹幕",
            "Mode 7 DisplayContent extracts readable text");
        Check(DanmakuItem.FormatDisplayContent(9, "def text a { content = \"BAS标题\" }") == "[BAS] BAS标题",
            "Mode 9 BAS DisplayContent extracts readable text");
        Check(DanmakuItem.FormatDisplayContent(8, "script();") == "[代码弹幕]",
            "Mode 8 DisplayContent hides raw script code");

        // Restore clean defaults in test-data
        using (var resetDoc = System.Text.Json.JsonDocument.Parse("{\"volume\":0.85,\"muted\":false,\"danmakuSpeed\":1.0,\"autoPlayNext\":true,\"loopSingle\":false,\"advancedDanmakuEnabled\":true,\"subtitleEnabled\":true,\"subtitleScale\":1.0,\"subtitleBgOpacity\":0.62}"))
        {
            vm.PlayerVm.OnPlayerSettingsChanged(resetDoc.RootElement);
        }
        Console.WriteLine("PASS WPF volume/mute persistence, danmaku speed, autoplay toggle, and end-screen related payload");
    }

    private static void CheckLinkResolutionAndSearchPaste(MainWindow window)
    {
        var p2 = BiliApiService.TryParseLocalInput("【实况 EP01】\r\nhttps://www.bilibili.com/video/BV1xx411c7mD?p=2，快来看");
        Check(p2 is { Kind: "video", BvidOrAid: "BV1xx411c7mD", Page: 2 }, "Video URL with title EP01 and trailing punctuation");

        var b23Bv = BiliApiService.TryParseLocalInput("快看b23.tv/BV1xx411c7mD/p3太好看了");
        Check(b23Bv is { Kind: "video", BvidOrAid: "BV1xx411c7mD", Page: 3 }, "Schemeless b23.tv BV link with /p3 and CJK");

        var h5Live = BiliApiService.TryParseLocalInput("live.bilibili.com/h5/214532");
        Check(h5Live is { Kind: "live", RoomId: 214532 } && BiliApiService.TryExtractLiveRoomId("https://live.bilibili.com/h5/214532") == 214532,
            "Mobile live h5 URL recognized");

        var space = BiliApiService.TryParseLocalInput("【UP主】https://space.bilibili.com/42/video");
        Check(space is { Kind: "space", Mid: 42 }, "Space URL recognized");

        var deep = BiliApiService.TryParseLocalInput("bilibili://bangumi/episode/200170");
        Check(deep is { Kind: "bangumi", EpId: 200170 } && BiliApiService.TryExtractBangumiId("ep200170") == (null, 200170),
            "Bangumi deep link and standalone ep ID recognized");

        Check(BiliApiService.TryParseLocalInput("RTX 5090 AV1 编码") is null, "AV1 search phrase not hijacked");
        Check(BiliApiService.TryParseLocalInput("我的世界 EP01") is null, "EP01 search phrase not hijacked");

        var searchBox = (TextBox)window.FindName("SearchBox");
        var pasteData = new DataObject();
        pasteData.SetData(DataFormats.UnicodeText, "【视频标题】\r\nhttps://b23.tv/pigt3PQ");
        var pasteArgs = new DataObjectPastingEventArgs(pasteData, isDragDrop: false, DataFormats.UnicodeText);
        searchBox.RaiseEvent(pasteArgs);
        var sanitized = pasteArgs.DataObject.GetData(DataFormats.UnicodeText) as string;
        Check(sanitized == "【视频标题】 https://b23.tv/pigt3PQ", $"SearchBox paste flattens newlines into spaces, got: {sanitized}");
        Console.WriteLine("PASS WPF link resolution and multiline SearchBox paste handling");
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
