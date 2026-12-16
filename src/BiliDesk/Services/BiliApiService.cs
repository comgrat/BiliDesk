using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BiliDesk.Helpers;
using BiliDesk.Models;

namespace BiliDesk.Services;

public sealed partial class BiliApiService : IDisposable
{
    public const string DefaultUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private static readonly Uri BilibiliCookieUri = new("https://www.bilibili.com/");
    private static readonly Uri ApiCookieUri = new("https://api.bilibili.com/");
    private static readonly Uri PassportCookieUri = new("https://passport.bilibili.com/");

    private readonly CookieContainer _cookieContainer = new();
    private readonly HttpClient _http;
    private readonly HttpClient _redirectHttp;
    private readonly SemaphoreSlim _wbiLock = new(1, 1);

    private string _imgKey = string.Empty;
    private string _subKey = string.Empty;
    private DateTimeOffset _wbiFetchedAt = DateTimeOffset.MinValue;
    private bool _guestCookiesInitialized;

    public BiliApiService()
    {
        var handler = new SocketsHttpHandler
        {
            CookieContainer = _cookieContainer,
            UseCookies = true,
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            AllowAutoRedirect = true
        };

        _http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(DefaultUserAgent);
        _http.DefaultRequestHeaders.Referrer = new Uri("https://www.bilibili.com/");
        _http.DefaultRequestHeaders.Add("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.8");

        var redirectHandler = new SocketsHttpHandler
        {
            UseCookies = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        };
        _redirectHttp = new HttpClient(redirectHandler)
        {
            Timeout = TimeSpan.FromSeconds(12)
        };
        _redirectHttp.DefaultRequestHeaders.UserAgent.ParseAdd(DefaultUserAgent);
        _redirectHttp.DefaultRequestHeaders.Add("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.8");
    }

    public CookieContainer CookieContainer => _cookieContainer;

    public void ApplySession(BiliSession? session)
    {
        ClearCookies();
        if (session?.Cookies is null) return;

        foreach (var kv in session.Cookies)
        {
            if (string.IsNullOrWhiteSpace(kv.Key) || string.IsNullOrWhiteSpace(kv.Value)) continue;
            AddCookieSafe(kv.Key.Trim(), kv.Value.Trim());
        }

        if (session.Cookies.ContainsKey("buvid3"))
        {
            _guestCookiesInitialized = true;
        }
    }

