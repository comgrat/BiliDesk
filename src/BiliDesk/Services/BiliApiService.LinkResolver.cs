using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BiliDesk.Models;

namespace BiliDesk.Services;

public sealed partial class BiliApiService
{
    private const int MaxRedirectHops = 6;
    private const int MaxHtmlInspectBytes = 65536;

    public async Task<string?> ResolveVideoIdentifierAsync(string rawInput, CancellationToken ct = default)
    {
        var resolved = await ResolveInputAsync(rawInput, ct);
        return resolved is { Kind: "video", BvidOrAid.Length: > 0 } ? resolved.BvidOrAid : null;
    }

    public async Task<ResolvedLink?> ResolveInputAsync(string rawInput, CancellationToken ct = default)
    {
        var input = CleanUserInput(rawInput);
        if (string.IsNullOrEmpty(input)) return null;

        // 1. Prioritize recognized Bilibili / short-link URLs (including bilibili://)
        //    so tokens in surrounding share titles (e.g. "【EP01】 https://b23.tv/...") never hijack resolution.
        var candidateUrls = ExtractCandidateUrls(input);
        foreach (var rawUrl in candidateUrls)
        {
            if (!TryCreateCandidateUri(rawUrl, out var uri)) continue;
            var resolved = await ResolveUriAsync(uri, depth: 0, ct);
            if (resolved is not null) return resolved;
        }

        // 2. Fallback to standalone or embedded identifiers when no URL resolved.
        var standalone = TryParseStandaloneToken(input, out var mediaId);
        if (standalone is not null) return standalone;
        if (mediaId is > 0)
        {
            var fromMedia = await ResolveBangumiMediaIdAsync(mediaId.Value, ct);
            if (fromMedia is not null) return fromMedia;
        }

        // 3. Embedded BV ID in pasted text without a URL (e.g. "推荐视频 BV1xx411c7mD").
        var bvMatch = EmbeddedBvidRegex().Match(input);
        if (bvMatch.Success)
        {
            var bvid = NormalizeBvid(bvMatch.Value);
            return ResolvedLink.Video(bvid);
        }

        return null;
    }

    /// <summary>
    /// Synchronous, offline parser for inputs that do not require HTTP redirect or API lookup.
    /// Exposed primarily for callers and tests that only need local parsing.
    /// </summary>
    public static ResolvedLink? TryParseLocalInput(string rawInput)
    {
        var input = CleanUserInput(rawInput);
        if (string.IsNullOrEmpty(input)) return null;

        foreach (var rawUrl in ExtractCandidateUrls(input))
        {
            if (!TryCreateCandidateUri(rawUrl, out var uri)) continue;
            var parsed = TryParseLocalUri(uri, depth: 0);
            if (parsed is not null) return parsed;
        }

        var standalone = TryParseStandaloneToken(input, out _);
        if (standalone is not null) return standalone;

        var bvMatch = EmbeddedBvidRegex().Match(input);
        return bvMatch.Success ? ResolvedLink.Video(NormalizeBvid(bvMatch.Value)) : null;
    }

    private static ResolvedLink? TryParseLocalUri(Uri uri, int depth)
    {
        if (depth > 3) return null;
        var normalized = RewriteMirrorShortLink(uri);

        if (normalized.Scheme.Equals("bilibili", StringComparison.OrdinalIgnoreCase))
        {
            var deep = TryParseDeepLinkUri(normalized, out var deepNested, out _);
            if (deep is not null) return deep;
            if (!string.IsNullOrEmpty(deepNested) && TryCreateCandidateUri(deepNested, out var deepNestedUri))
                return TryParseLocalUri(deepNestedUri, depth + 1);
            return null;
        }

        if (IsShortLinkHost(normalized.Host))
        {
            return TryParseDirectShortLink(normalized, allowLooseLegacy: IsLegacyShortLinkHost(normalized.Host), out _);
        }

        var parsed = TryParseKnownBilibiliUri(normalized, out var nestedUrl, out _, out _);
        if (parsed is not null) return parsed;
        if (!string.IsNullOrEmpty(nestedUrl) && TryCreateCandidateUri(nestedUrl, out var nestedUri))
            return TryParseLocalUri(nestedUri, depth + 1);
        return null;
    }

