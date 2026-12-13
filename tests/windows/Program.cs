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
        // Production image helpers maintain a per-user disk cache as soon as
        // XAML is parsed. Only run with a disposable GitHub-hosted profile.
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
        {
            Console.Error.WriteLine("Run these WPF checks on an isolated Windows GitHub Actions runner.");
            return 2;
        }

        // Use WPF resources without running App.OnStartup or showing a window.
        // Loaded would start authentication, network requests and WebView2.
        Application.ResourceAssembly = typeof(MainWindow).Assembly;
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
        var back = Descendants(window).OfType<Button>()
            .Where(b => Descendants(b).OfType<TextBlock>().Any(t => t.Text == "返回主窗")).Single();
        Check(back.Command == vm.ToggleMiniPlayerCommand, "The mini title bar has a restore action");
        var assets = Path.Combine(AppContext.BaseDirectory, "Assets", "Player");
        foreach (var file in new[] { "player.html", "player.js" })
            Check(!File.ReadAllText(Path.Combine(assets, file)).Contains("btnExitMiniTop"),
                "The web player must not duplicate the native restore button");
        Console.WriteLine("PASS WPF mini player has a single restore action");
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
