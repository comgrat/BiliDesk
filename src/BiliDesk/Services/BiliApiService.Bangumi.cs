using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using BiliDesk.Models;

namespace BiliDesk.Services;

public sealed partial class BiliApiService
{
    public async Task<BangumiPageResult> GetMyBangumiFollowListAsync(
        long mid,
        int type = 1,
        int followStatus = 0,
        int page = 1,
        int pageSize = 24,
        CancellationToken ct = default)
    {
        var result = new BangumiPageResult();
        if (mid <= 0) return result;

        await EnsureGuestCookiesAsync(ct);
        var url = $"https://api.bilibili.com/x/space/bangumi/follow/list?type={type}&follow_status={followStatus}&pn={Math.Max(1, page)}&ps={pageSize}&vmid={mid}";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object)
        {
            return result;
        }

        var total = GetInt32(data, "total");
        result.Total = total;
        result.HasMore = page * pageSize < total;

        if (data.TryGetProperty("list", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                var ssId = GetInt64(item, "season_id");
                if (ssId <= 0) continue;

                var indexShow = string.Empty;
                if (item.TryGetProperty("new_ep", out var newEp) && newEp.ValueKind == JsonValueKind.Object)
                {
                    indexShow = GetString(newEp, "index_show");
                }
                if (string.IsNullOrWhiteSpace(indexShow))
                {
                    var totalCount = GetInt32(item, "total_count");
                    var isFinish = GetInt32(item, "is_finish") == 1;
                    if (totalCount > 0) indexShow = isFinish ? $"全{totalCount}话" : $"共{totalCount}话";
                }

                result.Items.Add(new BangumiCard
                {
                    SeasonId = ssId,
                    MediaId = GetInt64(item, "media_id"),
                    Title = GetString(item, "title"),
                    Subtitle = GetString(item, "subtitle"),
                    CoverUrl = NormalizeUrl(GetString(item, "cover")),
                    Badge = GetString(item, "badge"),
                    IndexShow = indexShow,
                    ProgressText = GetString(item, "progress"),
                    SeasonTypeName = GetString(item, "season_type_name"),
                    FollowStatus = GetInt32(item, "follow_status")
                });
            }
        }