    private async Task<ResolvedLink?> ResolveUriAsync(Uri uri, int depth, CancellationToken ct)
    {
        if (depth > 3) return null;

        uri = RewriteMirrorShortLink(uri);

        // App deep link (bilibili://...)
        if (uri.Scheme.Equals("bilibili", StringComparison.OrdinalIgnoreCase))
        {
            var deep = TryParseDeepLinkUri(uri, out var nestedUrl, out var deepMediaId);
            if (deep is not null) return deep;
            if (deepMediaId is > 0) return await ResolveBangumiMediaIdAsync(deepMediaId.Value, ct);
            if (!string.IsNullOrEmpty(nestedUrl) && TryCreateCandidateUri(nestedUrl, out var nestedUri))
            {
                return await ResolveUriAsync(nestedUri, depth + 1, ct);
            }
            return null;
        }

        if (!uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) &&
            !uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // Legacy acg.tv short links often carry explicit IDs directly (/av..., /ep..., /ss..., /u..., /BV...)
        // and the legacy server itself may no longer respond; parse direct forms before attempting HTTP.
        if (IsLegacyShortLinkHost(uri.Host))
        {
            var legacy = TryParseDirectShortLink(uri, allowLooseLegacy: true, out var legacyMediaId);
            if (legacy is not null) return legacy;
            if (legacyMediaId is > 0) return await ResolveBangumiMediaIdAsync(legacyMediaId.Value, ct);
        }

        // Fast-path for short links carrying a full 12-char BV1 ID (cannot collide with 7-char random short codes).
        if (IsShortLinkHost(uri.Host))
        {
            var fastBv = TryParseDirectShortLinkBvOnly(uri);
            if (fastBv is not null) return fastBv;

            var viaHttp = await ResolveShortLinkViaHttpAsync(uri, depth, ct);
            if (viaHttp is not null) return viaHttp;

            // Offline fallback for case-sensitive canonical b23.tv/av..., /ep..., /ss..., /md... paths.
            var fallback = TryParseDirectShortLink(uri, allowLooseLegacy: false, out var fallbackMediaId);
            if (fallback is not null) return fallback;
            if (fallbackMediaId is > 0) return await ResolveBangumiMediaIdAsync(fallbackMediaId.Value, ct);
            return null;
        }

        return await ResolveCanonicalOrIndirectBilibiliUriAsync(uri, depth, ct);
    }

    private async Task<ResolvedLink?> ResolveCanonicalOrIndirectBilibiliUriAsync(Uri uri, int depth, CancellationToken ct)
    {
        var parsed = TryParseKnownBilibiliUri(uri, out var nestedUrl, out var mediaId, out var dynamicId);
        if (parsed is not null) return parsed;

        if (!string.IsNullOrEmpty(nestedUrl) && TryCreateCandidateUri(nestedUrl, out var nestedUri))
        {
            var nested = await ResolveUriAsync(nestedUri, depth + 1, ct);
            if (nested is not null) return nested;
        }

        if (mediaId is > 0)
        {
            var fromMedia = await ResolveBangumiMediaIdAsync(mediaId.Value, ct);
            if (fromMedia is not null) return fromMedia;
        }

        if (!string.IsNullOrEmpty(dynamicId))
        {
            var fromDynamic = await ResolveDynamicIdAsync(dynamicId, ct);
            if (fromDynamic is not null) return fromDynamic;
        }

        return null;
    }

    private async Task<ResolvedLink?> ResolveShortLinkViaHttpAsync(Uri startUri, int depth, CancellationToken ct)
    {
        var currentUri = startUri;
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var hop = 0; hop < MaxRedirectHops; hop++)
        {
            if (!IsAllowedRedirectHost(currentUri.Host)) return null;
            if (!visited.Add(currentUri.AbsoluteUri)) return null;

            using var req = new HttpRequestMessage(HttpMethod.Get, currentUri);
            HttpResponseMessage resp;
            try
            {
                resp = await _redirectHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            }
            catch
            {
                return null;
            }

            using (resp)
            {
                // 1. Explicit 3xx Location redirect (works even across HTTPS -> HTTP downgrade or bilibili:// scheme).
                if ((int)resp.StatusCode is >= 300 and < 400 && resp.Headers.Location is { } location)
                {
                    var nextUri = location.IsAbsoluteUri ? location : new Uri(currentUri, location);
                    nextUri = RewriteMirrorShortLink(nextUri);

                    if (nextUri.Scheme.Equals("bilibili", StringComparison.OrdinalIgnoreCase))
                    {
                        return await ResolveUriAsync(nextUri, depth + 1, ct);
                    }

                    if (!nextUri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) &&
                        !nextUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }

                    if (!IsShortLinkHost(nextUri.Host))
                    {
                        var direct = await ResolveCanonicalOrIndirectBilibiliUriAsync(nextUri, depth + 1, ct);
                        if (direct is not null) return direct;
                    }

                    if (!IsAllowedRedirectHost(nextUri.Host)) return null;
                    currentUri = nextUri;
                    continue;
                }

                // 2. If an injected transport followed redirects internally, inspect its final RequestUri.
                if (resp.RequestMessage?.RequestUri is { } finalUri &&
                    !string.Equals(finalUri.AbsoluteUri, currentUri.AbsoluteUri, StringComparison.OrdinalIgnoreCase))
                {
                    var resolvedFinal = await ResolveCanonicalOrIndirectBilibiliUriAsync(finalUri, depth + 1, ct);
                    if (resolvedFinal is not null) return resolvedFinal;
                }

                // 3. 200 OK HTML interstitial / meta-refresh / canonical / JS redirect fallback.
                if (resp.IsSuccessStatusCode && IsHtmlMediaType(resp.Content.Headers.ContentType?.MediaType))
                {
                    var html = await ReadBoundedTextAsync(resp.Content, MaxHtmlInspectBytes, ct);
                    if (!string.IsNullOrEmpty(html))
                    {
                        foreach (var candidate in ExtractHtmlRedirectCandidates(html, currentUri))
                        {
                            var normalized = RewriteMirrorShortLink(candidate);
                            if (normalized.Scheme.Equals("bilibili", StringComparison.OrdinalIgnoreCase))
                            {
                                var deep = await ResolveUriAsync(normalized, depth + 1, ct);
                                if (deep is not null) return deep;
                                continue;
                            }
                            if (!IsAllowedRedirectHost(normalized.Host)) continue;
                            if (!IsShortLinkHost(normalized.Host))
                            {
                                var found = await ResolveCanonicalOrIndirectBilibiliUriAsync(normalized, depth + 1, ct);
                                if (found is not null) return found;
                            }
                            else if (!visited.Contains(normalized.AbsoluteUri))
                            {
                                currentUri = normalized;
                                goto NextHop;
                            }
                        }
                    }
                }

                return null;
            }

