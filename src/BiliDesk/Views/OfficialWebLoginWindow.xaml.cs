using System.IO;
using System.Windows;
using System.Windows.Threading;
using BiliDesk.Helpers;
using BiliDesk.Models;
using BiliDesk.Services;
using Microsoft.Web.WebView2.Core;

namespace BiliDesk.Views;

public partial class OfficialWebLoginWindow : Window
{
    private readonly ExternalAuthService _authService;
    private readonly DispatcherTimer _cookiePollTimer;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _closed;
    private bool _checking;
    private bool _completed;

    public UserNavInfo? AuthenticatedUser { get; private set; }

    public OfficialWebLoginWindow(ExternalAuthService authService, bool isDark)
    {
        InitializeComponent();
        _authService = authService;

        _cookiePollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(900)
        };
        _cookiePollTimer.Tick += async (_, _) => await TryCaptureSessionAsync();

        SourceInitialized += (_, _) => WindowBackdropHelper.ApplyWindowChromeEffects(this, isDark, enableMica: false);
        Loaded += async (_, _) => await InitWebViewAsync();
        Closed += (_, _) =>
        {
            _closed = true;
            _cookiePollTimer.Stop();
            _lifetime.Cancel();
            _lifetime.Dispose();
            AuthWebView.Dispose();
        };
    }

    private async Task InitWebViewAsync()
    {
        try
        {
            var dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BiliDesk",
                "WebView2Auth");
            Directory.CreateDirectory(dataDir);

            var env = await CoreWebView2Environment.CreateAsync(null, dataDir);
            if (_closed) return;
            await AuthWebView.EnsureCoreWebView2Async(env);
            if (_closed) return;

            // Clear stale SESSDATA so the official login form shows cleanly when re-logging in
            var existing = await AuthWebView.CoreWebView2.CookieManager.GetCookiesAsync("https://www.bilibili.com");
            if (_closed) return;
            foreach (var c in existing)
            {
                if (c.Name is "SESSDATA" or "bili_jct" or "DedeUserID")
                {
                    AuthWebView.CoreWebView2.CookieManager.DeleteCookie(c);
                }
            }

            AuthWebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            AuthWebView.CoreWebView2.SourceChanged += (_, _) =>
            {
                if (!_closed) AddressText.Text = AuthWebView.CoreWebView2.Source;
            };
            AuthWebView.CoreWebView2.NavigationCompleted += async (_, _) =>
            {
                if (_closed) return;
                LoadingBanner.Visibility = Visibility.Collapsed;
                await TryCaptureSessionAsync();
            };

            AuthWebView.CoreWebView2.Navigate("https://passport.bilibili.com/login");
            _cookiePollTimer.Start();
        }
        catch (Exception ex)
        {
            if (!_closed) StatusBadge.Text = $" · 初始化失败：{ex.Message}";
        }
    }

    private async Task TryCaptureSessionAsync()
    {
        if (_closed || _checking || _completed || AuthWebView.CoreWebView2 is null) return;
        _checking = true;

        try
        {
            var cookies = await AuthWebView.CoreWebView2.CookieManager.GetCookiesAsync("https://www.bilibili.com");
            if (_closed) return;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in cookies)
            {
                if (!string.IsNullOrWhiteSpace(c.Name) && !string.IsNullOrWhiteSpace(c.Value))
                {
                    map[c.Name] = c.Value;
                }
            }

            if (map.ContainsKey("SESSDATA") && map.ContainsKey("bili_jct"))
            {
                _cookiePollTimer.Stop();
                StatusBadge.Text = " · 已捕获登录态，正在校验...";

                var (ok, msg, nav) = await _authService.ValidateAndPersistCookiesAsync(map, null, _lifetime.Token);
                if (_closed) return;
                if (ok && nav is not null)
                {
                    _completed = true;
                    AuthenticatedUser = nav;
                    DialogResult = true;
                    return;
                }

                StatusBadge.Text = $" · {msg}";
                _cookiePollTimer.Start();
            }
        }
        catch
        {
            // Keep polling silently
        }
        finally
        {
            _checking = false;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