    public BiliSession ExportSession(string? refreshToken = null)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var uri in new[] { BilibiliCookieUri, ApiCookieUri, PassportCookieUri })
        {
            foreach (Cookie c in _cookieContainer.GetCookies(uri))
            {
                if (!string.IsNullOrWhiteSpace(c.Name) && !string.IsNullOrWhiteSpace(c.Value))
                {
                    dict[c.Name] = c.Value;
                }
            }
        }

        return new BiliSession
        {
            Cookies = dict,
            RefreshToken = refreshToken,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    public void ClearCookies()
    {
        foreach (var uri in new[] { BilibiliCookieUri, ApiCookieUri, PassportCookieUri })
        {
            foreach (Cookie c in _cookieContainer.GetCookies(uri))
            {
                c.Expired = true;
            }
        }
        _guestCookiesInitialized = false;
    }

    public string? GetCookieValue(string name)
    {
        var cookie = _cookieContainer.GetCookies(BilibiliCookieUri)[name]
            ?? _cookieContainer.GetCookies(ApiCookieUri)[name];
        return cookie?.Value;
    }

    private void AddCookieSafe(string name, string value)
    {
        try
        {
            var sanitized = value.Replace(";", "%3B").Replace(",", "%2C");
            _cookieContainer.Add(new Cookie(name, sanitized, "/", ".bilibili.com"));
        }
        catch
        {
            // Ignore malformed cookie values
        }
    }

    public async Task EnsureGuestCookiesAsync(CancellationToken ct = default)
    {
        if (_guestCookiesInitialized && !string.IsNullOrEmpty(GetCookieValue("buvid3"))) return;

        try
        {
            using var resp = await _http.GetAsync("https://api.bilibili.com/x/frontend/finger/spi", ct);
            if (resp.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                if (doc.RootElement.TryGetProperty("data", out var data))
                {
                    var b3 = GetString(data, "b_3");
                    var b4 = GetString(data, "b_4");
                    if (!string.IsNullOrEmpty(b3)) AddCookieSafe("buvid3", b3);
                    if (!string.IsNullOrEmpty(b4)) AddCookieSafe("buvid4", b4);
                    AddCookieSafe("b_nut", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
                }
            }
        }
        catch
        {
            // Non-fatal fallback
        }
        finally
        {
            _guestCookiesInitialized = true;
        }
    }

    public async Task<UserNavInfo> GetNavAsync(CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        using var resp = await _http.GetAsync("https://api.bilibili.com/x/web-interface/nav", ct);
        resp.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        var nav = new UserNavInfo();

        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
        {
            return nav;
        }

        if (data.TryGetProperty("wbi_img", out var wbiImg) && wbiImg.ValueKind == JsonValueKind.Object)
        {
            nav.ImgKey = WbiSigner.ExtractKeyFromUrl(GetString(wbiImg, "img_url"));
            nav.SubKey = WbiSigner.ExtractKeyFromUrl(GetString(wbiImg, "sub_url"));
            if (!string.IsNullOrEmpty(nav.ImgKey) && !string.IsNullOrEmpty(nav.SubKey))
            {
                _imgKey = nav.ImgKey;
                _subKey = nav.SubKey;
                _wbiFetchedAt = DateTimeOffset.UtcNow;
            }
        }

        nav.IsLogin = GetBool(data, "isLogin");
        if (nav.IsLogin)
        {
            nav.Mid = GetInt64(data, "mid");
            nav.UserName = GetString(data, "uname");
            nav.FaceUrl = NormalizeUrl(GetString(data, "face"));
            nav.Coins = GetDouble(data, "money");
            nav.VipStatus = GetInt32(data, "vipStatus");

            if (data.TryGetProperty("level_info", out var lvl) && lvl.ValueKind == JsonValueKind.Object)
            {
                nav.Level = GetInt32(lvl, "current_level");
            }
            if (data.TryGetProperty("vip_label", out var vipLabel) && vipLabel.ValueKind == JsonValueKind.Object)
            {
                nav.VipLabel = GetString(vipLabel, "text");
            }
        }

        return nav;
    }

    private async Task EnsureWbiKeysAsync(CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(_imgKey)
            && !string.IsNullOrEmpty(_subKey)
            && DateTimeOffset.UtcNow - _wbiFetchedAt < TimeSpan.FromHours(6))
        {
            return;
        }

        await _wbiLock.WaitAsync(ct);
        try
        {
            if (!string.IsNullOrEmpty(_imgKey)
                && !string.IsNullOrEmpty(_subKey)
                && DateTimeOffset.UtcNow - _wbiFetchedAt < TimeSpan.FromHours(6))
            {
                return;
            }

            await GetNavAsync(ct);
        }
        finally
        {
            _wbiLock.Release();
        }
    }

    private async Task<JsonDocument> GetWbiJsonAsync(
        string endpoint,
        Dictionary<string, string> queryParams,
        CancellationToken ct,
        bool isLive = false,
        string? liveReferer = null)
    {
        await EnsureGuestCookiesAsync(ct);
        await EnsureWbiKeysAsync(ct);

        var signedQuery = WbiSigner.SignQuery(queryParams, _imgKey, _subKey);
        var url = $"{endpoint}?{signedQuery}";
        if (isLive)
        {
            using var req = CreateLiveRequest(HttpMethod.Get, url, liveReferer);
            using var liveResp = await _http.SendAsync(req, ct);
            liveResp.EnsureSuccessStatusCode();
            return JsonDocument.Parse(await liveResp.Content.ReadAsStringAsync(ct));
        }

        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadAsStringAsync(ct);
        return JsonDocument.Parse(body);
    }

    private void InvalidateWbiKeys()
    {
        _imgKey = string.Empty;
        _subKey = string.Empty;
        _wbiFetchedAt = DateTimeOffset.MinValue;
    }

    public async Task<List<VideoCard>> GetRecommendedFeedAsync(int freshIdx = 1, int pageSize = 20, CancellationToken ct = default)
    {
        try
        {
            var query = new Dictionary<string, string>
            {
                ["y_num"] = "4",
                ["fresh_type"] = "4",
                ["feed_version"] = "V8",
                ["fresh_idx_1h"] = freshIdx.ToString(),
                ["fetch_row"] = "1",
                ["fresh_idx"] = freshIdx.ToString(),
                ["brush"] = "1",
                ["homepage_ver"] = "1",
                ["ps"] = pageSize.ToString()
            };

            using var doc = await GetWbiJsonAsync(
                "https://api.bilibili.com/x/web-interface/wbi/index/top/feed/rcmd",
                query,
                ct);

            var list = new List<VideoCard>();
            if (GetInt32(doc.RootElement, "code") == 0
                && doc.RootElement.TryGetProperty("data", out var data)
                && data.TryGetProperty("item", out var items)
                && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray())
                {
                    var card = ParseFeedItem(item);
                    if (card is not null) list.Add(card);
                }
            }

            if (list.Count > 0) return list;
        }
        catch
        {
            // Fall back to popular feed if rcmd is rate-limited
        }

        return await GetPopularAsync(freshIdx, pageSize, ct);
    }

    public async Task<List<VideoCard>> GetPopularAsync(int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        var url = $"https://api.bilibili.com/x/web-interface/popular?ps={pageSize}&pn={Math.Max(1, page)}";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var list = new List<VideoCard>();
        if (doc.RootElement.TryGetProperty("data", out var data)
            && data.TryGetProperty("list", out var items)
            && items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                var card = ParseArchiveCard(item);
                if (card is not null) list.Add(card);
            }
        }
        return list;
    }

    public async Task<List<VideoCard>> SearchVideosAsync(
        string keyword,
        string order = "totalrank",
        int page = 1,
        int pageSize = 24,
        CancellationToken ct = default)
    {
        var query = new Dictionary<string, string>
        {
            ["search_type"] = "video",
            ["keyword"] = keyword,
            ["order"] = order,
            ["page"] = Math.Max(1, page).ToString(),
            ["page_size"] = pageSize.ToString()
        };

        using var doc = await GetWbiJsonAsync(
            "https://api.bilibili.com/x/web-interface/wbi/search/type",
            query,
            ct);

        var list = new List<VideoCard>();
        if (doc.RootElement.TryGetProperty("data", out var data)
            && data.TryGetProperty("result", out var results)
            && results.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in results.EnumerateArray())
            {
                var bvid = GetString(item, "bvid");
                if (string.IsNullOrWhiteSpace(bvid)) continue;

                var rawTitle = GetString(item, "title");
                var cleanTitle = WebUtility.HtmlDecode(HtmlTagRegex().Replace(rawTitle, string.Empty));
                var durationStr = GetString(item, "duration");

                list.Add(new VideoCard
                {
                    Aid = GetInt64(item, "aid"),
                    Bvid = bvid,
                    Title = cleanTitle,
                    CoverUrl = NormalizeUrl(GetString(item, "pic")),
                    AuthorName = GetString(item, "author"),
                    AuthorMid = GetInt64(item, "mid"),
                    AuthorFace = NormalizeUrl(GetString(item, "upic")),
                    ViewCount = GetInt64(item, "play"),
                    DanmakuCount = GetInt64(item, "video_review"),
                    DurationSeconds = ParseDurationString(durationStr),
                    PubDate = GetInt64(item, "pubdate"),
                    Badge = GetString(item, "typename")
                });
            }
        }
        return list;
    }

    public async Task<FeedPageResult> GetDynamicVideosAsync(string? offset = null, CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        var url = "https://api.bilibili.com/x/polymer/web-dynamic/v1/feed/all?type=video";
        if (!string.IsNullOrWhiteSpace(offset))
        {
            url += $"&offset={Uri.EscapeDataString(offset)}";
        }

        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var result = new FeedPageResult();
        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("data", out var data))
        {
            return result;
        }

        result.NextOffset = GetString(data, "offset");
        result.HasMore = GetBool(data, "has_more");

        if (data.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                if (!item.TryGetProperty("modules", out var modules)) continue;
                var authorName = string.Empty;
                long authorMid = 0;
                var authorFace = string.Empty;
                long pubTs = 0;

                if (modules.TryGetProperty("module_author", out var modAuthor))
                {
                    authorName = GetString(modAuthor, "name");
                    authorMid = GetInt64(modAuthor, "mid");
                    authorFace = NormalizeUrl(GetString(modAuthor, "face"));
                    pubTs = GetInt64(modAuthor, "pub_ts");
                }

                if (modules.TryGetProperty("module_dynamic", out var modDyn)
                    && modDyn.TryGetProperty("major", out var major)
                    && major.ValueKind == JsonValueKind.Object
                    && major.TryGetProperty("archive", out var archive)
                    && archive.ValueKind == JsonValueKind.Object)
                {
                    var bvid = GetString(archive, "bvid");
                    if (string.IsNullOrWhiteSpace(bvid)) continue;

                    long views = 0;
                    long danmaku = 0;
                    if (archive.TryGetProperty("stat", out var stat))
                    {
                        views = ParseChineseCount(GetString(stat, "play"));
                        danmaku = ParseChineseCount(GetString(stat, "danmaku"));
                    }

                    result.Items.Add(new VideoCard
                    {
                        Aid = long.TryParse(GetString(archive, "aid"), out var aid) ? aid : 0,
                        Bvid = bvid,
                        Title = GetString(archive, "title"),
                        CoverUrl = NormalizeUrl(GetString(archive, "cover")),
                        AuthorName = authorName,
                        AuthorMid = authorMid,
                        AuthorFace = authorFace,
                        ViewCount = views,
                        DanmakuCount = danmaku,
                        DurationSeconds = ParseDurationString(GetString(archive, "duration_text")),
                        PubDate = pubTs,
                        Badge = archive.TryGetProperty("badge", out var badgeObj) ? GetString(badgeObj, "text") : string.Empty
                    });
                }
            }
        }

        return result;
    }

    public async Task<List<VideoCard>> GetWatchLaterAsync(CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        using var resp = await _http.GetAsync("https://api.bilibili.com/x/v2/history/toview/web", ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var list = new List<VideoCard>();
        if (GetInt32(doc.RootElement, "code") == 0
            && doc.RootElement.TryGetProperty("data", out var data)
            && data.TryGetProperty("list", out var items)
            && items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                var card = ParseArchiveCard(item);
                if (card is not null) list.Add(card);
            }
        }
        return list;
    }

    public async Task<FeedPageResult> GetHistoryAsync(long max = 0, long viewAt = 0, int pageSize = 24, CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        var url = $"https://api.bilibili.com/x/web-interface/history/cursor?type=archive&ps={pageSize}&max={max}&view_at={viewAt}";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var result = new FeedPageResult();
        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("data", out var data))
        {
            return result;
        }

        if (data.TryGetProperty("cursor", out var cursor))
        {
            result.NextMax = GetInt64(cursor, "max");
            result.NextViewAt = GetInt64(cursor, "view_at");
        }

        if (data.TryGetProperty("list", out var items) && items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                string bvid = string.Empty;
                long aid = 0;
                long cid = 0;
                if (item.TryGetProperty("history", out var hist))
                {
                    bvid = GetString(hist, "bvid");
                    aid = GetInt64(hist, "oid");
                    cid = GetInt64(hist, "cid");
                }
                if (string.IsNullOrWhiteSpace(bvid)) continue;

                var progress = GetInt32(item, "progress");
                var duration = GetInt32(item, "duration");
                var badge = progress == -1
                    ? "已看完"
                    : progress > 0
                        ? $"看到 {VideoCard.FormatDuration(progress)}"
                        : string.Empty;

                result.Items.Add(new VideoCard
                {
                    Aid = aid,
                    Bvid = bvid,
                    Cid = cid,
                    Title = GetString(item, "title"),
                    CoverUrl = NormalizeUrl(GetString(item, "cover")),
                    AuthorName = GetString(item, "author_name"),
                    AuthorMid = GetInt64(item, "author_mid"),
                    AuthorFace = NormalizeUrl(GetString(item, "author_face")),
                    DurationSeconds = duration,
                    PubDate = GetInt64(item, "view_at"),
                    Badge = badge
                });
            }
            result.HasMore = result.Items.Count >= pageSize;
        }

        return result;
    }

    public async Task<List<FavoriteFolder>> GetFavoriteFoldersAsync(long mid, long? checkAid = null, CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        var url = checkAid.HasValue && checkAid.Value > 0
            ? $"https://api.bilibili.com/x/v3/fav/folder/created/list-all?up_mid={mid}&type=2&rid={checkAid.Value}"
            : $"https://api.bilibili.com/x/v3/fav/folder/created/list-all?up_mid={mid}";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var list = new List<FavoriteFolder>();
        if (GetInt32(doc.RootElement, "code") == 0
            && doc.RootElement.TryGetProperty("data", out var data)
            && data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("list", out var items)
            && items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                list.Add(new FavoriteFolder
                {
                    Id = GetInt64(item, "id"),
                    Title = GetString(item, "title"),
                    MediaCount = GetInt32(item, "media_count"),
                    IsSelected = GetInt32(item, "fav_state") == 1
                });
            }
        }
        return list;
    }

    public async Task<FeedPageResult> GetFavoriteResourcesAsync(long mediaId, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        var url = $"https://api.bilibili.com/x/v3/fav/resource/list?media_id={mediaId}&pn={page}&ps={pageSize}&platform=web";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var result = new FeedPageResult();
        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object)
        {
            return result;
        }

        result.HasMore = GetBool(data, "has_more");
        if (data.TryGetProperty("medias", out var medias) && medias.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in medias.EnumerateArray())
            {
                var bvid = GetString(item, "bvid");
                if (string.IsNullOrWhiteSpace(bvid)) continue;

                var authorName = string.Empty;
                long authorMid = 0;
                var authorFace = string.Empty;
                if (item.TryGetProperty("upper", out var upper))
                {
                    authorName = GetString(upper, "name");
                    authorMid = GetInt64(upper, "mid");
                    authorFace = NormalizeUrl(GetString(upper, "face"));
                }

                long views = 0, danmaku = 0;
                if (item.TryGetProperty("cnt_info", out var cnt))
                {
                    views = GetInt64(cnt, "play");
                    danmaku = GetInt64(cnt, "danmaku");
                }

                result.Items.Add(new VideoCard
                {
                    Aid = GetInt64(item, "id"),
                    Bvid = bvid,
                    Title = GetString(item, "title"),
                    CoverUrl = NormalizeUrl(GetString(item, "cover")),
                    AuthorName = authorName,
                    AuthorMid = authorMid,
                    AuthorFace = authorFace,
                    ViewCount = views,
                    DanmakuCount = danmaku,
                    DurationSeconds = GetInt32(item, "duration"),
                    PubDate = GetInt64(item, "fav_time")
                });
            }
        }
        return result;
    }

    public async Task<VideoDetail?> GetVideoDetailAsync(string bvidOrAid, CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        string url = bvidOrAid.StartsWith("av", StringComparison.OrdinalIgnoreCase)
            ? $"https://api.bilibili.com/x/web-interface/view?aid={bvidOrAid[2..]}"
            : $"https://api.bilibili.com/x/web-interface/view?bvid={Uri.EscapeDataString(bvidOrAid)}";

        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var detail = new VideoDetail
        {
            Aid = GetInt64(data, "aid"),
            Bvid = GetString(data, "bvid"),
            Cid = GetInt64(data, "cid"),
            Title = GetString(data, "title"),
            Description = GetString(data, "desc"),
            CoverUrl = NormalizeUrl(GetString(data, "pic")),
            TypeName = GetString(data, "tname"),
            PubDate = GetInt64(data, "pubdate"),
            DurationSeconds = GetInt32(data, "duration")
        };

        if (data.TryGetProperty("owner", out var owner))
        {
            detail.OwnerMid = GetInt64(owner, "mid");
            detail.OwnerName = GetString(owner, "name");
            detail.OwnerFace = NormalizeUrl(GetString(owner, "face"));
        }

        if (data.TryGetProperty("stat", out var stat))
        {
            detail.ViewCount = GetInt64(stat, "view");
            detail.DanmakuCount = GetInt64(stat, "danmaku");
            detail.ReplyCount = GetInt64(stat, "reply");
            detail.FavoriteCount = GetInt64(stat, "favorite");
            detail.CoinCount = GetInt64(stat, "coin");
            detail.LikeCount = GetInt64(stat, "like");
            detail.ShareCount = GetInt64(stat, "share");
        }

        if (data.TryGetProperty("dimension", out var dimObj) && dimObj.ValueKind == JsonValueKind.Object)
        {
            var (dw, dh) = ParseDimension(dimObj);
            detail.DimensionWidth = dw;
            detail.DimensionHeight = dh;
        }

        if (data.TryGetProperty("pages", out var pages) && pages.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in pages.EnumerateArray())
            {
                int pw = 0, ph = 0;
                if (p.TryGetProperty("dimension", out var pDim) && pDim.ValueKind == JsonValueKind.Object)
                {
                    (pw, ph) = ParseDimension(pDim);
                }

                detail.Pages.Add(new VideoPageItem
                {
                    Cid = GetInt64(p, "cid"),
                    Page = GetInt32(p, "page"),
                    PartTitle = GetString(p, "part"),
                    DurationSeconds = GetInt32(p, "duration"),
                    DimensionWidth = pw,
                    DimensionHeight = ph
                });
            }
        }

        if (data.TryGetProperty("ugc_season", out var seasonObj) && seasonObj.ValueKind == JsonValueKind.Object)
        {
            detail.Collection = ParseVideoCollection(seasonObj);
        }

        return detail;
    }

    private static (int Width, int Height) ParseDimension(JsonElement dim)
    {
        var w = GetInt32(dim, "width");
        var h = GetInt32(dim, "height");
        var rotate = GetInt32(dim, "rotate");
        if (rotate is 1 or 90 or 270)
        {
            (w, h) = (h, w);
        }
        return (Math.Max(0, w), Math.Max(0, h));
    }

    private static VideoCollectionInfo? ParseVideoCollection(JsonElement seasonObj)
    {
        var info = new VideoCollectionInfo
        {
            SeasonId = GetInt64(seasonObj, "id"),
            Title = GetString(seasonObj, "title"),
            TotalCount = GetInt32(seasonObj, "ep_count")
        };

        int globalIndex = 0;
        if (seasonObj.TryGetProperty("sections", out var sections) && sections.ValueKind == JsonValueKind.Array)
        {
            foreach (var sec in sections.EnumerateArray())
            {
                var section = new VideoCollectionSection
                {
                    Id = GetInt64(sec, "id"),
                    Title = GetString(sec, "title")
                };

                if (sec.TryGetProperty("episodes", out var eps) && eps.ValueKind == JsonValueKind.Array)
                {
                    foreach (var ep in eps.EnumerateArray())
                    {
                        var bvid = GetString(ep, "bvid");
                        var aid = GetInt64(ep, "aid");
                        if (string.IsNullOrWhiteSpace(bvid) && aid <= 0) continue;

                        int dur = GetInt32(ep, "duration");
                        string coverUrl = NormalizeUrl(GetString(ep, "cover"));
                        if (ep.TryGetProperty("arc", out var arc) && arc.ValueKind == JsonValueKind.Object)
                        {
                            if (dur <= 0) dur = GetInt32(arc, "duration");
                            if (string.IsNullOrEmpty(coverUrl)) coverUrl = NormalizeUrl(GetString(arc, "pic"));
                        }
                        if (dur <= 0 && ep.TryGetProperty("page", out var epPage) && epPage.ValueKind == JsonValueKind.Object)
                        {
                            dur = GetInt32(epPage, "duration");
                        }

                        var epTitle = GetString(ep, "title");
                        if (string.IsNullOrWhiteSpace(epTitle) && ep.TryGetProperty("arc", out var arcT) && arcT.ValueKind == JsonValueKind.Object)
                        {
                            epTitle = GetString(arcT, "title");
                        }

                        globalIndex++;
                        section.Episodes.Add(new VideoCollectionEpisode
                        {
                            Id = GetInt64(ep, "id"),
                            Aid = aid,
                            Cid = GetInt64(ep, "cid"),
                            Bvid = bvid,
                            Title = epTitle,
                            CoverUrl = coverUrl,
                            DurationSeconds = dur,
                            SectionTitle = section.Title,
                            Index = globalIndex
                        });
                    }
                }

                if (section.Episodes.Count > 0)
                {
                    info.Sections.Add(section);
                }
            }
        }

        if (globalIndex == 0) return null;
        if (info.TotalCount <= 0) info.TotalCount = globalIndex;
        return info;
    }

    public async Task<List<VideoCard>> GetRelatedVideosAsync(string bvid, CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        using var resp = await _http.GetAsync(
            $"https://api.bilibili.com/x/web-interface/archive/related?bvid={Uri.EscapeDataString(bvid)}", ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var list = new List<VideoCard>();
        if (GetInt32(doc.RootElement, "code") == 0
            && doc.RootElement.TryGetProperty("data", out var data)
            && data.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in data.EnumerateArray())
            {
                var card = ParseArchiveCard(item);
                if (card is not null) list.Add(card);
            }
        }
        return list;
    }

    public async Task<PlayUrlInfo?> GetPlayUrlAsync(string bvid, long cid, int quality = 80, CancellationToken ct = default)
    {
        var query = new Dictionary<string, string>
        {
            ["bvid"] = bvid,
            ["cid"] = cid.ToString(),
            ["qn"] = quality.ToString(),
            ["fnval"] = "4048",
            ["fnver"] = "0",
            ["fourk"] = "1"
        };

        using var doc = await GetWbiJsonAsync(
            "https://api.bilibili.com/x/player/wbi/playurl",
            query,
            ct);

        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var info = new PlayUrlInfo
        {
            CurrentQuality = GetInt32(data, "quality")
        };

        var availableVideoIds = new HashSet<int>();
        if (data.TryGetProperty("dash", out var dash) && dash.ValueKind == JsonValueKind.Object)
        {
            if (dash.TryGetProperty("video", out var videos) && videos.ValueKind == JsonValueKind.Array)
            {
                foreach (var v in videos.EnumerateArray())
                {
                    var stream = ParseDashStream(v);
                    if (stream is not null)
                    {
                        info.VideoStreams.Add(stream);
                        availableVideoIds.Add(stream.Id);
                    }
                }
            }
            if (dash.TryGetProperty("audio", out var audios) && audios.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in audios.EnumerateArray())
                {
                    var stream = ParseDashStream(a);
                    if (stream is not null) info.AudioStreams.Add(stream);
                }
            }
        }

        if (data.TryGetProperty("durl", out var durls) && durls.ValueKind == JsonValueKind.Array)
        {
            foreach (var d in durls.EnumerateArray())
            {
                var url = GetString(d, "url");
                if (!string.IsNullOrWhiteSpace(url))
                {
                    info.FallbackMp4Url = url;
                    break;
                }
            }
        }

        if (data.TryGetProperty("accept_quality", out var qIds) && qIds.ValueKind == JsonValueKind.Array
            && data.TryGetProperty("accept_description", out var qDescs) && qDescs.ValueKind == JsonValueKind.Array)
        {
            int count = Math.Min(qIds.GetArrayLength(), qDescs.GetArrayLength());
            for (int i = 0; i < count; i++)
            {
                var qid = qIds[i].GetInt32();
                var label = qDescs[i].GetString() ?? $"{qid}P";
                info.AvailableQualities.Add(new QualityOption
                {
                    QualityId = qid,
                    Label = label,
                    IsAvailable = availableVideoIds.Count == 0 || availableVideoIds.Contains(qid)
                });
            }
        }

        return info;
    }

    public Task<List<DanmakuItem>> GetDanmakuAsync(long cid, int durationSeconds = 360, CancellationToken ct = default)
        => GetDanmakuAsync(cid, durationSeconds, aid: 0, ct);

    public async Task<List<DanmakuItem>> GetDanmakuAsync(long cid, int durationSeconds, long aid, CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        var all = new List<DanmakuItem>();
        int segmentCount = Math.Clamp((int)Math.Ceiling(Math.Max(1, durationSeconds) / 360.0), 1, 10);

        // Fetch DmWebViewReply metadata first to discover accurate segment count and special/BAS danmaku packages.
        DanmakuViewMeta? viewMeta = null;
        try
        {
            var viewUrl = aid > 0
                ? $"https://api.bilibili.com/x/v2/dm/web/view?type=1&oid={cid}&pid={aid}"
                : $"https://api.bilibili.com/x/v2/dm/web/view?type=1&oid={cid}";
            using var viewResp = await _http.GetAsync(viewUrl, ct);
            if (viewResp.IsSuccessStatusCode)
            {
                var viewBytes = await viewResp.Content.ReadAsByteArrayAsync(ct);
                if (viewBytes.Length > 0)
                {
                    viewMeta = ProtobufDanmakuDecoder.DecodeViewReply(viewBytes);
                    if (viewMeta.SegmentTotal > 0)
                    {
                        segmentCount = Math.Clamp(viewMeta.SegmentTotal, 1, 16);
                    }
                }
            }
        }
        catch
        {
            // Non-fatal; continue with standard segmented fetch
        }

        // Try Protobuf segments first (modern Bilibili API, includes normal + Mode 6 + Mode 7)
        for (int idx = 1; idx <= segmentCount; idx++)
        {
            try
            {
                var url = $"https://api.bilibili.com/x/v2/dm/web/seg.so?type=1&oid={cid}&segment_index={idx}";
                using var resp = await _http.GetAsync(url, ct);
                if (!resp.IsSuccessStatusCode) break;
                var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
                if (bytes.Length == 0) break;

                var decoded = ProtobufDanmakuDecoder.DecodeSegment(bytes);
                all.AddRange(decoded);
            }
            catch
            {
                break;
            }
        }

        // Fetch special / BAS advanced danmaku packages referenced by DmWebViewReply.specialDms
        if (viewMeta is { SpecialDmUrls.Count: > 0 })
        {
            var seenIds = new HashSet<long>(all.Where(d => d.Id > 0).Select(d => d.Id));
            foreach (var rawSpecUrl in viewMeta.SpecialDmUrls.Take(5))
            {
                if (!TryNormalizeTrustedAssetUrl(rawSpecUrl, out var specUrl)) continue;
                try
                {
                    using var specResp = await _http.GetAsync(specUrl, ct);
                    if (!specResp.IsSuccessStatusCode) continue;
                    var specBytes = await specResp.Content.ReadAsByteArrayAsync(ct);
                    if (specBytes.Length == 0 || specBytes.Length > 4 * 1024 * 1024) continue;
                    foreach (var elem in ProtobufDanmakuDecoder.DecodeSegment(specBytes))
                    {
                        if (elem.Id <= 0 || seenIds.Add(elem.Id))
                        {
                            all.Add(elem);
                        }
                    }
                }
                catch
                {
                    // Ignore individual special danmaku package errors
                }
            }
        }

        // Fallback to XML endpoint if protobuf returned empty
        if (all.Count == 0)
        {
            try
            {
                var xmlUrl = $"https://comment.bilibili.com/{cid}.xml";
                using var resp = await _http.GetAsync(xmlUrl, ct);
                if (resp.IsSuccessStatusCode)
                {
                    var rawBytes = await resp.Content.ReadAsByteArrayAsync(ct);
                    var xmlText = TryDecompressDeflateToUtf8(rawBytes);
                    var xdoc = XDocument.Parse(xmlText);
                    foreach (var d in xdoc.Descendants("d"))
                    {
                        var p = d.Attribute("p")?.Value;
                        if (string.IsNullOrEmpty(p)) continue;
                        var parts = p.Split(',');
                        if (parts.Length < 4) continue;

                        if (double.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var t))
                        {
                            _ = int.TryParse(parts[1], out var mode);
                            _ = int.TryParse(parts[2], out var fontSize);
                            _ = uint.TryParse(parts[3], out var color);
                            int pool = parts.Length > 5 && int.TryParse(parts[5], out var parsedPool) ? parsedPool : 0;
                            all.Add(new DanmakuItem
                            {
                                TimeSeconds = t,
                                Mode = mode == 0 ? 1 : mode,
                                FontSize = fontSize == 0 ? 25 : fontSize,
                                Color = color == 0 ? 0xFFFFFF : color,
                                Pool = pool,
                                Content = d.Value
                            });
                        }
                    }
                }
            }
            catch
            {
                // Ignore fallback failure
            }
        }

        all.Sort((a, b) => a.TimeSeconds.CompareTo(b.TimeSeconds));
        return all;
    }

    public async Task<List<SubtitleTrack>> GetPlayerSubtitlesAsync(long aid, string? bvid, long cid, CancellationToken ct = default)
    {
        var tracks = new List<SubtitleTrack>();
        if (cid <= 0 || (aid <= 0 && string.IsNullOrWhiteSpace(bvid))) return tracks;

        var query = new Dictionary<string, string>
        {
            ["cid"] = cid.ToString()
        };
        if (!string.IsNullOrWhiteSpace(bvid)) query["bvid"] = bvid;
        else query["aid"] = aid.ToString();

        JsonDocument? doc = null;
        try
        {
            doc = await GetWbiJsonAsync("https://api.bilibili.com/x/player/wbi/v2", query, ct);
            if (GetInt32(doc.RootElement, "code") != 0)
            {
                doc.Dispose();
                doc = null;
            }
        }
        catch
        {
            doc?.Dispose();
            doc = null;
        }

        if (doc is null)
        {
            try
            {
                await EnsureGuestCookiesAsync(ct);
                var fallbackUrl = !string.IsNullOrWhiteSpace(bvid)
                    ? $"https://api.bilibili.com/x/player/v2?bvid={Uri.EscapeDataString(bvid)}&cid={cid}"
                    : $"https://api.bilibili.com/x/player/v2?aid={aid}&cid={cid}";
                using var resp = await _http.GetAsync(fallbackUrl, ct);
                if (resp.IsSuccessStatusCode)
                {
                    doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                }
            }
            catch
            {
                return tracks;
            }
        }

        if (doc is null) return tracks;
        using (doc)
        {
            if (GetInt32(doc.RootElement, "code") != 0
                || !doc.RootElement.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.Object
                || !data.TryGetProperty("subtitle", out var subObj)
                || subObj.ValueKind != JsonValueKind.Object
                || !subObj.TryGetProperty("subtitles", out var subs)
                || subs.ValueKind != JsonValueKind.Array)
            {
                return tracks;
            }

            foreach (var item in subs.EnumerateArray())
            {
                var rawUrl = GetString(item, "subtitle_url");
                if (!TryNormalizeTrustedAssetUrl(rawUrl, out var url)) continue;
                var lan = GetString(item, "lan");
                var lanDoc = GetString(item, "lan_doc");
                if (string.IsNullOrWhiteSpace(lanDoc)) lanDoc = string.IsNullOrWhiteSpace(lan) ? "默认字幕" : lan;
                var type = GetInt32(item, "type");
                var aiType = GetInt32(item, "ai_type");
                var isAi = type == 1 || aiType > 0 || lan.StartsWith("ai-", StringComparison.OrdinalIgnoreCase);

                tracks.Add(new SubtitleTrack
                {
                    Id = GetInt64(item, "id"),
                    Lan = lan,
                    LanDoc = lanDoc,
                    SubtitleUrl = url,
                    IsAi = isAi
                });
            }
        }

        return tracks;
    }

    public async Task<List<SubtitleCue>> GetSubtitleCuesAsync(string subtitleUrl, CancellationToken ct = default)
    {
        var cues = new List<SubtitleCue>();
        if (!TryNormalizeTrustedAssetUrl(subtitleUrl, out var safeUrl)) return cues;

        using var req = new HttpRequestMessage(HttpMethod.Get, safeUrl);
        using var resp = await _http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return cues;

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        if (!doc.RootElement.TryGetProperty("body", out var body) || body.ValueKind != JsonValueKind.Array)
        {
            return cues;
        }

        foreach (var item in body.EnumerateArray())
        {
            var content = GetString(item, "content");
            if (string.IsNullOrWhiteSpace(content)) continue;
            var from = GetDouble(item, "from");
            var to = GetDouble(item, "to");
            if (!double.IsFinite(from) || !double.IsFinite(to) || to <= from) continue;
            var location = GetInt32(item, "location");
            cues.Add(new SubtitleCue
            {
                From = from,
                To = to,
                Location = location > 0 ? location : 2,
                Content = content.Trim()
            });
        }

        cues.Sort((a, b) => a.From.CompareTo(b.From));
        return cues;
    }

    private static bool TryNormalizeTrustedAssetUrl(string? rawUrl, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(rawUrl)) return false;
        var url = NormalizeUrl(rawUrl.Trim());
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)) return false;
        var host = uri.Host;
        if (!(host.Equals("hdslb.com", StringComparison.OrdinalIgnoreCase)
              || host.EndsWith(".hdslb.com", StringComparison.OrdinalIgnoreCase)
              || host.Equals("bilibili.com", StringComparison.OrdinalIgnoreCase)
              || host.EndsWith(".bilibili.com", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }
        normalized = uri.AbsoluteUri;
        return true;
    }

    public async Task<List<CommentItem>> GetCommentsAsync(long aid, int mode = 3, int page = 1, CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        var url = $"https://api.bilibili.com/x/v2/reply?type=1&oid={aid}&sort={(mode == 3 ? 2 : 0)}&pn={page}&ps=20";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var list = new List<CommentItem>();
        if (GetInt32(doc.RootElement, "code") == 0
            && doc.RootElement.TryGetProperty("data", out var data)
            && data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("replies", out var replies)
            && replies.ValueKind == JsonValueKind.Array)
        {
            foreach (var r in replies.EnumerateArray())
            {
                list.Add(ParseComment(r));
            }
        }
        return list;
    }

    public async Task<(List<CommentItem> Replies, int TotalCount, bool HasMore)> GetSubRepliesAsync(
        long aid,
        long rootRpid,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        var url = $"https://api.bilibili.com/x/v2/reply/reply?type=1&oid={aid}&root={rootRpid}&pn={Math.Max(1, page)}&ps={pageSize}";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var list = new List<CommentItem>();
        int totalCount = 0;
        if (GetInt32(doc.RootElement, "code") == 0
            && doc.RootElement.TryGetProperty("data", out var data)
            && data.ValueKind == JsonValueKind.Object)
        {
            if (data.TryGetProperty("page", out var pg) && pg.ValueKind == JsonValueKind.Object)
            {
                totalCount = GetInt32(pg, "count");
            }
            if (data.TryGetProperty("replies", out var replies) && replies.ValueKind == JsonValueKind.Array)
            {
                foreach (var r in replies.EnumerateArray())
                {
                    list.Add(ParseComment(r));
                }
            }
        }

        bool hasMore = totalCount > 0 ? page * pageSize < totalCount : list.Count >= pageSize;
        return (list, totalCount, hasMore);
    }

    public async Task<(bool Ok, string Message)> LikeCommentAsync(long aid, long rpid, bool like, CancellationToken ct = default)
    {
        var csrf = GetCookieValue("bili_jct");
        if (string.IsNullOrEmpty(csrf)) return (false, "请先登录 B 站账号");

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["oid"] = aid.ToString(),
            ["type"] = "1",
            ["rpid"] = rpid.ToString(),
            ["action"] = like ? "1" : "0",
            ["csrf"] = csrf
        });
        using var resp = await _http.PostAsync("https://api.bilibili.com/x/v2/reply/action", content, ct);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var code = GetInt32(doc.RootElement, "code");
        return code == 0
            ? (true, like ? "已点赞评论" : "已取消点赞")
            : (false, GetString(doc.RootElement, "message"));
    }

    public async Task<VideoRelationStatus> GetVideoRelationStatusAsync(long aid, string bvid, long ownerMid, CancellationToken ct = default)
    {
        var status = new VideoRelationStatus();
        if (string.IsNullOrEmpty(GetCookieValue("SESSDATA"))) return status;

        var likeTask = SafeGetIntDataAsync($"https://api.bilibili.com/x/web-interface/archive/has/like?bvid={Uri.EscapeDataString(bvid)}", ct);
        var coinTask = SafeGetNestedIntAsync($"https://api.bilibili.com/x/web-interface/archive/coins?bvid={Uri.EscapeDataString(bvid)}", "multiply", ct);
        var favTask = SafeGetNestedBoolAsync($"https://api.bilibili.com/x/v2/fav/video/favoured?aid={aid}", "favoured", ct);
        var relTask = ownerMid > 0
            ? SafeGetNestedIntAsync($"https://api.bilibili.com/x/relation?fid={ownerMid}", "attribute", ct)
            : Task.FromResult(0);

        await Task.WhenAll(likeTask, coinTask, favTask, relTask);

        status.IsLiked = likeTask.Result == 1;
        status.CoinsGiven = coinTask.Result;
        status.IsFavorited = favTask.Result;
        status.IsFollowingOwner = relTask.Result is 2 or 6;
        return status;
    }

    public async Task<(bool Ok, string Message)> CoinVideoAsync(long aid, int multiply = 2, bool selectLike = true, CancellationToken ct = default)
    {
        var csrf = GetCookieValue("bili_jct");
        if (string.IsNullOrEmpty(csrf)) return (false, "请先登录 B 站账号");

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["aid"] = aid.ToString(),
            ["multiply"] = Math.Clamp(multiply, 1, 2).ToString(),
            ["select_like"] = selectLike ? "1" : "0",
            ["csrf"] = csrf
        });
        using var resp = await _http.PostAsync("https://api.bilibili.com/x/web-interface/coin/add", content, ct);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var code = GetInt32(doc.RootElement, "code");
        return code == 0
            ? (true, $"已投 {multiply} 枚硬币！")
            : (false, GetString(doc.RootElement, "message"));
    }

    public async Task<(bool Ok, bool Liked, bool Coined, bool Favorited, string Message)> TripleVideoAsync(string bvid, CancellationToken ct = default)
    {
        var csrf = GetCookieValue("bili_jct");
        if (string.IsNullOrEmpty(csrf)) return (false, false, false, false, "请先登录 B 站账号");

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["bvid"] = bvid,
            ["csrf"] = csrf
        });
        using var resp = await _http.PostAsync("https://api.bilibili.com/x/web-interface/archive/like/triple", content, ct);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var code = GetInt32(doc.RootElement, "code");
        if (code != 0)
        {
            return (false, false, false, false, GetString(doc.RootElement, "message"));
        }

        bool liked = true, coined = true, fav = true;
        if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
        {
            liked = GetBool(data, "like");
            coined = GetBool(data, "coin");
            fav = GetBool(data, "fav");
        }
        return (true, liked, coined, fav, "一键三连成功！");
    }

    public async Task<(bool Ok, string Message)> UpdateVideoFavoritesAsync(
        long aid,
        IEnumerable<long> addFolderIds,
        IEnumerable<long> delFolderIds,
        CancellationToken ct = default)
    {
        var csrf = GetCookieValue("bili_jct");
        if (string.IsNullOrEmpty(csrf)) return (false, "请先登录 B 站账号");

        var form = new Dictionary<string, string>
        {
            ["rid"] = aid.ToString(),
            ["type"] = "2",
            ["add_media_ids"] = string.Join(",", addFolderIds),
            ["del_media_ids"] = string.Join(",", delFolderIds),
            ["csrf"] = csrf
        };

        using var content = new FormUrlEncodedContent(form);
        using var resp = await _http.PostAsync("https://api.bilibili.com/x/v3/fav/resource/deal", content, ct);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var code = GetInt32(doc.RootElement, "code");
        return code == 0
            ? (true, "收藏夹已更新")
            : (false, GetString(doc.RootElement, "message"));
    }

    public async Task<(bool Ok, string Message)> ModifyFollowAsync(long targetMid, bool follow, CancellationToken ct = default)
    {
        var csrf = GetCookieValue("bili_jct");
        if (string.IsNullOrEmpty(csrf)) return (false, "请先登录 B 站账号");

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["fid"] = targetMid.ToString(),
            ["act"] = follow ? "1" : "2",
            ["re_src"] = "11",
            ["csrf"] = csrf
        });
        using var resp = await _http.PostAsync("https://api.bilibili.com/x/relation/modify", content, ct);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var code = GetInt32(doc.RootElement, "code");
        return code == 0
            ? (true, follow ? "已关注 UP 主" : "已取消关注")
            : (false, GetString(doc.RootElement, "message"));
    }

    public async Task<(bool Ok, string Message)> SendDanmakuAsync(
        long aid,
        long cid,
        string message,
        int progressMs,
        uint color = 0xFFFFFF,
        int mode = 1,
        CancellationToken ct = default)
    {
        var csrf = GetCookieValue("bili_jct");
        if (string.IsNullOrEmpty(csrf)) return (false, "请先登录 B 站账号再发弹幕");

        var rnd = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000;
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["type"] = "1",
            ["oid"] = cid.ToString(),
            ["msg"] = message.Trim(),
            ["aid"] = aid.ToString(),
            ["progress"] = Math.Max(0, progressMs).ToString(),
            ["color"] = (color & 0xFFFFFF).ToString(),
            ["fontsize"] = "25",
            ["pool"] = "0",
            ["mode"] = mode.ToString(),
            ["rnd"] = rnd.ToString(),
            ["plat"] = "1",
            ["csrf"] = csrf
        });
        using var resp = await _http.PostAsync("https://api.bilibili.com/x/v2/dm/post", content, ct);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var code = GetInt32(doc.RootElement, "code");
        return code == 0
            ? (true, "弹幕发送成功")
            : (false, GetString(doc.RootElement, "message"));
    }

    public async Task<(bool Ok, string Message, long Rpid)> SendCommentAsync(
        long aid,
        string message,
        long? rootRpid = null,
        long? parentRpid = null,
        CancellationToken ct = default)
    {
        var csrf = GetCookieValue("bili_jct");
        if (string.IsNullOrEmpty(csrf)) return (false, "请先登录 B 站账号再发评论", 0);

        var form = new Dictionary<string, string>
        {
            ["oid"] = aid.ToString(),
            ["type"] = "1",
            ["message"] = message.Trim(),
            ["plat"] = "1",
            ["csrf"] = csrf
        };
        if (rootRpid is > 0)
        {
            form["root"] = rootRpid.Value.ToString();
            form["parent"] = (parentRpid is > 0 ? parentRpid.Value : rootRpid.Value).ToString();
        }

        using var content = new FormUrlEncodedContent(form);
        using var resp = await _http.PostAsync("https://api.bilibili.com/x/v2/reply/add", content, ct);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var code = GetInt32(doc.RootElement, "code");
        long newRpid = 0;
        if (code == 0 && doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
        {
            newRpid = GetInt64(data, "rpid");
        }
        return code == 0
            ? (true, rootRpid is > 0 ? "回复已发送" : "评论已发送", newRpid)
            : (false, GetString(doc.RootElement, "message"), 0);
    }

    public async Task<UserSpaceProfile?> GetUserSpaceProfileAsync(long mid, CancellationToken ct = default)
    {
        if (mid <= 0) return null;
        var profile = new UserSpaceProfile { Mid = mid };

        try
        {
            using var infoDoc = await GetWbiJsonAsync(
                "https://api.bilibili.com/x/space/wbi/acc/info",
                new Dictionary<string, string> { ["mid"] = mid.ToString() },
                ct);

            if (GetInt32(infoDoc.RootElement, "code") == 0
                && infoDoc.RootElement.TryGetProperty("data", out var data)
                && data.ValueKind == JsonValueKind.Object)
            {
                profile.Name = GetString(data, "name");
                profile.FaceUrl = NormalizeUrl(GetString(data, "face"));
                profile.Sign = GetString(data, "sign");
                profile.Level = GetInt32(data, "level");
                profile.BannerUrl = NormalizeUrl(GetString(data, "top_photo"));
                profile.IsFollowing = GetBool(data, "is_followed");

                if (data.TryGetProperty("vip", out var vip) && vip.TryGetProperty("label", out var lbl))
                {
                    profile.VipLabel = GetString(lbl, "text");
                }
                if (data.TryGetProperty("official", out var official))
                {
                    profile.VerifyTitle = GetString(official, "title");
                }
            }
        }
        catch
        {
            // Fall through to card endpoint below
        }

        // Fallback to card endpoint whenever space/wbi/acc/info returns non-zero code (e.g. -799/-352) or throws
        if (string.IsNullOrEmpty(profile.Name))
        {
            try
            {
                using var cardResp = await _http.GetAsync($"https://api.bilibili.com/x/web-interface/card?mid={mid}", ct);
                using var cardDoc = JsonDocument.Parse(await cardResp.Content.ReadAsStringAsync(ct));
                if (GetInt32(cardDoc.RootElement, "code") == 0
                    && cardDoc.RootElement.TryGetProperty("data", out var d)
                    && d.ValueKind == JsonValueKind.Object)
                {
                    profile.IsFollowing = GetBool(d, "following");
                    profile.FollowerCount = GetInt64(d, "follower");
                    if (d.TryGetProperty("card", out var c) && c.ValueKind == JsonValueKind.Object)
                    {
                        profile.Name = GetString(c, "name");
                        profile.FaceUrl = NormalizeUrl(GetString(c, "face"));
                        profile.Sign = GetString(c, "sign");
                        profile.FollowingCount = GetInt64(c, "attention");
                        if (c.TryGetProperty("level_info", out var lvl))
                        {
                            profile.Level = GetInt32(lvl, "current_level");
                        }
                        if (c.TryGetProperty("vip", out var vip) && vip.TryGetProperty("label", out var lbl))
                        {
                            profile.VipLabel = GetString(lbl, "text");
                        }
                        if (c.TryGetProperty("Official", out var official))
                        {
                            profile.VerifyTitle = GetString(official, "title");
                        }
                    }
                }
            }
            catch
            {
                // Ignore; caller can still use nav/fallback metadata
            }
        }

        // Fetch follower / following counts cleanly
        try
        {
            using var statResp = await _http.GetAsync($"https://api.bilibili.com/x/relation/stat?vmid={mid}", ct);
            using var statDoc = JsonDocument.Parse(await statResp.Content.ReadAsStringAsync(ct));
            if (statDoc.RootElement.TryGetProperty("data", out var sd))
            {
                profile.FollowerCount = GetInt64(sd, "follower");
                profile.FollowingCount = GetInt64(sd, "following");
            }
        }
        catch
        {
            // Non-fatal
        }

        return string.IsNullOrEmpty(profile.Name) ? null : profile;
    }

    public async Task<FeedPageResult> GetUserSpaceVideosAsync(
        long mid,
        string order = "pubdate",
        int page = 1,
        int pageSize = 24,
        CancellationToken ct = default)
    {
        var result = new FeedPageResult();
        var query = new Dictionary<string, string>
        {
            ["mid"] = mid.ToString(),
            ["ps"] = pageSize.ToString(),
            ["pn"] = Math.Max(1, page).ToString(),
            ["order"] = order,
            ["tid"] = "0"
        };

        using var doc = await GetWbiJsonAsync(
            "https://api.bilibili.com/x/space/wbi/arc/search",
            query,
            ct);

        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("data", out var data)
            || !data.TryGetProperty("list", out var listObj)
            || !listObj.TryGetProperty("vlist", out var vlist)
            || vlist.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var item in vlist.EnumerateArray())
        {
            var bvid = GetString(item, "bvid");
            if (string.IsNullOrWhiteSpace(bvid)) continue;

            result.Items.Add(new VideoCard
            {
                Aid = GetInt64(item, "aid"),
                Bvid = bvid,
                Title = GetString(item, "title"),
                CoverUrl = NormalizeUrl(GetString(item, "pic")),
                AuthorName = GetString(item, "author"),
                AuthorMid = GetInt64(item, "mid"),
                ViewCount = GetInt64(item, "play"),
                DanmakuCount = GetInt64(item, "video_review"),
                DurationSeconds = ParseDurationString(GetString(item, "length")),
                PubDate = GetInt64(item, "created")
            });
        }

        if (data.TryGetProperty("page", out var pg))
        {
            var total = GetInt32(pg, "count");
            result.HasMore = page * pageSize < total;
        }
        return result;
    }

    private async Task<int> SafeGetIntDataAsync(string url, CancellationToken ct)
    {
        try
        {
            using var resp = await _http.GetAsync(url, ct);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (GetInt32(doc.RootElement, "code") == 0 && doc.RootElement.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Number)
                return d.GetInt32();
        }
        catch { }
        return 0;
    }

    private async Task<int> SafeGetNestedIntAsync(string url, string prop, CancellationToken ct)
    {
        try
        {
            using var resp = await _http.GetAsync(url, ct);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (GetInt32(doc.RootElement, "code") == 0 && doc.RootElement.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object)
                return GetInt32(d, prop);
        }
        catch { }
        return 0;
    }

    private async Task<bool> SafeGetNestedBoolAsync(string url, string prop, CancellationToken ct)
    {
        try
        {
            using var resp = await _http.GetAsync(url, ct);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (GetInt32(doc.RootElement, "code") == 0 && doc.RootElement.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object)
                return GetBool(d, prop);
        }
        catch { }
        return false;
    }

    public async Task<(bool Ok, string Message)> LikeVideoAsync(string bvid, bool like, CancellationToken ct = default)
    {
        var csrf = GetCookieValue("bili_jct");
        if (string.IsNullOrEmpty(csrf)) return (false, "请先登录 B 站账号");

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["bvid"] = bvid,
            ["like"] = like ? "1" : "2",
            ["csrf"] = csrf
        });
        using var resp = await _http.PostAsync("https://api.bilibili.com/x/web-interface/archive/like", content, ct);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var code = GetInt32(doc.RootElement, "code");
        return code == 0
            ? (true, like ? "已点赞" : "已取消点赞")
            : (false, GetString(doc.RootElement, "message"));
    }

    public async Task<(bool Ok, string Message)> AddWatchLaterAsync(string bvid, CancellationToken ct = default)
    {
        var csrf = GetCookieValue("bili_jct");
        if (string.IsNullOrEmpty(csrf)) return (false, "请先登录 B 站账号");

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["bvid"] = bvid,
            ["csrf"] = csrf
        });
        using var resp = await _http.PostAsync("https://api.bilibili.com/x/v2/history/toview/add", content, ct);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var code = GetInt32(doc.RootElement, "code");
        return code == 0
            ? (true, "已加入稍后再看")
            : (false, GetString(doc.RootElement, "message"));
    }

    public async Task ReportHeartbeatAsync(
        long aid,
        long cid,
        int playedSeconds,
        long? epId = null,
        long? seasonId = null,
        CancellationToken ct = default)
    {
        var csrf = GetCookieValue("bili_jct");
        if (string.IsNullOrEmpty(csrf) || aid <= 0 || cid <= 0) return;

        try
        {
            var form = new Dictionary<string, string>
            {
                ["aid"] = aid.ToString(),
                ["cid"] = cid.ToString(),
                ["played_time"] = Math.Max(0, playedSeconds).ToString(),
                ["csrf"] = csrf
            };
            if (epId is > 0 && seasonId is > 0)
            {
                form["epid"] = epId.Value.ToString();
                form["sid"] = seasonId.Value.ToString();
                form["type"] = "4";
                form["sub_type"] = "1";
            }
            using var content = new FormUrlEncodedContent(form);
            using var _ = await _http.PostAsync("https://api.bilibili.com/x/click-interface/web/heartbeat", content, ct);
        }
        catch
        {
            // Heartbeat failure is non-critical
        }
    }

    public async Task<QrGenerateResult?> GenerateQrCodeAsync(CancellationToken ct = default)
    {
        using var resp = await _http.GetAsync(
            "https://passport.bilibili.com/x/passport-login/web/qrcode/generate", ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("data", out var data))
        {
            return null;
        }

        return new QrGenerateResult
        {
            Url = GetString(data, "url"),
            QrCodeKey = GetString(data, "qrcode_key")
        };
    }

    public async Task<QrPollResult> PollQrCodeAsync(string qrcodeKey, CancellationToken ct = default)
    {
        var url = $"https://passport.bilibili.com/x/passport-login/web/qrcode/poll?qrcode_key={Uri.EscapeDataString(qrcodeKey)}";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();

        // Explicitly capture any Set-Cookie headers across passport domain too
        if (resp.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            foreach (var raw in setCookies)
            {
                var firstPart = raw.Split(';')[0];
                var eq = firstPart.IndexOf('=');
                if (eq > 0)
                {
                    AddCookieSafe(firstPart[..eq].Trim(), firstPart[(eq + 1)..].Trim());
                }
            }
        }

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        if (!doc.RootElement.TryGetProperty("data", out var data))
        {
            return new QrPollResult { State = QrPollState.Error, Message = "返回格式异常" };
        }

        var code = GetInt32(data, "code");
        var msg = GetString(data, "message");
        var refreshToken = GetString(data, "refresh_token");

        // Also parse URL query params on success in case cookies were delivered via callback URL
        if (code == 0)
        {
            var loginUrl = GetString(data, "url");
            if (Uri.TryCreate(loginUrl, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Query))
            {
                foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    var idx = pair.IndexOf('=');
                    if (idx > 0)
                    {
                        var k = Uri.UnescapeDataString(pair[..idx]);
                        var v = Uri.UnescapeDataString(pair[(idx + 1)..]);
                        if (k is "SESSDATA" or "bili_jct" or "DedeUserID" or "DedeUserID__ckMd5" or "sid")
                        {
                            AddCookieSafe(k, v);
                        }
                    }
                }
            }

            return new QrPollResult
            {
                State = QrPollState.Success,
                Message = "登录成功",
                RefreshToken = refreshToken
            };
        }

        return code switch
        {
            86101 => new QrPollResult { State = QrPollState.WaitingScan, Message = "请使用手机哔哩哔哩 App 扫码" },
            86090 => new QrPollResult { State = QrPollState.ScannedWaitingConfirm, Message = "已扫码，请在手机上点击确认登录" },
            86038 => new QrPollResult { State = QrPollState.Expired, Message = "二维码已失效，点击刷新" },
            _ => new QrPollResult { State = QrPollState.Error, Message = string.IsNullOrEmpty(msg) ? $"状态码 {code}" : msg }
        };
    }

    private static VideoCard? ParseFeedItem(JsonElement item)
    {
        var bvid = GetString(item, "bvid");
        if (string.IsNullOrWhiteSpace(bvid)) return null;

        var card = new VideoCard
        {
            Aid = GetInt64(item, "id"),
            Bvid = bvid,
            Cid = GetInt64(item, "cid"),
            Title = GetString(item, "title"),
            CoverUrl = NormalizeUrl(GetString(item, "pic")),
            DurationSeconds = GetInt32(item, "duration"),
            PubDate = GetInt64(item, "pubdate")
        };

        if (item.TryGetProperty("owner", out var owner) && owner.ValueKind == JsonValueKind.Object)
        {
            card.AuthorName = GetString(owner, "name");
            card.AuthorMid = GetInt64(owner, "mid");
            card.AuthorFace = NormalizeUrl(GetString(owner, "face"));
        }

        if (item.TryGetProperty("stat", out var stat) && stat.ValueKind == JsonValueKind.Object)
        {
            card.ViewCount = GetInt64(stat, "view");
            card.DanmakuCount = GetInt64(stat, "danmaku");
        }

        if (item.TryGetProperty("rcmd_reason", out var reason) && reason.ValueKind == JsonValueKind.Object)
        {
            card.Reason = GetString(reason, "content");
        }

        return card;
    }

    private static VideoCard? ParseArchiveCard(JsonElement item)
    {
        var bvid = GetString(item, "bvid");
        if (string.IsNullOrWhiteSpace(bvid)) return null;

        var card = new VideoCard
        {
            Aid = GetInt64(item, "aid"),
            Bvid = bvid,
            Cid = GetInt64(item, "cid"),
            Title = GetString(item, "title"),
            CoverUrl = NormalizeUrl(GetString(item, "pic")),
            DurationSeconds = GetInt32(item, "duration"),
            PubDate = GetInt64(item, "pubdate"),
            Badge = GetString(item, "tname")
        };

        if (item.TryGetProperty("owner", out var owner) && owner.ValueKind == JsonValueKind.Object)
        {
            card.AuthorName = GetString(owner, "name");
            card.AuthorMid = GetInt64(owner, "mid");
            card.AuthorFace = NormalizeUrl(GetString(owner, "face"));
        }

        if (item.TryGetProperty("stat", out var stat) && stat.ValueKind == JsonValueKind.Object)
        {
            card.ViewCount = GetInt64(stat, "view");
            card.DanmakuCount = GetInt64(stat, "danmaku");
        }

        if (item.TryGetProperty("rcmd_reason", out var reason) && reason.ValueKind == JsonValueKind.Object)
        {
            card.Reason = GetString(reason, "content");
        }

        return card;
    }

    private static DashStreamItem? ParseDashStream(JsonElement elem)
    {
        var baseUrl = GetString(elem, "baseUrl");
        if (string.IsNullOrWhiteSpace(baseUrl)) baseUrl = GetString(elem, "base_url");
        if (string.IsNullOrWhiteSpace(baseUrl)) return null;

        var stream = new DashStreamItem
        {
            Id = GetInt32(elem, "id"),
            CodecId = GetInt32(elem, "codecid"),
            BaseUrl = baseUrl,
            MimeType = GetString(elem, "mimeType"),
            Codecs = GetString(elem, "codecs"),
            Bandwidth = GetInt64(elem, "bandwidth"),
            Width = GetInt32(elem, "width"),
            Height = GetInt32(elem, "height"),
            FrameRate = GetString(elem, "frameRate")
        };

        if (string.IsNullOrEmpty(stream.MimeType)) stream.MimeType = GetString(elem, "mime_type");
        if (string.IsNullOrEmpty(stream.FrameRate)) stream.FrameRate = GetString(elem, "frame_rate");

        if (elem.TryGetProperty("backupUrl", out var backups) && backups.ValueKind == JsonValueKind.Array)
        {
            foreach (var b in backups.EnumerateArray())
            {
                var u = b.GetString();
                if (!string.IsNullOrWhiteSpace(u)) stream.BackupUrls.Add(u);
            }
        }
        else if (elem.TryGetProperty("backup_url", out var backups2) && backups2.ValueKind == JsonValueKind.Array)
        {
            foreach (var b in backups2.EnumerateArray())
            {
                var u = b.GetString();
                if (!string.IsNullOrWhiteSpace(u)) stream.BackupUrls.Add(u);
            }
        }

        if (elem.TryGetProperty("SegmentBase", out var segBase) || elem.TryGetProperty("segment_base", out segBase))
        {
            if (segBase.ValueKind == JsonValueKind.Object)
            {
                stream.InitRange = GetString(segBase, "Initialization");
                if (string.IsNullOrEmpty(stream.InitRange)) stream.InitRange = GetString(segBase, "initialization");
                stream.IndexRange = GetString(segBase, "indexRange");
                if (string.IsNullOrEmpty(stream.IndexRange)) stream.IndexRange = GetString(segBase, "index_range");
            }
        }

        return stream;
    }

    private static CommentItem ParseComment(JsonElement elem)
    {
        var item = new CommentItem
        {
            Rpid = GetInt64(elem, "rpid"),
            RootRpid = GetInt64(elem, "root"),
            ParentRpid = GetInt64(elem, "parent"),
            LikeCount = GetInt64(elem, "like"),
            IsLiked = GetInt32(elem, "action") == 1,
            ReplyCount = GetInt32(elem, "rcount"),
            CreatedAt = GetInt64(elem, "ctime")
        };

        if (elem.TryGetProperty("member", out var member) && member.ValueKind == JsonValueKind.Object)
        {
            item.AuthorMid = long.TryParse(GetString(member, "mid"), out var mid) ? mid : GetInt64(member, "mid");
            item.AuthorName = GetString(member, "uname");
            item.AuthorFace = NormalizeUrl(GetString(member, "avatar"));
            if (member.TryGetProperty("level_info", out var lvl))
            {
                item.AuthorLevel = GetInt32(lvl, "current_level");
            }
        }

        if (elem.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Object)
        {
            item.Message = GetString(content, "message");
        }

        if (elem.TryGetProperty("reply_control", out var ctrl) && ctrl.ValueKind == JsonValueKind.Object)
        {
            item.Location = GetString(ctrl, "location");
        }

        if (elem.TryGetProperty("replies", out var subReplies) && subReplies.ValueKind == JsonValueKind.Array)
        {
            foreach (var sub in subReplies.EnumerateArray().Take(3))
            {
                item.PreviewReplies.Add(ParseComment(sub));
            }
        }

        return item;
    }

    private static string TryDecompressDeflateToUtf8(byte[] data)
    {
        var text = Encoding.UTF8.GetString(data);
        if (text.TrimStart().StartsWith('<')) return text;

        try
        {
            using var ms = new MemoryStream(data);
            using var ds = new DeflateStream(ms, CompressionMode.Decompress);
            using var reader = new StreamReader(ds, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch
        {
            return text;
        }
    }

    private static int ParseDurationString(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        var parts = text.Split(':');
        if (parts.Length == 2 && int.TryParse(parts[0], out var m) && int.TryParse(parts[1], out var s))
            return m * 60 + s;
        if (parts.Length == 3 && int.TryParse(parts[0], out var h) && int.TryParse(parts[1], out var m2) && int.TryParse(parts[2], out var s2))
            return h * 3600 + m2 * 60 + s2;
        return 0;
    }

    private static long ParseChineseCount(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        text = text.Trim();
        if (text.EndsWith('万') && double.TryParse(text[..^1], out var w)) return (long)(w * 10_000);
        if (text.EndsWith('亿') && double.TryParse(text[..^1], out var y)) return (long)(y * 100_000_000);
        return long.TryParse(text, out var v) ? v : 0;
    }

    private static string NormalizeUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return string.Empty;
        if (url.StartsWith("//")) return "https:" + url;
        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            return "https://" + url[7..];
        return url;
    }

    private static string GetString(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;

    private static int GetInt32(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;

    private static long GetInt64(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var i) ? i : 0;

    private static double GetDouble(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d : 0;

    private static bool GetBool(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False && v.GetBoolean();

    [GeneratedRegex("<[^>]+>", RegexOptions.CultureInvariant)]
    private static partial Regex HtmlTagRegex();

    public void Dispose()
    {
        if (!ReferenceEquals(_redirectHttp, _http))
        {
            _redirectHttp.Dispose();
        }
        _http.Dispose();
        _wbiLock.Dispose();
    }
}
