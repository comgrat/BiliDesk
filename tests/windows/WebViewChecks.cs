using System.IO;
using System.Text.Json;
using System.Windows;
using BiliDesk.Controls;
using BiliDesk.Models;
using BiliDesk.Services;
using BiliDesk.ViewModels;
using BiliDesk.Views;
using Microsoft.Web.WebView2.Wpf;

internal static class WebViewChecks
{
    // dotnet run --project tests/windows -c Release -- --webview
    public static int Run(Application app, MainViewModel main, LocalMediaServer media)
    {
        Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", Path.Combine(AppContext.BaseDirectory, "test-data", "webview"));
        media.Start();
        main.ActiveSection = "settings";
        main.ActiveMediaKind = "video";
        var vm = main.PlayerVm;
        vm.Detail = new VideoDetail { Bvid = "BV1xx411c7mD", Title = "Offline test" };
        vm.CurrentPage = new VideoPageItem { Cid = 13 };
        main.ReturnToActivePlayer();

        // Hosting just the view avoids MainWindow's login and feed requests.
        var view = new PlayerView { DataContext = vm };
        var host = (PlayerHostControl)view.FindName("PlayerHost");
        var web = (WebView2)host.FindName("WebPlayer");
        var window = new Window
        {
            ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000,
            Content = view, DataContext = main, Width = 1100, Height = 700, WindowStyle = WindowStyle.None
        };

        async Task Press(string code, int key, int modifiers = 0)
        {
            foreach (var type in new[] { "rawKeyDown", "keyUp" })
            {
                var args = new
                {
                    type, code, key = code.StartsWith("Key") ? code[3..].ToLowerInvariant() : code,
                    windowsVirtualKeyCode = key, nativeVirtualKeyCode = key, modifiers
                };
                await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", JsonSerializer.Serialize(args));
            }
        }

        window.Loaded += async (_, _) =>
        {
            int exitCode = 0;
            try
            {
                var overlay = (FrameworkElement)host.FindName("InitOverlay");
                await Until(() => overlay.Visibility == Visibility.Collapsed, "WebView2 player ready");
                await Press("KeyS", 83);
                await Until(() => vm.IsSharePanelOpen, "WebView2 shortcut to WPF share panel");
                await Press("Escape", 27);
                await Until(() => !vm.IsSharePanelOpen, "WebView2 Escape closes share panel");
                await Press("F12", 123);
                await Until(() => main.IsFullscreen, "WebView2 F12 fullscreen");
                await Press("F12", 123);
                await Until(() => !main.IsFullscreen, "WebView2 F12 restore");
                await Press("ArrowLeft", 37, 1);
                await Until(() => main.ActiveSection == "settings" && main.CanGoForward, "Alt+Left with browser focus");
                await Press("ArrowRight", 39, 1);
                await Until(() => main.IsPlayerPage && !main.CanGoForward, "Alt+Right with browser focus");
                host.SendShortcut("KeyS");
                await Until(() => vm.IsSharePanelOpen, "WPF to WebView2 shortcut round trip");
                await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#dmComposeInput').focus()");
                await Press("F12", 123);
                await Press("KeyS", 83);
                await Task.Delay(200);
                if (main.IsFullscreen || !vm.IsSharePanelOpen)
                    throw new InvalidOperationException("Shortcut leaked from composer");
                Console.WriteLine("PASS WebView2 editable field focus");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                exitCode = 1;
            }
            finally
            {
                web.Dispose();
                main.LivePlayerVm.Dispose();
                app.Shutdown(exitCode);
            }
        };
        return app.Run(window);
    }

    private static async Task Until(Func<bool> ready, string hint)
    {
        for (int i = 0; i < 160; i++)
        {
            if (ready())
            {
                Console.WriteLine($"PASS {hint}");
                return;
            }
            await Task.Delay(60);
        }
        throw new TimeoutException(hint);
    }
}
