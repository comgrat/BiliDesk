using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using BiliDesk.Models;

namespace BiliDesk.Services;

public sealed class ExternalAuthService
{
    private readonly BiliApiService _api;
    private readonly CredentialStore _store;
    private readonly LocalMediaServer _server;
    private readonly object _stateLock = new();

    private string? _pendingState;
    private DateTimeOffset _stateExpiresAt = DateTimeOffset.MinValue;

    public event Action<UserNavInfo>? AuthSucceeded;

    public ExternalAuthService(BiliApiService api, CredentialStore store, LocalMediaServer server)
    {
        _api = api;
        _store = store;
        _server = server;

        _server.AuthCallbackHandler = HandleCallbackAsync;
        _server.IsWaitingForAuthProvider = () => IsWaitingForAuth;
    }

    public bool IsWaitingForAuth
    {
        get
        {
            lock (_stateLock)
            {
                return !string.IsNullOrEmpty(_pendingState) && DateTimeOffset.UtcNow < _stateExpiresAt;
            }
        }
    }

    public int CallbackPort => _server.Port;

    public string BeginExternalBrowserLogin(bool openLoginPageDirectly = false)
    {
        var tokenBytes = RandomNumberGenerator.GetBytes(24);
        var state = Convert.ToHexString(tokenBytes).ToLowerInvariant();

        lock (_stateLock)
        {
            _pendingState = state;
            _stateExpiresAt = DateTimeOffset.UtcNow.AddMinutes(8);
        }

        var targetUrl = openLoginPageDirectly
            ? $"https://passport.bilibili.com/login?gourl={Uri.EscapeDataString($"https://www.bilibili.com/?bilidesk_auth=1&port={_server.Port}&state={state}")}"
            : $"https://www.bilibili.com/?bilidesk_auth=1&port={_server.Port}&state={state}";

        OpenInExternalBrowser(targetUrl);
        return targetUrl;
    }

    public void CancelPendingAuth()
    {
        lock (_stateLock)
        {
            _pendingState = null;
            _stateExpiresAt = DateTimeOffset.MinValue;
        }
    }

    public static void OpenInExternalBrowser(string url)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true
        });
    }

    public static string? LocateExtensionDirectory()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "browser-extension"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "browser-extension")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "browser-extension"))
        };

        return candidates.FirstOrDefault(Directory.Exists);
    }

    public async Task<(bool Ok, string Message, UserNavInfo? Nav)> ImportRawCookieHeaderAsync(
        string rawCookieHeader,
        CancellationToken ct = default)
    {
        var parsed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var segment in rawCookieHeader.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = segment.IndexOf('=');
            if (eq <= 0) continue;
            var k = segment[..eq].Trim();
            var v = segment[(eq + 1)..].Trim();
            if (!string.IsNullOrEmpty(k) && !string.IsNullOrEmpty(v))
            {
                parsed[k] = v;
            }
        }

        return await ValidateAndPersistCookiesAsync(parsed, null, ct);
    }

    private async Task<(bool Ok, string Message)> HandleCallbackAsync(
        string state,
        Dictionary<string, string> cookies)
    {
        string? expected;
        DateTimeOffset expiresAt;
        lock (_stateLock)
        {
            expected = _pendingState;
            expiresAt = _stateExpiresAt;
        }

        if (string.IsNullOrEmpty(expected) || DateTimeOffset.UtcNow >= expiresAt)
        {
            return (false, "授权请求已过期，请在 BiliDesk 中重新点击「用外部浏览器登录」");
        }

        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var actualBytes = Encoding.UTF8.GetBytes(state ?? string.Empty);
        if (expectedBytes.Length != actualBytes.Length
            || !CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes))
        {
            return (false, "授权校验码不匹配，已拒绝请求");
        }

        var (ok, message, nav) = await ValidateAndPersistCookiesAsync(cookies, null);
        if (ok && nav is not null)
        {
            CancelPendingAuth();
            AuthSucceeded?.Invoke(nav);
        }
        return (ok, message);
    }

    public async Task<(bool Ok, string Message, UserNavInfo? Nav)> ValidateAndPersistCookiesAsync(
        Dictionary<string, string> cookies,
        string? refreshToken,
        CancellationToken ct = default)
    {
        if (!cookies.TryGetValue("SESSDATA", out var sess) || string.IsNullOrWhiteSpace(sess))
        {
            return (false, "未检测到 B 站登录 Cookie（SESSDATA），请先在浏览器中登录 B 站后再授权", null);
        }

        var previous = _api.ExportSession();
        var incoming = new BiliSession
        {
            Cookies = new Dictionary<string, string>(cookies, StringComparer.OrdinalIgnoreCase),
            RefreshToken = refreshToken
        };

        _api.ApplySession(incoming);
        try
        {
            var nav = await _api.GetNavAsync(ct);
            if (!nav.IsLogin)
            {
                _api.ApplySession(previous);
                return (false, "登录态校验未通过，Cookie 可能已失效", null);
            }

            var finalSession = _api.ExportSession(refreshToken);
            _store.SaveSession(finalSession);
            return (true, $"欢迎回来，{nav.UserName}", nav);
        }
        catch (Exception ex)
        {
            _api.ApplySession(previous);
            return (false, $"验证登录态失败：{ex.Message}", null);
        }
    }
}