        NextHop:;
        }

        return null;
    }

    private async Task<ResolvedLink?> ResolveBangumiMediaIdAsync(long mediaId, CancellationToken ct)
    {
        if (mediaId <= 0) return null;
        try
        {
            var url = $"https://api.bilibili.com/pgc/review/user?media_id={mediaId}";
            using var resp = await _http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (GetInt32(doc.RootElement, "code") != 0) return null;
            if (doc.RootElement.TryGetProperty("result", out var result)
                && result.ValueKind == JsonValueKind.Object
                && result.TryGetProperty("media", out var media)
                && media.ValueKind == JsonValueKind.Object)
            {
                var seasonId = GetInt64(media, "season_id");
                if (seasonId > 0) return ResolvedLink.Bangumi(seasonId: seasonId);
            }
        }
        catch
        {
            // Ignore lookup failure
        }
        return null;
    }

    private async Task<ResolvedLink?> ResolveDynamicIdAsync(string dynamicId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(dynamicId)) return null;
        try
        {
            await EnsureGuestCookiesAsync(ct);
            var url = $"https://api.bilibili.com/x/polymer/web-dynamic/v1/detail?id={Uri.EscapeDataString(dynamicId)}";
            using var resp = await _http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (GetInt32(doc.RootElement, "code") != 0) return null;
            if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                return null;
            if (!data.TryGetProperty("item", out var item) || item.ValueKind != JsonValueKind.Object)
                return null;

            return TryExtractLinkFromDynamicItem(item)
                ?? (item.TryGetProperty("orig", out var orig) && orig.ValueKind == JsonValueKind.Object
                    ? TryExtractLinkFromDynamicItem(orig)
                    : null);
        }
        catch
        {
            // Ignore lookup failure
        }
        return null;
    }

    private static ResolvedLink? TryExtractLinkFromDynamicItem(JsonElement item)
    {
        if (!item.TryGetProperty("modules", out var modules) || modules.ValueKind != JsonValueKind.Object)
            return null;
        if (!modules.TryGetProperty("module_dynamic", out var dyn) || dyn.ValueKind != JsonValueKind.Object)
            return null;
        if (!dyn.TryGetProperty("major", out var major) || major.ValueKind != JsonValueKind.Object)
            return null;

        if (major.TryGetProperty("archive", out var archive) && archive.ValueKind == JsonValueKind.Object)
        {
            var bvid = GetString(archive, "bvid");
            if (!string.IsNullOrWhiteSpace(bvid) && StrictBvidRegex().IsMatch(bvid))
                return ResolvedLink.Video(NormalizeBvid(bvid));
            var aidStr = GetString(archive, "aid");
            if (long.TryParse(aidStr, out var aid) && aid > 0)
                return ResolvedLink.Video($"av{aid}");
        }

        if (major.TryGetProperty("pgc", out var pgc) && pgc.ValueKind == JsonValueKind.Object)
        {
            var epId = GetInt64(pgc, "epid");
            var seasonId = GetInt64(pgc, "season_id");
            if (epId > 0 || seasonId > 0)
                return ResolvedLink.Bangumi(seasonId > 0 ? seasonId : null, epId > 0 ? epId : null);
        }

        if (major.TryGetProperty("live", out var live) && live.ValueKind == JsonValueKind.Object)
        {
            var roomId = GetInt64(live, "id");
            if (roomId > 0) return ResolvedLink.Live(roomId);
        }

        if (major.TryGetProperty("live_rcmd", out var liveRcmd) && liveRcmd.ValueKind == JsonValueKind.Object)
        {
            var content = GetString(liveRcmd, "content");
            if (!string.IsNullOrWhiteSpace(content))
            {
                try
                {
                    using var liveDoc = JsonDocument.Parse(content);
                    if (liveDoc.RootElement.TryGetProperty("live_play_info", out var info)
                        && info.ValueKind == JsonValueKind.Object)
                    {
                        var roomId = GetInt64(info, "room_id");
                        if (roomId > 0) return ResolvedLink.Live(roomId);
                    }
                }
                catch
                {
                    // Ignore malformed embedded live JSON
                }
            }
        }

        if (major.TryGetProperty("ugc_season", out var season) && season.ValueKind == JsonValueKind.Object)
        {
            var aid = GetInt64(season, "aid");
            if (aid > 0) return ResolvedLink.Video($"av{aid}");
        }

        return null;
    }

    private static string CleanUserInput(string? rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput)) return string.Empty;
        var stripped = InvisibleCharsRegex().Replace(rawInput, string.Empty);
        var normalized = stripped
            .Replace("\r\n", " ")
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Replace('\t', ' ')
            .Replace('\u3000', ' ');
        return normalized.Trim();
    }

    private static List<string> ExtractCandidateUrls(string input)
    {
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string value)
        {
            var trimmed = value.TrimEnd('.', ',', ';', '!', '?', ':', '\'', '"');
            if (!string.IsNullOrEmpty(trimmed) && seen.Add(trimmed))
            {
                results.Add(trimmed);
            }
        }

        foreach (Match m in AppDeepLinkRegex().Matches(input))
        {
            Add(m.Value);
        }

        foreach (Match m in BilibiliCandidateUrlRegex().Matches(input))
        {
            Add(m.Value);
        }

        return results;
    }

    private static bool TryCreateCandidateUri(string rawUrl, out Uri uri)
    {
        uri = null!;
        var candidate = rawUrl.Trim().TrimEnd('.', ',', ';', '!', '?', ':', '\'', '"');
        if (string.IsNullOrEmpty(candidate)) return false;

        if (candidate.StartsWith("//", StringComparison.Ordinal))
        {
            candidate = "https:" + candidate;
        }
        else if (!candidate.Contains("://", StringComparison.Ordinal))
        {
            candidate = "https://" + candidate;
        }

        return Uri.TryCreate(candidate, UriKind.Absolute, out uri!);
    }

    private static Uri RewriteMirrorShortLink(Uri uri)
    {
        if (!IsMirrorShortLinkHost(uri.Host)) return uri;

        var query = ParseQueryParams(uri.Query);
        foreach (var key in new[] { "full", "url", "target" })
        {
            if (query.TryGetValue(key, out var inner) && TryCreateCandidateUri(inner, out var innerUri)
                && (innerUri.Scheme.Equals("bilibili", StringComparison.OrdinalIgnoreCase) || IsAllowedRedirectHost(innerUri.Host)))
            {
                return innerUri;
            }
        }

        var path = uri.AbsolutePath.Trim('/');
        if (!string.IsNullOrEmpty(path) && !path.Equals("api", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate($"https://b23.tv/{path}{uri.Query}", UriKind.Absolute, out var rewritten))
            {
                return rewritten;
            }
        }

        return uri;
    }

    private static ResolvedLink? TryParseDirectShortLinkBvOnly(Uri uri)
    {
        var segments = GetPathSegments(uri);
        if (segments.Length == 0) return null;

        var query = ParseQueryParams(uri.Query);
        var (cid, page) = ExtractVideoCidAndPage(query, segments);

        // Require exact "BV1" + 9 chars so it can never collide with a 7-char random short code.
        if (StrictBv1Regex().IsMatch(segments[0]))
        {
            return ResolvedLink.Video(segments[0], cid, page);
        }

        if (segments.Length >= 2 && segments[0].Equals("video", StringComparison.OrdinalIgnoreCase) &&
            StrictBvidRegex().IsMatch(segments[1]))
        {
            return ResolvedLink.Video(NormalizeBvid(segments[1]), cid, page);
        }

        return null;
    }

    private static ResolvedLink? TryParseDirectShortLink(Uri uri, bool allowLooseLegacy, out long? mediaId)
    {
        mediaId = null;
        var segments = GetPathSegments(uri);
        if (segments.Length == 0) return null;

        var query = ParseQueryParams(uri.Query);
        var (cid, page) = ExtractVideoCidAndPage(query, segments);
        var first = segments[0];

        if (StrictBvidRegex().IsMatch(first) && (allowLooseLegacy || first.StartsWith("BV1", StringComparison.Ordinal)))
        {
            return ResolvedLink.Video(NormalizeBvid(first), cid, page);
        }

        // On b23.tv, canonical short prefixes are strictly lowercase (av/ep/ss/md); uppercase can be random short codes.
        var comparison = allowLooseLegacy ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (first.StartsWith("av", comparison) && long.TryParse(first[2..], out var aid) && aid > 0)
        {
            return ResolvedLink.Video($"av{aid}", cid, page);
        }
        if (first.StartsWith("ep", comparison) && long.TryParse(first[2..], out var epId) && epId > 0)
        {
            return ResolvedLink.Bangumi(epId: epId);
        }
        if (first.StartsWith("ss", comparison) && long.TryParse(first[2..], out var ssId) && ssId > 0)
        {
            return ResolvedLink.Bangumi(seasonId: ssId);
        }
        if (first.StartsWith("md", comparison) && long.TryParse(first[2..], out var mdId) && mdId > 0)
        {
            mediaId = mdId;
            return null;
        }
        if (allowLooseLegacy && first.StartsWith("u", StringComparison.OrdinalIgnoreCase)
            && long.TryParse(first[1..], out var uid) && uid > 0)
        {
            return ResolvedLink.Space(uid);
        }

        if (segments.Length >= 2 && segments[0].Equals("video", StringComparison.OrdinalIgnoreCase))
        {
            if (StrictBvidRegex().IsMatch(segments[1]))
                return ResolvedLink.Video(NormalizeBvid(segments[1]), cid, page);
            if (segments[1].StartsWith("av", StringComparison.OrdinalIgnoreCase)
                && long.TryParse(segments[1][2..], out var videoAid) && videoAid > 0)
                return ResolvedLink.Video($"av{videoAid}", cid, page);
        }

        return null;
    }

    private static ResolvedLink? TryParseDeepLinkUri(Uri uri, out string? nestedUrl, out long? mediaId)
    {
        nestedUrl = null;
        mediaId = null;

        var host = uri.Host.ToLowerInvariant();
        var segments = GetPathSegments(uri);
        var query = ParseQueryParams(uri.Query);
        var (cid, page) = ExtractVideoCidAndPage(query, segments);

        foreach (var key in new[] { "url", "target", "jump_url", "redirect" })
        {
            if (query.TryGetValue(key, out var inner) && !string.IsNullOrWhiteSpace(inner))
            {
                nestedUrl = inner;
                break;
            }
        }

        if (host == "video" && segments.Length >= 1)
        {
            var id = segments[0];
            if (StrictBvidRegex().IsMatch(id)) return ResolvedLink.Video(NormalizeBvid(id), cid, page);
            if (id.StartsWith("av", StringComparison.OrdinalIgnoreCase) && long.TryParse(id[2..], out var avAid) && avAid > 0)
                return ResolvedLink.Video($"av{avAid}", cid, page);
            if (long.TryParse(id, out var numAid) && numAid > 0)
                return ResolvedLink.Video($"av{numAid}", cid, page);
        }

        if (host == "live" && segments.Length >= 1 && long.TryParse(segments[0], out var roomId) && roomId > 0)
        {
            return ResolvedLink.Live(roomId);
        }

        if (host == "anime" && segments.Length >= 1 && long.TryParse(segments[0], out var animeSeason) && animeSeason > 0)
        {
            return ResolvedLink.Bangumi(seasonId: animeSeason);
        }

        if (host is "bangumi" or "pgc" && segments.Length >= 1)
        {
            if (segments.Length >= 2 && segments[0].Equals("season", StringComparison.OrdinalIgnoreCase)
                && long.TryParse(segments[1], out var ssId) && ssId > 0)
                return ResolvedLink.Bangumi(seasonId: ssId);
            if (segments.Length >= 2 && segments[0].Equals("episode", StringComparison.OrdinalIgnoreCase)
                && long.TryParse(segments[1], out var epId) && epId > 0)
                return ResolvedLink.Bangumi(epId: epId);
            if (segments.Length >= 2 && segments[0].Equals("media", StringComparison.OrdinalIgnoreCase)
                && long.TryParse(segments[1], out var mdId) && mdId > 0)
            {
                mediaId = mdId;
                return null;
            }

            foreach (var seg in segments)
            {
                if (seg.StartsWith("ep", StringComparison.OrdinalIgnoreCase) && long.TryParse(seg[2..], out var ep) && ep > 0)
                    return ResolvedLink.Bangumi(epId: ep);
                if (seg.StartsWith("ss", StringComparison.OrdinalIgnoreCase) && long.TryParse(seg[2..], out var ss) && ss > 0)
                    return ResolvedLink.Bangumi(seasonId: ss);
                if (seg.StartsWith("md", StringComparison.OrdinalIgnoreCase) && long.TryParse(seg[2..], out var md) && md > 0)
                {
                    mediaId = md;
                    return null;
                }
            }
        }

        if (host is "space" or "author" && segments.Length >= 1 && long.TryParse(segments[0], out var mid) && mid > 0)
        {
            return ResolvedLink.Space(mid);
        }

        return null;
    }

    private static ResolvedLink? TryParseKnownBilibiliUri(
        Uri uri,
        out string? nestedUrl,
        out long? mediaId,
        out string? dynamicId)
    {
        nestedUrl = null;
        mediaId = null;
        dynamicId = null;

        var host = uri.Host.ToLowerInvariant();
        if (!IsBilibiliDomain(host)) return null;

        var segments = GetPathSegments(uri);
        var query = ParseQueryParams(uri.Query);
        var (cid, page) = ExtractVideoCidAndPage(query, segments);

        // Unwrap nested jump URLs (e.g. mall.bilibili.com/jump.html?url=..., d.bilibili.com/...?url=...)
        foreach (var key in new[] { "url", "target", "jump_url", "redirect" })
        {
            if (query.TryGetValue(key, out var inner) && !string.IsNullOrWhiteSpace(inner))
            {
                nestedUrl = inner;
                break;
            }
        }

        // 1. Live room URLs: live.bilibili.com/{id}, /blanc/{id}, /h5/{id}, /newh5/{id}, or ?room_id=
        if (host == "live.bilibili.com")
        {
            if (segments.Length >= 1 && long.TryParse(segments[0], out var directRoom) && directRoom > 0)
                return ResolvedLink.Live(directRoom);
            if (segments.Length >= 2
                && (segments[0].Equals("blanc", StringComparison.OrdinalIgnoreCase)
                    || segments[0].Equals("h5", StringComparison.OrdinalIgnoreCase)
                    || segments[0].Equals("newh5", StringComparison.OrdinalIgnoreCase))
                && long.TryParse(segments[1], out var nestedRoom) && nestedRoom > 0)
                return ResolvedLink.Live(nestedRoom);
            if (TryGetPositiveInt64(query, out var qRoom, "room_id", "roomid"))
                return ResolvedLink.Live(qRoom);
            return null;
        }

        // 2. User space URLs: space.bilibili.com/{mid}, m.bilibili.com/space/{mid}
        if (host == "space.bilibili.com")
        {
            if (segments.Length >= 1 && long.TryParse(segments[0], out var spaceMid) && spaceMid > 0)
                return ResolvedLink.Space(spaceMid);
            return null;
        }

        if (segments.Length >= 2 && segments[0].Equals("space", StringComparison.OrdinalIgnoreCase)
            && long.TryParse(segments[1], out var mobileSpaceMid) && mobileSpaceMid > 0)
        {
            return ResolvedLink.Space(mobileSpaceMid);
        }

        // 3. Bangumi / PGC URLs: /bangumi/play/ep..., /bangumi/play/ss..., /bangumi/media/md...
        if (segments.Length >= 3 && segments[0].Equals("bangumi", StringComparison.OrdinalIgnoreCase))
        {
            if (segments[1].Equals("play", StringComparison.OrdinalIgnoreCase))
            {
                var token = segments[2];
                if (token.StartsWith("ep", StringComparison.OrdinalIgnoreCase) && long.TryParse(token[2..], out var epId) && epId > 0)
                    return ResolvedLink.Bangumi(epId: epId);
                if (token.StartsWith("ss", StringComparison.OrdinalIgnoreCase) && long.TryParse(token[2..], out var ssId) && ssId > 0)
                    return ResolvedLink.Bangumi(seasonId: ssId);
            }
            else if (segments[1].Equals("media", StringComparison.OrdinalIgnoreCase))
            {
                var token = segments[2];
                if (token.StartsWith("md", StringComparison.OrdinalIgnoreCase) && long.TryParse(token[2..], out var mdId) && mdId > 0)
                {
                    mediaId = mdId;
                    return null;
                }
            }
        }

        // 4. Video URLs: /video/BV..., /video/av..., /s/video/BV..., /s/video/av...
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (!segments[i].Equals("video", StringComparison.OrdinalIgnoreCase)) continue;
            var idSeg = segments[i + 1];
            if (StrictBvidRegex().IsMatch(idSeg))
                return ResolvedLink.Video(NormalizeBvid(idSeg), cid, page);
            if (idSeg.StartsWith("av", StringComparison.OrdinalIgnoreCase) && long.TryParse(idSeg[2..], out var aid) && aid > 0)
                return ResolvedLink.Video($"av{aid}", cid, page);
        }

        // 5. Query-based video/bangumi/live URLs (/festival/..., /list/..., /medialist/play/..., player.bilibili.com/player.html)
        if (query.TryGetValue("bvid", out var qBvid) && StrictBvidRegex().IsMatch(qBvid))
        {
            return ResolvedLink.Video(NormalizeBvid(qBvid), cid, page);
        }
        if (TryGetPositiveInt64(query, out var qAid, "aid"))
        {
            return ResolvedLink.Video($"av{qAid}", cid, page);
        }
        if (segments.Length >= 2
            && ((segments[0].Equals("medialist", StringComparison.OrdinalIgnoreCase)
                 && segments[1].Equals("play", StringComparison.OrdinalIgnoreCase))
                || segments[0].Equals("list", StringComparison.OrdinalIgnoreCase))
            && TryGetPositiveInt64(query, out var listAid, "business_id", "oid"))
        {
            return ResolvedLink.Video($"av{listAid}", cid, page);
        }
        if (TryGetPositiveInt64(query, out var qEpId, "ep_id", "epid"))
        {
            return ResolvedLink.Bangumi(epId: qEpId);
        }
        if (TryGetPositiveInt64(query, out var qSeasonId, "season_id", "seasonid"))
        {
            return ResolvedLink.Bangumi(seasonId: qSeasonId);
        }
        if (TryGetPositiveInt64(query, out var qLiveRoom, "room_id", "roomid"))
        {
            return ResolvedLink.Live(qLiveRoom);
        }

        // 6. Dynamic / Opus URLs: t.bilibili.com/{id}, bilibili.com/opus/{id}, m.bilibili.com/dynamic/{id}
        if (host == "t.bilibili.com" && segments.Length >= 1 && DigitsOnlyRegex().IsMatch(segments[0]))
        {
            dynamicId = segments[0];
            return null;
        }
        if (segments.Length >= 2
            && (segments[0].Equals("opus", StringComparison.OrdinalIgnoreCase)
                || segments[0].Equals("dynamic", StringComparison.OrdinalIgnoreCase))
            && DigitsOnlyRegex().IsMatch(segments[1]))
        {
            dynamicId = segments[1];
            return null;
        }

        return null;
    }

    private static ResolvedLink? TryParseStandaloneToken(string input, out long? mediaId)
    {
        mediaId = null;

        var liveMatch = StandaloneLiveRegex().Match(input);
        if (liveMatch.Success && long.TryParse(liveMatch.Groups[1].Value, out var roomId) && roomId > 0)
            return ResolvedLink.Live(roomId);

        var spaceMatch = StandaloneSpaceRegex().Match(input);
        if (spaceMatch.Success && long.TryParse(spaceMatch.Groups[1].Value, out var mid) && mid > 0)
            return ResolvedLink.Space(mid);

        var bvMatch = StandaloneBvidRegex().Match(input);
        if (bvMatch.Success)
        {
            var page = int.TryParse(bvMatch.Groups[2].Value, out var p) && p > 0 ? p : (int?)null;
            return ResolvedLink.Video(NormalizeBvid(bvMatch.Groups[1].Value), page: page);
        }

        var avMatch = StandaloneAvidRegex().Match(input);
        if (avMatch.Success && long.TryParse(avMatch.Groups[1].Value, out var aid) && aid > 0)
        {
            var page = int.TryParse(avMatch.Groups[2].Value, out var p) && p > 0 ? p : (int?)null;
            return ResolvedLink.Video($"av{aid}", page: page);
        }

        var epMatch = StandaloneEpRegex().Match(input);
        if (epMatch.Success && long.TryParse(epMatch.Groups[1].Value, out var epId) && epId > 0)
            return ResolvedLink.Bangumi(epId: epId);

        var ssMatch = StandaloneSsRegex().Match(input);
        if (ssMatch.Success && long.TryParse(ssMatch.Groups[1].Value, out var ssId) && ssId > 0)
            return ResolvedLink.Bangumi(seasonId: ssId);

        var mdMatch = StandaloneMdRegex().Match(input);
        if (mdMatch.Success && long.TryParse(mdMatch.Groups[1].Value, out var mdId) && mdId > 0)
        {
            mediaId = mdId;
            return null;
        }

        return null;
    }

    private static List<Uri> ExtractHtmlRedirectCandidates(string html, Uri baseUri)
    {
        var list = new List<Uri>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            var cleaned = WebUtility.HtmlDecode(raw.Replace(@"\/", "/")).Trim();
            if (string.IsNullOrEmpty(cleaned)) return;

            Uri? resolved = null;
            if (cleaned.StartsWith("bilibili://", StringComparison.OrdinalIgnoreCase))
            {
                Uri.TryCreate(cleaned, UriKind.Absolute, out resolved);
            }
            else if (cleaned.StartsWith("//", StringComparison.Ordinal))
            {
                Uri.TryCreate("https:" + cleaned, UriKind.Absolute, out resolved);
            }
            else if (Uri.TryCreate(cleaned, UriKind.Absolute, out var abs))
            {
                resolved = abs;
            }
            else
            {
                Uri.TryCreate(baseUri, cleaned, out resolved);
            }

            if (resolved is not null && seen.Add(resolved.AbsoluteUri))
            {
                list.Add(resolved);
            }
        }

        foreach (Match m in HtmlMetaRefreshRegex().Matches(html))
            TryAdd(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
        foreach (Match m in HtmlCanonicalOrOgUrlRegex().Matches(html))
            TryAdd(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value);
        foreach (Match m in HtmlJsLocationRegex().Matches(html))
            TryAdd(m.Groups[1].Value);
        foreach (Match m in AppDeepLinkRegex().Matches(html))
            TryAdd(m.Value);

        return list;
    }

    private static async Task<string> ReadBoundedTextAsync(HttpContent content, int maxBytes, CancellationToken ct)
    {
        try
        {
            await using var stream = await content.ReadAsStreamAsync(ct);
            var buffer = new byte[maxBytes];
            var total = 0;
            while (total < maxBytes)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(total, maxBytes - total), ct);
                if (read == 0) break;
                total += read;
            }
            return total > 0 ? Encoding.UTF8.GetString(buffer, 0, total) : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static bool IsHtmlMediaType(string? mediaType) =>
        !string.IsNullOrEmpty(mediaType) &&
        (mediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase)
         || mediaType.Equals("application/xhtml+xml", StringComparison.OrdinalIgnoreCase));

    private static (long? Cid, int? Page) ExtractVideoCidAndPage(Dictionary<string, string> query, string[] segments)
    {
        long? cid = TryGetPositiveInt64(query, out var parsedCid, "cid") ? parsedCid : null;
        int? page = null;

        if (query.TryGetValue("p", out var pVal) && int.TryParse(pVal, out var pNum) && pNum > 0)
            page = pNum;
        else if (query.TryGetValue("page", out var pageVal) && int.TryParse(pageVal, out var pageNum) && pageNum > 0)
            page = pageNum;
        else
        {
            foreach (var seg in segments)
            {
                if (seg.Length >= 2 && (seg[0] == 'p' || seg[0] == 'P')
                    && int.TryParse(seg[1..], out var segPage) && segPage > 0)
                {
                    page = segPage;
                    break;
                }
            }
        }

        return (cid, page);
    }

    private static string[] GetPathSegments(Uri uri) =>
        uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static Dictionary<string, string> ParseQueryParams(string query)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(query)) return dict;
        var span = query.StartsWith('?') ? query[1..] : query;
        foreach (var pair in span.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            var rawKey = idx >= 0 ? pair[..idx] : pair;
            var rawVal = idx >= 0 ? pair[(idx + 1)..] : string.Empty;
            var key = SafeUnescape(rawKey);
            if (!string.IsNullOrEmpty(key) && !dict.ContainsKey(key))
            {
                dict[key] = SafeUnescape(rawVal);
            }
        }
        return dict;
    }

    private static string SafeUnescape(string value)
    {
        try
        {
            return Uri.UnescapeDataString(value.Replace('+', ' '));
        }
        catch
        {
            return value;
        }
    }

    private static bool TryGetPositiveInt64(Dictionary<string, string> query, out long value, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (query.TryGetValue(key, out var raw) && long.TryParse(raw, out var parsed) && parsed > 0)
            {
                value = parsed;
                return true;
            }
        }
        value = 0;
        return false;
    }

    private static string NormalizeBvid(string raw) => "BV" + raw[2..];

    private static bool HostMatches(string host, string domain) =>
        host.Equals(domain, StringComparison.OrdinalIgnoreCase)
        || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);

    private static bool IsBilibiliDomain(string host) =>
        HostMatches(host, "bilibili.com") || HostMatches(host, "bilibili.tv");

    private static bool IsLegacyShortLinkHost(string host) =>
        HostMatches(host, "acg.tv");

    private static bool IsMirrorShortLinkHost(string host) =>
        HostMatches(host, "b23.tf") || HostMatches(host, "b23.wtf");

    private static bool IsShortLinkHost(string host) =>
        HostMatches(host, "b23.tv")
        || HostMatches(host, "bili2233.cn")
        || HostMatches(host, "bili22.cn")
        || HostMatches(host, "bili33.cn")
        || HostMatches(host, "bili23.cn")
        || HostMatches(host, "acg.tv");

    private static bool IsAllowedRedirectHost(string host) =>
        IsBilibiliDomain(host) || IsShortLinkHost(host);

    [GeneratedRegex(@"[\u200B-\u200F\u2060\uFEFF\u00AD]", RegexOptions.CultureInvariant)]
    private static partial Regex InvisibleCharsRegex();

    [GeneratedRegex(@"bilibili://[A-Za-z0-9\-._~:/?#@!$&*+,;=%]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AppDeepLinkRegex();

    [GeneratedRegex(
        @"(?:(?<![A-Za-z0-9])https?://|(?<![A-Za-z0-9:/])//)(?:[A-Za-z0-9-]+\.)*(?:bilibili\.com|bilibili\.tv|b23\.tv|b23\.tf|b23\.wtf|bili2233\.cn|bili22\.cn|bili33\.cn|bili23\.cn|acg\.tv)(?:[/?#][A-Za-z0-9\-._~:/?#@!$&*+,;=%]*)?|(?<![A-Za-z0-9.@/-])(?:[A-Za-z0-9-]+\.)*(?:bilibili\.com|bilibili\.tv|b23\.tv|b23\.tf|b23\.wtf|bili2233\.cn|bili22\.cn|bili33\.cn|bili23\.cn|acg\.tv)/[A-Za-z0-9\-._~:/?#@!$&*+,;=%]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BilibiliCandidateUrlRegex();

    [GeneratedRegex(@"^[Bb][Vv][0-9A-Za-z]{10}$", RegexOptions.CultureInvariant)]
    private static partial Regex StrictBvidRegex();

    [GeneratedRegex(@"^BV1[0-9A-Za-z]{9}$", RegexOptions.CultureInvariant)]
    private static partial Regex StrictBv1Regex();

    [GeneratedRegex(@"(?<![A-Za-z0-9])[Bb][Vv]1[0-9A-Za-z]{9}(?![A-Za-z0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex EmbeddedBvidRegex();

    [GeneratedRegex(@"^([Bb][Vv][0-9A-Za-z]{10})(?:\?p=(\d+))?$", RegexOptions.CultureInvariant)]
    private static partial Regex StandaloneBvidRegex();

    [GeneratedRegex(@"^[Aa][Vv](\d+)(?:\?p=(\d+))?$", RegexOptions.CultureInvariant)]
    private static partial Regex StandaloneAvidRegex();

    [GeneratedRegex(@"^[Ee][Pp](\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex StandaloneEpRegex();

    [GeneratedRegex(@"^[Ss][Ss](\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex StandaloneSsRegex();

    [GeneratedRegex(@"^[Mm][Dd](\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex StandaloneMdRegex();

    [GeneratedRegex(@"^live[:：]\s*(\d+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StandaloneLiveRegex();

    [GeneratedRegex(@"^(?:uid|space)[:：]\s*(\d+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StandaloneSpaceRegex();

    [GeneratedRegex(@"^\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex DigitsOnlyRegex();

    [GeneratedRegex(
        @"http-equiv\s*=\s*[""']?refresh[""']?[^>]*content\s*=\s*[""'][^""']*url\s*=\s*([^""'>\s]+)|content\s*=\s*[""'][^""']*url\s*=\s*([^""'>\s]+)[^""']*[""'][^>]*http-equiv\s*=\s*[""']?refresh[""']?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlMetaRefreshRegex();

    [GeneratedRegex(
        @"(?:rel\s*=\s*[""']canonical[""'][^>]*href|property\s*=\s*[""']og:url[""'][^>]*content)\s*=\s*[""']([^""']+)[""']|(?:href\s*=\s*[""']([^""']+)[""'][^>]*rel\s*=\s*[""']canonical[""']|content\s*=\s*[""']([^""']+)[""'][^>]*property\s*=\s*[""']og:url[""'])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlCanonicalOrOgUrlRegex();

    [GeneratedRegex(@"(?:window\.)?location(?:\.href\s*=|\s*=|\.replace\s*\()\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlJsLocationRegex();
}
