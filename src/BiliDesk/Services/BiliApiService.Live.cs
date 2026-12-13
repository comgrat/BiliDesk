using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using BiliDesk.Models;

namespace BiliDesk.Services;

public sealed partial class BiliApiService
{
    public async Task<List<LiveRoomCard>> GetFollowedLiveRoomsAsync(int page = 1, int pageSize = 24, CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        var url = $"https://api.live.bilibili.com/xlive/web-ucenter/user/following?page={page}&page_size={pageSize}&ignoreRecord=1&hit_ab=true";
        using var req = CreateLiveRequest(HttpMethod.Get, url);
        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var list = new List<LiveRoomCard>();
        if (GetInt32(doc.RootElement, "code") == 0
            && doc.RootElement.TryGetProperty("data", out var data)
            && data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("list", out var items)
            && items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                if (GetInt32(item, "live_status") != 1) continue;
                var roomId = GetInt64(item, "roomid");
                if (roomId <= 0) continue;

                var cover = NormalizeUrl(GetString(item, "pic"));
                if (string.IsNullOrEmpty(cover)) cover = NormalizeUrl(GetString(item, "cover"));
                if (string.IsNullOrEmpty(cover)) cover = NormalizeUrl(GetString(item, "face"));

                list.Add(new LiveRoomCard
                {
                    RoomId = roomId,
                    Uid = GetInt64(item, "uid"),
                    Title = GetString(item, "title"),
                    AnchorName = GetString(item, "uname"),
                    AnchorFace = NormalizeUrl(GetString(item, "face")),
                    CoverUrl = cover,
                    AreaName = GetString(item, "area_name_v2"),
                    WatchedText = GetString(item, "text_small"),
                    OnlineCount = GetInt64(item, "online"),
                    IsLive = true
                });
            }
        }
        return list;
    }

    public async Task<(List<LiveRoomCard> Items, bool HasMore)> GetRecommendedLiveRoomsAsync(
        int parentAreaId = 0,
        int page = 1,
        int pageSize = 24,
        CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        var list = new List<LiveRoomCard>();
        bool hasMore = false;

        try
        {
            JsonDocument doc;
            if (parentAreaId > 0)
            {
                doc = await GetWbiJsonAsync(
                    "https://api.live.bilibili.com/xlive/web-interface/v1/second/getListByArea",
                    new Dictionary<string, string>
                    {
                        ["platform"] = "web",
                        ["parent_area_id"] = parentAreaId.ToString(),
                        ["area_id"] = "0",
                        ["sort"] = "online",
                        ["page_size"] = pageSize.ToString(),
                        ["page"] = Math.Max(1, page).ToString()
                    },
                    ct,
                    isLive: true);
            }
            else
            {
                doc = await GetWbiJsonAsync(
                    "https://api.live.bilibili.com/xlive/web-interface/v1/second/getUserRecommend",
                    new Dictionary<string, string>
                    {
                        ["platform"] = "web",
                        ["page"] = Math.Max(1, page).ToString(),
                        ["page_size"] = pageSize.ToString()
                    },
                    ct,
                    isLive: true);
            }

            using (doc)
            {
                if (GetInt32(doc.RootElement, "code") == 0
                    && doc.RootElement.TryGetProperty("data", out var data)
                    && data.ValueKind == JsonValueKind.Object)
                {
                    hasMore = GetInt32(data, "has_more") == 1 || GetBool(data, "has_more");
                    if (data.TryGetProperty("list", out var items) && items.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in items.EnumerateArray())
                        {
                            var card = ParseLiveRoomCard(item);
                            if (card is not null) list.Add(card);
                        }
                        if (!hasMore && list.Count >= 16) hasMore = true;
                    }
                }
            }
        }
        catch
        {
            // Fallback below if WBI endpoint fails
        }

        // Reliable zero-WBI fallback for main discovery page
        if (list.Count == 0 && parentAreaId == 0)
        {
            try
            {
                using var req = CreateLiveRequest(HttpMethod.Get, "https://api.live.bilibili.com/xlive/web-interface/v1/webMain/getMoreRecList?platform=web");
                using var resp = await _http.SendAsync(req, ct);
                if (resp.IsSuccessStatusCode)
                {
                    using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                    if (GetInt32(doc.RootElement, "code") == 0
                        && doc.RootElement.TryGetProperty("data", out var data)
                        && data.TryGetProperty("recommend_room_list", out var items)
                        && items.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in items.EnumerateArray())
                        {
                            var card = ParseLiveRoomCard(item);
                            if (card is not null) list.Add(card);
                        }
                        hasMore = list.Count > 0;
                    }
                }
            }
            catch
            {
                // Ignore fallback failure
            }
        }

        return (list, hasMore);
    }

    private static LiveRoomCard? ParseLiveRoomCard(JsonElement item)
    {
        var roomId = GetInt64(item, "roomid");
        if (roomId <= 0) return null;

        var cover = NormalizeUrl(GetString(item, "cover"));
        if (string.IsNullOrEmpty(cover)) cover = NormalizeUrl(GetString(item, "system_cover"));
        if (string.IsNullOrEmpty(cover)) cover = NormalizeUrl(GetString(item, "user_cover"));
        if (string.IsNullOrEmpty(cover)) cover = NormalizeUrl(GetString(item, "pic"));

        var watched = string.Empty;
        if (item.TryGetProperty("watched_show", out var ws) && ws.ValueKind == JsonValueKind.Object)
        {
            watched = GetString(ws, "text_small");
        }

        var areaName = GetString(item, "area_name");
        if (string.IsNullOrEmpty(areaName)) areaName = GetString(item, "area_v2_name");
        var parentName = GetString(item, "parent_name");
        if (string.IsNullOrEmpty(parentName)) parentName = GetString(item, "area_v2_parent_name");

        return new LiveRoomCard
        {
            RoomId = roomId,
            Uid = GetInt64(item, "uid"),
            Title = GetString(item, "title"),
            AnchorName = GetString(item, "uname"),
            AnchorFace = NormalizeUrl(GetString(item, "face")),
            CoverUrl = cover,
            AreaName = areaName,
            ParentAreaName = parentName,
            WatchedText = watched,
            OnlineCount = GetInt64(item, "online"),
            IsLive = true
        };
    }

    public async Task<LiveRoomDetail?> GetLiveRoomDetailAsync(long roomId, CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        using var req = CreateLiveRequest(HttpMethod.Get, $"https://api.live.bilibili.com/room/v1/Room/get_info?room_id={roomId}");
        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var detail = new LiveRoomDetail
        {
            RoomId = GetInt64(data, "room_id"),
            ShortId = GetInt64(data, "short_id"),
            Uid = GetInt64(data, "uid"),
            Title = GetString(data, "title"),
            Description = HtmlTagRegex().Replace(GetString(data, "description"), " ").Trim(),
            CoverUrl = NormalizeUrl(GetString(data, "user_cover")),
            AreaName = GetString(data, "area_name"),
            ParentAreaName = GetString(data, "parent_area_name"),
            LiveStatus = GetInt32(data, "live_status"),
            OnlineCount = GetInt64(data, "online"),
            LiveTime = GetString(data, "live_time")
        };

        if (string.IsNullOrEmpty(detail.CoverUrl))
        {
            detail.CoverUrl = NormalizeUrl(GetString(data, "keyframe"));
        }

        if (detail.Uid > 0)
        {
            var anchorTask = FetchLiveAnchorInfoAsync(detail, ct);
            var relTask = string.IsNullOrEmpty(GetCookieValue("SESSDATA"))
                ? Task.FromResult(0)
                : SafeGetNestedIntAsync($"https://api.bilibili.com/x/relation?fid={detail.Uid}", "attribute", ct);

            await Task.WhenAll(anchorTask, relTask);
            detail.IsFollowing = relTask.Result is 2 or 6;
        }

        return detail;
    }

    private async Task FetchLiveAnchorInfoAsync(LiveRoomDetail detail, CancellationToken ct)
    {
        try
        {
            using var req = CreateLiveRequest(HttpMethod.Get, $"https://api.live.bilibili.com/live_user/v1/Master/info?uid={detail.Uid}");
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (GetInt32(doc.RootElement, "code") == 0
                && doc.RootElement.TryGetProperty("data", out var data)
                && data.ValueKind == JsonValueKind.Object)
            {
                detail.FollowerCount = GetInt64(data, "follower_num");
                if (data.TryGetProperty("info", out var info) && info.ValueKind == JsonValueKind.Object)
                {
                    detail.AnchorName = GetString(info, "uname");
                    detail.AnchorFace = NormalizeUrl(GetString(info, "face"));
                }
            }
        }
        catch
        {
            // Non-fatal
        }
    }

    public async Task<LivePlayInfo?> GetLivePlayInfoAsync(long realRoomId, int quality = 10000, CancellationToken ct = default)
    {
        await EnsureGuestCookiesAsync(ct);
        var url =
            $"https://api.live.bilibili.com/xlive/web-room/v2/index/getRoomPlayInfo" +
            $"?room_id={realRoomId}&protocol=0,1&format=0,1,2&codec=0,1&qn={quality}&platform=web&ptype=8&dolby=5&panorama=1";

        using var req = CreateLiveRequest(HttpMethod.Get, url);
        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        if (GetInt32(doc.RootElement, "code") != 0
            || !doc.RootElement.TryGetProperty("data", out var data)
            || !data.TryGetProperty("playurl_info", out var pinfo)
            || pinfo.ValueKind != JsonValueKind.Object
            || !pinfo.TryGetProperty("playurl", out var playurl)
            || playurl.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var result = new LivePlayInfo();
        var qnLabels = new Dictionary<int, string>();
        if (playurl.TryGetProperty("g_qn_desc", out var qnDesc) && qnDesc.ValueKind == JsonValueKind.Array)
        {
            foreach (var q in qnDesc.EnumerateArray())
            {
                var qid = GetInt32(q, "qn");
                var desc = GetString(q, "desc");
                if (qid > 0 && !string.IsNullOrEmpty(desc)) qnLabels[qid] = desc;
            }
        }

        var acceptedQns = new HashSet<int>();
        if (playurl.TryGetProperty("stream", out var streams) && streams.ValueKind == JsonValueKind.Array)
        {
            foreach (var st in streams.EnumerateArray())
            {
                var proto = GetString(st, "protocol_name");
                if (!st.TryGetProperty("format", out var formats) || formats.ValueKind != JsonValueKind.Array) continue;

                foreach (var fmt in formats.EnumerateArray())
                {
                    var fmtName = GetString(fmt, "format_name");
                    if (!fmt.TryGetProperty("codec", out var codecs) || codecs.ValueKind != JsonValueKind.Array) continue;

                    foreach (var codec in codecs.EnumerateArray())
                    {
                        var codecName = GetString(codec, "codec_name");
                        var curQn = GetInt32(codec, "current_qn");
                        if (result.CurrentQuality == 0 && curQn > 0) result.CurrentQuality = curQn;

                        if (codec.TryGetProperty("accept_qn", out var acc) && acc.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var a in acc.EnumerateArray())
                            {
                                if (a.TryGetInt32(out var qv)) acceptedQns.Add(qv);
                            }
                        }

                        var baseUrl = GetString(codec, "base_url");
                        if (string.IsNullOrEmpty(baseUrl)
                            || !codec.TryGetProperty("url_info", out var urlInfos)
                            || urlInfos.ValueKind != JsonValueKind.Array)
                        {
                            continue;
                        }

                        foreach (var ui in urlInfos.EnumerateArray())
                        {
                            var host = GetString(ui, "host");
                            var extra = GetString(ui, "extra");
                            if (!string.IsNullOrEmpty(host))
                            {
                                result.Streams.Add(new LiveStreamCandidate
                                {
                                    Protocol = proto,
                                    Format = fmtName,
                                    Codec = codecName,
                                    Url = host + baseUrl + extra
                                });
                            }
                        }
                    }
                }
            }
        }

        foreach (var qid in acceptedQns.OrderByDescending(x => x))
        {
            result.AvailableQualities.Add(new QualityOption
            {
                QualityId = qid,
                Label = qnLabels.TryGetValue(qid, out var l) ? l : $"画质 {qid}",
                IsAvailable = true
            });
        }

        return result;
    }

    public async Task<LiveDanmuHostInfo?> GetLiveDanmuInfoAsync(long realRoomId, CancellationToken ct = default)
    {
        var referer = $"https://live.bilibili.com/{realRoomId}";
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (attempt == 1) InvalidateWbiKeys();
                using var doc = await GetWbiJsonAsync(
                    "https://api.live.bilibili.com/xlive/web-room/v1/index/getDanmuInfo",
                    new Dictionary<string, string>
                    {
                        ["id"] = realRoomId.ToString(),
                        ["type"] = "0",
                        ["web_location"] = "444.8"
                    },
                    ct,
                    isLive: true,
                    liveReferer: referer);

                if (GetInt32(doc.RootElement, "code") == 0
                    && doc.RootElement.TryGetProperty("data", out var data)
                    && data.ValueKind == JsonValueKind.Object)
                {
                    var info = new LiveDanmuHostInfo
                    {
                        Token = GetString(data, "token")
                    };

                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (data.TryGetProperty("host_list", out var hosts) && hosts.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var h in hosts.EnumerateArray())
                        {
                            var host = GetString(h, "host");
                            var port = GetInt32(h, "wss_port");
                            if (!string.IsNullOrEmpty(host))
                            {
                                var actualPort = port > 0 ? port : 443;
                                if (seen.Add($"{host}:{actualPort}"))
                                {
                                    info.Hosts.Add((host, actualPort));
                                }
                            }
                        }
                    }

                    // Always keep standard port-443 endpoint as fallback in case port 2245 is blocked by proxy/firewall
                    if (seen.Add("broadcastlv.chat.bilibili.com:443"))
                    {
                        info.Hosts.Add(("broadcastlv.chat.bilibili.com", 443));
                    }
                    return info;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Retry once with refreshed WBI keys, then fall back below
            }
        }

        return new LiveDanmuHostInfo
        {
            Token = string.Empty,
            Hosts = [("broadcastlv.chat.bilibili.com", 443)]
        };
    }

    public async Task<List<LiveChatMessage>> GetLiveDanmuHistoryAsync(long realRoomId, CancellationToken ct = default)
    {
        var list = new List<LiveChatMessage>();
        try
        {
            await EnsureGuestCookiesAsync(ct);
            using var req = CreateLiveRequest(
                HttpMethod.Get,
                $"https://api.live.bilibili.com/xlive/web-room/v1/dM/gethistory?roomid={realRoomId}",
                $"https://live.bilibili.com/{realRoomId}");
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return list;

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (GetInt32(doc.RootElement, "code") != 0
                || !doc.RootElement.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.Object
                || !data.TryGetProperty("room", out var roomArr)
                || roomArr.ValueKind != JsonValueKind.Array)
            {
                return list;
            }

            foreach (var item in roomArr.EnumerateArray())
            {
                var text = GetString(item, "text");
                if (string.IsNullOrWhiteSpace(text)) continue;

                var userName = GetString(item, "nickname");
                if (string.IsNullOrWhiteSpace(userName)) userName = "观众";

                string medalName = string.Empty;
                int medalLevel = 0;
                if (item.TryGetProperty("medal", out var medal) && medal.ValueKind == JsonValueKind.Array && medal.GetArrayLength() >= 2)
                {
                    if (medal[0].TryGetInt32(out var ml)) medalLevel = ml;
                    medalName = medal[1].ValueKind == JsonValueKind.String ? medal[1].GetString() ?? string.Empty : string.Empty;
                }

                list.Add(new LiveChatMessage
                {
                    UserName = userName,
                    Content = text,
                    ColorHex = "#FFFFFF",
                    MedalName = medalName,
                    MedalLevel = medalLevel
                });
            }
        }
        catch
        {
            // Non-fatal: history is optional warm-up before WebSocket traffic arrives
        }
        return list;
    }

    public async Task<(bool Ok, string Message)> SendLiveDanmakuAsync(long realRoomId, string message, CancellationToken ct = default)
    {
        var csrf = GetCookieValue("bili_jct");
        if (string.IsNullOrEmpty(csrf)) return (false, "请先登录 B 站账号再发弹幕");

        var trimmed = message.Trim();
        if (string.IsNullOrEmpty(trimmed)) return (false, "请输入弹幕内容");

        await EnsureGuestCookiesAsync(ct);

        using var req = CreateLiveRequest(
            HttpMethod.Post,
            "https://api.live.bilibili.com/msg/send",
            $"https://live.bilibili.com/{realRoomId}");
        req.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["bubble"] = "0",
            ["msg"] = trimmed,
            ["color"] = "16777215",
            ["mode"] = "1",
            ["fontsize"] = "25",
            ["rnd"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(),
            ["roomid"] = realRoomId.ToString(),
            ["csrf"] = csrf,
            ["csrf_token"] = csrf
        });

        try
        {
            using var resp = await _http.SendAsync(req, ct);
            var raw = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                return (false, $"发送失败 (HTTP {(int)resp.StatusCode})");
            }

            using var doc = JsonDocument.Parse(raw);
            var code = GetInt32(doc.RootElement, "code");
            var msg = GetString(doc.RootElement, "msg");
            if (string.IsNullOrEmpty(msg)) msg = GetString(doc.RootElement, "message");

            if (code == 0)
            {
                // Bilibili returns code=0 with special msg codes when a live message is silently dropped/filtered
                return msg.ToLowerInvariant() switch
                {
                    "" or "0" or "ok" => (true, "弹幕已发送"),
                    "f" => (false, "弹幕触发直播间风控或屏蔽词，未能发出"),
                    "k" => (false, "弹幕包含屏蔽词，未能发出"),
                    "fire" => (false, "发言过于频繁，请稍后再试"),
                    "max limit" => (false, "弹幕字数超出当前直播间限制"),
                    "msg repeat" => (false, "请勿短时间内重复发送相同弹幕"),
                    "msg in 1s" => (false, "发送太快了，请稍等 1 秒"),
                    _ => (false, msg)
                };
            }

            return (false, string.IsNullOrEmpty(msg) ? $"发送失败 ({code})" : msg);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (false, $"发送弹幕失败：{ex.Message}");
        }
    }

    public static long? TryExtractLiveRoomId(string rawInput)
    {
        var input = rawInput.Trim();
        if (string.IsNullOrEmpty(input)) return null;

        var m = LiveRoomUrlRegex().Match(input);
        if (m.Success && long.TryParse(m.Groups[1].Value, out var id) && id > 0)
        {
            return id;
        }
        return null;
    }

    private static HttpRequestMessage CreateLiveRequest(HttpMethod method, string url, string? referer = null)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Referrer = new Uri(string.IsNullOrWhiteSpace(referer) ? "https://live.bilibili.com/" : referer);
        req.Headers.TryAddWithoutValidation("Origin", "https://live.bilibili.com");
        return req;
    }

    [GeneratedRegex(@"(?:live\.bilibili\.com/(?:blanc/)?|live:)(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LiveRoomUrlRegex();
}