        return result;
    }

    public async Task<BangumiPageResult> GetBangumiIndexAsync(
        int seasonType = 1,
        int order = 3,
        int page = 1,
        int pageSize = 24,
        CancellationToken ct = default)
    {
        var result = new BangumiPageResult();
        await EnsureGuestCookiesAsync(ct);

        var url = $"https://api.bilibili.com/pgc/season/index/result?season_version=-1&spoken_language_type=-1&area=-1&is_finish=-1&copyright=-1&season_status=-1&season_type={seasonType}&style_id=-1&order={order}&sort=0&page={Math.Max(1, page)}&pagesize={pageSize}&type=1";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object)
        {
            return result;
        }

        result.Total = GetInt32(data, "total");
        result.HasMore = GetInt32(data, "has_next") == 1;

        if (data.TryGetProperty("list", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                var ssId = GetInt64(item, "season_id");
                if (ssId <= 0) continue;

                result.Items.Add(new BangumiCard
                {
                    SeasonId = ssId,
                    MediaId = GetInt64(item, "media_id"),
                    Title = GetString(item, "title"),
                    Subtitle = GetString(item, "subTitle"),
                    CoverUrl = NormalizeUrl(GetString(item, "cover")),
                    Badge = GetString(item, "badge"),
                    IndexShow = GetString(item, "index_show"),
                    ScoreText = GetString(item, "score"),
                    OrderText = GetString(item, "order")
                });
            }
        }

        return result;
    }

    public async Task<List<BangumiTimelineDay>> GetBangumiTimelineAsync(int types = 1, CancellationToken ct = default)
    {
        var days = new List<BangumiTimelineDay>();
        await EnsureGuestCookiesAsync(ct);

        var url = $"https://api.bilibili.com/pgc/web/timeline?types={types}&before=3&after=3";
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("result", out var result)
            || result.ValueKind != JsonValueKind.Array)
        {
            return days;
        }

        foreach (var dayEl in result.EnumerateArray())
        {
            var day = new BangumiTimelineDay
            {
                DateText = GetString(dayEl, "date"),
                DayOfWeek = GetInt32(dayEl, "day_of_week"),
                IsToday = GetInt32(dayEl, "is_today") == 1
            };

            if (dayEl.TryGetProperty("episodes", out var eps) && eps.ValueKind == JsonValueKind.Array)
            {
                foreach (var ep in eps.EnumerateArray())
                {
                    var ssId = GetInt64(ep, "season_id");
                    if (ssId <= 0) continue;
                    var isDelay = GetInt32(ep, "delay") == 1;
                    var pubIndex = isDelay
                        ? (string.IsNullOrWhiteSpace(GetString(ep, "delay_reason")) ? "本周停更" : GetString(ep, "delay_reason"))
                        : GetString(ep, "pub_index");

                    day.Episodes.Add(new BangumiCard
                    {
                        SeasonId = ssId,
                        EpisodeId = GetInt64(ep, "episode_id"),
                        Title = GetString(ep, "title"),
                        CoverUrl = NormalizeUrl(GetString(ep, "cover")),
                        IndexShow = pubIndex,
                        PubTimeText = GetString(ep, "pub_time"),
                        IsPublished = GetInt32(ep, "published") == 1,
                        OrderText = GetString(ep, "follows"),
                        Badge = isDelay ? "停更" : (GetInt32(ep, "published") == 1 ? "已更新" : string.Empty)
                    });
                }
            }

            days.Add(day);
        }

        return days;
    }

    public async Task<BangumiSeasonDetail?> GetBangumiSeasonDetailAsync(
        long? seasonId,
        long? epId = null,
        CancellationToken ct = default)
    {
        if (seasonId is not > 0 && epId is not > 0) return null;
        await EnsureGuestCookiesAsync(ct);

        var url = epId is > 0
            ? $"https://api.bilibili.com/pgc/view/web/season?ep_id={epId.Value}"
            : $"https://api.bilibili.com/pgc/view/web/season?season_id={seasonId!.Value}";

        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("result", out var res)
            || res.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var detail = new BangumiSeasonDetail
        {
            SeasonId = GetInt64(res, "season_id"),
            MediaId = GetInt64(res, "media_id"),
            Title = GetString(res, "title"),
            Evaluate = GetString(res, "evaluate"),
            CoverUrl = NormalizeUrl(GetString(res, "cover"))
        };

        var seasonType = GetInt32(res, "type");
        detail.SeasonTypeName = seasonType switch
        {
            1 => "番剧",
            2 => "电影",
            3 => "纪录片",
            4 => "国创",
            5 => "电视剧",
            7 => "综艺",
            _ => "番剧"
        };

        if (res.TryGetProperty("rating", out var rating) && rating.ValueKind == JsonValueKind.Object)
        {
            var score = GetDouble(rating, "score");
            if (score > 0) detail.RatingScore = $"{score:0.0}分";
        }

        if (res.TryGetProperty("stat", out var stat) && stat.ValueKind == JsonValueKind.Object)
        {
            detail.ViewCount = GetInt64(stat, "views");
            detail.DanmakuCount = GetInt64(stat, "danmakus");
            detail.FavoriteCount = GetInt64(stat, "favorites");
            detail.CoinCount = GetInt64(stat, "coins");
            detail.LikeCount = GetInt64(stat, "likes");
            detail.ReplyCount = GetInt64(stat, "reply");
            detail.ShareCount = GetInt64(stat, "share");
            detail.FollowText = GetString(stat, "follow_text");
        }

        if (res.TryGetProperty("user_status", out var us) && us.ValueKind == JsonValueKind.Object)
        {
            detail.IsFollowed = GetInt32(us, "follow") == 1;
            detail.FollowStatus = GetInt32(us, "follow_status");
            if (us.TryGetProperty("progress", out var prog) && prog.ValueKind == JsonValueKind.Object)
            {
                detail.LastWatchedEpId = GetInt64(prog, "last_ep_id");
                detail.LastWatchedSeconds = GetInt32(prog, "last_time");
            }
        }

        if (res.TryGetProperty("episodes", out var eps) && eps.ValueKind == JsonValueKind.Array)
        {
            foreach (var ep in eps.EnumerateArray())
            {
                var id = GetInt64(ep, "id");
                var cid = GetInt64(ep, "cid");
                if (id <= 0 || cid <= 0) continue;

                var durRaw = GetInt64(ep, "duration");
                // PGC API returns duration in milliseconds (e.g. 1420000), normalize to seconds
                var durSec = durRaw > 100_000 ? (int)(durRaw / 1000) : (int)durRaw;

                detail.Episodes.Add(new BangumiEpisodeItem
                {
                    EpId = id,
                    Aid = GetInt64(ep, "aid"),
                    Bvid = GetString(ep, "bvid"),
                    Cid = cid,
                    Title = GetString(ep, "title"),
                    LongTitle = GetString(ep, "long_title"),
                    Badge = GetString(ep, "badge"),
                    DurationSeconds = durSec,
                    CoverUrl = NormalizeUrl(GetString(ep, "cover"))
                });
            }
        }

        return detail;
    }

    public async Task<PlayUrlInfo?> GetBangumiPlayUrlAsync(
        long epId,
        long cid,
        string bvid = "",
        int quality = 80,
        CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);

        var url = $"https://api.bilibili.com/pgc/player/web/playurl?ep_id={epId}&cid={cid}&qn={quality}&fnval=4048&fnver=0&fourk=1";
        if (!string.IsNullOrWhiteSpace(bvid))
        {
            url += $"&bvid={Uri.EscapeDataString(bvid)}";
        }

        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("result", out var data)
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
                var fallbackUrl = GetString(d, "url");
                if (!string.IsNullOrWhiteSpace(fallbackUrl))
                {
                    info.FallbackMp4Url = fallbackUrl;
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

    public async Task<(bool Ok, string Message)> ModifyBangumiFollowAsync(
        long seasonId,
        bool follow,
        CancellationToken ct = default)
    {
        var csrf = GetCookieValue("bili_jct");
        if (string.IsNullOrEmpty(csrf)) return (false, "请先登录 B 站账号");
        if (seasonId <= 0) return (false, "番剧 ID 无效");

        var endpoint = follow
            ? "https://api.bilibili.com/pgc/web/follow/add"
            : "https://api.bilibili.com/pgc/web/follow/del";

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["season_id"] = seasonId.ToString(),
            ["csrf"] = csrf
        });
        using var resp = await _http.PostAsync(endpoint, content, ct);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var code = GetInt32(doc.RootElement, "code");
        return code == 0
            ? (true, follow ? "已加入追番" : "已取消追番")
            : (false, GetString(doc.RootElement, "message"));
    }

    public static (long? SeasonId, long? EpId)? TryExtractBangumiId(string rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput)) return null;
        var input = rawInput.Trim();

        var epMatch = BangumiEpRegex().Match(input);
        if (epMatch.Success && long.TryParse(epMatch.Groups[1].Value, out var epId) && epId > 0)
        {
            return (null, epId);
        }

        var ssMatch = BangumiSsRegex().Match(input);
        if (ssMatch.Success && long.TryParse(ssMatch.Groups[1].Value, out var ssId) && ssId > 0)
        {
            return (ssId, null);
        }

        return null;
    }

    [GeneratedRegex(@"(?:bangumi/play/|^|\b)ep(\d+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BangumiEpRegex();

    [GeneratedRegex(@"(?:bangumi/play/|^|\b)ss(\d+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BangumiSsRegex();
}
