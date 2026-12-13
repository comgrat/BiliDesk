using System.Buffers;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace BiliDesk.Services;

public sealed class LocalMediaServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly HttpClient _proxyClient;
    private readonly string _playerAssetDir;
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentDictionary<string, byte> _allowedDynamicHosts = new(StringComparer.OrdinalIgnoreCase);

    private Task? _listenTask;

    public int Port { get; }
    public string BaseUrl => $"http://127.0.0.1:{Port}";
    public string? DesktopToken { get; init; }

    public Func<string, Dictionary<string, string>, Task<(bool Ok, string Message)>>? AuthCallbackHandler { get; set; }
    public Func<bool>? IsWaitingForAuthProvider { get; set; }

    public LocalMediaServer()
    {
        Port = FindFreeTcpPort();
        _playerAssetDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Player");

        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(3),
            ConnectTimeout = TimeSpan.FromSeconds(8),
            MaxConnectionsPerServer = 24,
            EnableMultipleHttp2Connections = true,
            Expect100ContinueTimeout = TimeSpan.Zero,
            AutomaticDecompression = DecompressionMethods.None,
            AllowAutoRedirect = true
        };
        _proxyClient = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        _proxyClient.DefaultRequestHeaders.UserAgent.ParseAdd(BiliApiService.DefaultUserAgent);

        _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
    }

    public void Start()
    {
        if (_listener.IsListening) return;
        _listener.Start();
        _listenTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    public string BuildProxyUrl(string targetUrl, bool isLive = false)
    {
        if (Uri.TryCreate(targetUrl, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host))
        {
            _allowedDynamicHosts.TryAdd(uri.Host, 0);
        }
        return isLive
            ? $"{BaseUrl}/proxy?ref=live&url={Uri.EscapeDataString(targetUrl)}"
            : $"{BaseUrl}/proxy?url={Uri.EscapeDataString(targetUrl)}";
    }

    public string PlayerPageUrl => $"{BaseUrl}/player/player.html";

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await _listener.GetContextAsync().WaitAsync(ct);
            }
            catch
            {
                break;
            }

            _ = Task.Run(() => HandleRequestAsync(ctx, ct), ct);
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext ctx, CancellationToken ct)
    {
        var req = ctx.Request;
        var resp = ctx.Response;
        var path = req.Url?.AbsolutePath ?? "/";

        try
        {
            // The standalone desktop shell authorizes its private asset and media requests.
            if (DesktopToken is not null && !path.StartsWith("/auth/", StringComparison.OrdinalIgnoreCase)
                && req.Headers["X-BiliDesk"] != DesktopToken)
            {
                resp.StatusCode = 403;
                resp.Close();
                return;
            }

            // CORS headers for localhost player & companion browser extension
            var origin = req.Headers["Origin"];
            if (!string.IsNullOrEmpty(origin) && IsAllowedOrigin(origin))
            {
                resp.Headers["Access-Control-Allow-Origin"] = origin;
                resp.Headers["Access-Control-Allow-Headers"] = "Content-Type, Range";
                resp.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
                resp.Headers["Access-Control-Expose-Headers"] = "Content-Range, Content-Length, Accept-Ranges";
            }
            else
            {
                resp.Headers["Access-Control-Allow-Origin"] = BaseUrl;
                resp.Headers["Access-Control-Expose-Headers"] = "Content-Range, Content-Length, Accept-Ranges";
            }

            if (req.HttpMethod.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                resp.StatusCode = 204;
                resp.Close();
                return;
            }

            if (path.Equals("/proxy", StringComparison.OrdinalIgnoreCase))
            {
                await HandleProxyAsync(req, resp, ct);
                return;
            }

            if (path.StartsWith("/player/", StringComparison.OrdinalIgnoreCase))
            {
                await HandleStaticPlayerAssetAsync(path, resp, ct);
                return;
            }

            if (path.Equals("/auth/status", StringComparison.OrdinalIgnoreCase))
            {
                var payload = JsonSerializer.Serialize(new
                {
                    app = "BiliDesk",
                    port = Port,
                    waitingAuth = IsWaitingForAuthProvider?.Invoke() ?? false
                });
                await WriteJsonAsync(resp, 200, payload, ct);
                return;
            }

            if (path.Equals("/auth/callback", StringComparison.OrdinalIgnoreCase)
                && req.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
            {
                await HandleAuthCallbackAsync(req, resp, ct);
                return;
            }

            resp.StatusCode = 404;
            resp.Close();
        }
        catch (OperationCanceledException)
        {
            SafeClose(resp);
        }
        catch (HttpListenerException)
        {
            // Client aborted range request during seek — completely normal
            SafeClose(resp);
        }
        catch
        {
            try
            {
                resp.StatusCode = 500;
                resp.Close();
            }
            catch
            {
                // Ignore double close
            }
        }
    }

    private async Task HandleStaticPlayerAssetAsync(string path, HttpListenerResponse resp, CancellationToken ct)
    {
        var relative = path["/player/".Length..].Replace('/', Path.DirectorySeparatorChar);
        if (relative.Contains("..") || Path.IsPathRooted(relative))
        {
            resp.StatusCode = 403;
            resp.Close();
            return;
        }

        var fullPath = Path.Combine(_playerAssetDir, relative);
        if (!File.Exists(fullPath))
        {
            resp.StatusCode = 404;
            resp.Close();
            return;
        }

        resp.ContentType = Path.GetExtension(fullPath).ToLowerInvariant() switch
        {
            ".html" => "text/html; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".js" => "application/javascript; charset=utf-8",
            ".svg" => "image/svg+xml",
            _ => "application/octet-stream"
        };
        resp.Headers["Cache-Control"] = "no-store";

        var bytes = await File.ReadAllBytesAsync(fullPath, ct);
        resp.ContentLength64 = bytes.Length;
        await resp.OutputStream.WriteAsync(bytes, ct);
        resp.Close();
    }

    private async Task HandleProxyAsync(HttpListenerRequest req, HttpListenerResponse resp, CancellationToken ct)
    {
        var rawUrl = req.QueryString["url"];
        if (string.IsNullOrWhiteSpace(rawUrl)
            || !Uri.TryCreate(rawUrl, UriKind.Absolute, out var targetUri)
            || !IsAllowedBiliMediaHost(targetUri.Host))
        {
            resp.StatusCode = 400;
            resp.Close();
            return;
        }

        using var upstreamReq = new HttpRequestMessage(HttpMethod.Get, targetUri);
        var isLiveRef = string.Equals(req.QueryString["ref"], "live", StringComparison.OrdinalIgnoreCase);
        var referer = isLiveRef ? "https://live.bilibili.com/" : "https://www.bilibili.com/";
        var origin = isLiveRef ? "https://live.bilibili.com" : "https://www.bilibili.com";
        upstreamReq.Headers.Referrer = new Uri(referer);
        upstreamReq.Headers.TryAddWithoutValidation("Origin", origin);

        var rangeHeader = req.Headers["Range"];
        if (!string.IsNullOrWhiteSpace(rangeHeader))
        {
            upstreamReq.Headers.TryAddWithoutValidation("Range", rangeHeader);
        }

        bool headersSent = false;
        try
        {
            using var headerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            headerCts.CancelAfter(TimeSpan.FromSeconds(10));

            using var upstreamResp = await _proxyClient.SendAsync(
                upstreamReq,
                HttpCompletionOption.ResponseHeadersRead,
                headerCts.Token);

            resp.StatusCode = (int)upstreamResp.StatusCode;
            resp.Headers["Accept-Ranges"] = "bytes";

            if (upstreamResp.Content.Headers.ContentType is not null)
            {
                resp.ContentType = upstreamResp.Content.Headers.ContentType.ToString();
            }
            if (upstreamResp.Content.Headers.ContentRange is not null)
            {
                resp.Headers["Content-Range"] = upstreamResp.Content.Headers.ContentRange.ToString();
            }
            if (upstreamResp.Content.Headers.ContentLength is long len)
            {
                resp.ContentLength64 = len;
            }

            await using var stream = await upstreamResp.Content.ReadAsStreamAsync(headerCts.Token);
            var buffer = ArrayPool<byte>.Shared.Rent(65536);
            try
            {
                while (true)
                {
                    using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    readCts.CancelAfter(TimeSpan.FromSeconds(12));
                    int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), readCts.Token);
                    if (read == 0) break;
                    headersSent = true;
                    await resp.OutputStream.WriteAsync(buffer.AsMemory(0, read), ct);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            resp.Close();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Upstream CDN hung during connect/headers or stalled mid-body transfer
            if (!headersSent)
            {
                try
                {
                    resp.StatusCode = 504;
                    resp.Close();
                }
                catch
                {
                    SafeClose(resp);
                }
            }
            else
            {
                SafeClose(resp);
            }
        }
    }

    private async Task HandleAuthCallbackAsync(HttpListenerRequest req, HttpListenerResponse resp, CancellationToken ct)
    {
        using var reader = new StreamReader(req.InputStream, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(ct);

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var state = root.TryGetProperty("state", out var st) ? st.GetString() ?? string.Empty : string.Empty;

        var cookies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("cookies", out var cEl))
        {
            if (cEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in cEl.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.String)
                    {
                        cookies[prop.Name] = prop.Value.GetString() ?? string.Empty;
                    }
                }
            }
            else if (cEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in cEl.EnumerateArray())
                {
                    var name = item.TryGetProperty("name", out var n) ? n.GetString() : null;
                    var val = item.TryGetProperty("value", out var v) ? v.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(val))
                    {
                        cookies[name] = val;
                    }
                }
            }
        }

        if (AuthCallbackHandler is null)
        {
            await WriteJsonAsync(resp, 503, """{"ok":false,"message":"Auth handler unavailable"}""", ct);
            return;
        }

        var (ok, message) = await AuthCallbackHandler(state, cookies);
        var json = JsonSerializer.Serialize(new { ok, message });
        await WriteJsonAsync(resp, ok ? 200 : 400, json, ct);
    }

    private static bool IsAllowedOrigin(string origin)
    {
        return origin.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase)
            || origin.StartsWith("extension://", StringComparison.OrdinalIgnoreCase)
            || origin.StartsWith("moz-extension://", StringComparison.OrdinalIgnoreCase)
            || origin.StartsWith("https://www.bilibili.com", StringComparison.OrdinalIgnoreCase)
            || origin.StartsWith("https://passport.bilibili.com", StringComparison.OrdinalIgnoreCase)
            || origin.StartsWith("http://127.0.0.1:", StringComparison.OrdinalIgnoreCase);
    }

    private bool IsAllowedBiliMediaHost(string host)
    {
        if (IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip)) return false;
        if (_allowedDynamicHosts.ContainsKey(host)) return true;

        return host.EndsWith(".bilivideo.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".bilivideo.cn", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".hdslb.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".acgvideo.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".bilibili.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".biliapi.net", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".akamaized.net", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".mcdn.bilivideo.cn", StringComparison.OrdinalIgnoreCase)
            || host.Contains("bilivideo", StringComparison.OrdinalIgnoreCase)
            || host.Contains("bililive", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task WriteJsonAsync(HttpListenerResponse resp, int statusCode, string json, CancellationToken ct)
    {
        resp.StatusCode = statusCode;
        resp.ContentType = "application/json; charset=utf-8";
        var bytes = Encoding.UTF8.GetBytes(json);
        resp.ContentLength64 = bytes.Length;
        await resp.OutputStream.WriteAsync(bytes, ct);
        resp.Close();
    }

    private static int FindFreeTcpPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static void SafeClose(HttpListenerResponse resp)
    {
        try { resp.Abort(); } catch { }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _listener.Stop(); } catch { }
        try { _listener.Close(); } catch { }
        _proxyClient.Dispose();
        _cts.Dispose();
    }
}
