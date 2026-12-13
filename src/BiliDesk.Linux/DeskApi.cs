using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using BiliDesk.Services;

namespace BiliDesk.Linux;

// The renderer may call only these methods. Keep cookie access, signing, and
// the live WebSocket credentials on the .NET side of the IPC boundary.
internal sealed class DeskApi(BiliApiService api, LocalMediaServer media) : IDisposable
{
    private readonly Playback playback = new(media);
    private readonly LiveChat chat = new(api);

    public async Task<object?> InvokeAsync(string method, JsonElement args, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var p = new Parameters(args);
        switch (method)
        {
            case "GetRecommendedFeed":
                return await api.GetRecommendedFeedAsync(p.Int("freshIdx", 1), p.Size(20), ct);
            case "GetPopular":
                return await api.GetPopularAsync(p.Page, p.Size(20), ct);
            case "SearchVideos":
                return await api.SearchVideosAsync(p.Text("keyword"), p.Text("order", "totalrank"), p.Page, p.Size(), ct);
            case "ResolveVideoIdentifier":
                return await ResolveIdentifierAsync(p.Text("rawInput"), ct);
            case "GetDynamicVideos":
                return await api.GetDynamicVideosAsync(p.Text("offset", ""), ct);
            case "GetWatchLater":
                return await api.GetWatchLaterAsync(ct);
            case "GetHistory":
                return await api.GetHistoryAsync(p.OptionalId("max") ?? 0, p.OptionalId("viewAt") ?? 0, p.Size(), ct);
            case "GetFavoriteFolders":
                return await api.GetFavoriteFoldersAsync(p.Id("mid"), p.OptionalId("checkAid"), ct);
            case "GetFavoriteResources":
                return await api.GetFavoriteResourcesAsync(p.Id("mediaId"), p.Page, p.Size(20), ct);
            case "GetUserSpaceProfile":
                return await api.GetUserSpaceProfileAsync(p.Id("mid"), ct)
                    ?? throw new InvalidOperationException("无法读取 UP 主资料");
            case "GetUserSpaceVideos":
                return await api.GetUserSpaceVideosAsync(p.Id("mid"), p.Text("order", "pubdate"), p.Page, p.Size(), ct);

            case "GetVideoDetail":
                var id = p.Text("bvidOrAid");
                if (!Regex.IsMatch(id, @"^(?:BV[a-zA-Z0-9]{10}|[Aa][Vv][0-9]+)$"))
                    throw new ArgumentException("视频编号无效");
                return await api.GetVideoDetailAsync(id, ct)
                    ?? throw new InvalidOperationException("未找到该视频或视频已下架");
            case "GetRelatedVideos":
                return await api.GetRelatedVideosAsync(p.Text("bvid"), ct);
            case "GetPlayUrl":
            case "GetBangumiPlayUrl":
                var quality = p.Int("quality", 80);
                var streams = method == "GetBangumiPlayUrl"
                    ? await api.GetBangumiPlayUrlAsync(p.Id("epId"), p.Id("cid"), p.Text("bvid", ""), quality, ct)
                    : await api.GetPlayUrlAsync(p.Text("bvid"), p.Id("cid"), quality, ct);
                return playback.Video(streams, quality);
            case "GetDanmaku":
                return await api.GetDanmakuAsync(p.Id("cid"), p.Int("durationSeconds", 360), ct);
            case "GetComments":
                return await api.GetCommentsAsync(p.Id("aid"), p.Int("mode", 3), p.Page, ct);
            case "GetSubReplies":
                var thread = await api.GetSubRepliesAsync(p.Id("aid"), p.Id("rootRpid"), p.Page, p.Size(20), ct);
                return new { thread.Replies, thread.TotalCount, thread.HasMore };
            case "GetVideoRelationStatus":
                return await api.GetVideoRelationStatusAsync(p.Id("aid"), p.Text("bvid"), p.OptionalId("ownerMid") ?? 0, ct);
            case "ReportHeartbeat":
                await api.ReportHeartbeatAsync(p.Id("aid"), p.Id("cid"), p.Int("playedSeconds", 0),
                    p.OptionalId("epId"), p.OptionalId("seasonId"), ct);
                return new { ok = true };

            case "LikeComment":
                return Result(await api.LikeCommentAsync(p.Id("aid"), p.Id("rpid"), p.Flag("like"), ct));
            case "LikeVideo":
                return Result(await api.LikeVideoAsync(p.Text("bvid"), p.Flag("like"), ct));
            case "CoinVideo":
                return Result(await api.CoinVideoAsync(p.Id("aid"), p.Int("multiply", 2), p.Flag("selectLike", true), ct));
            case "TripleVideo":
                var triple = await api.TripleVideoAsync(p.Text("bvid"), ct);
                return new { triple.Ok, triple.Liked, triple.Coined, triple.Favorited, triple.Message };
            case "UpdateVideoFavorites":
                return Result(await api.UpdateVideoFavoritesAsync(p.Id("aid"), p.Ids("addFolderIds"), p.Ids("delFolderIds"), ct));
            case "ModifyFollow":
                return Result(await api.ModifyFollowAsync(p.Id("targetMid"), p.Flag("follow"), ct));
            case "AddWatchLater":
                return Result(await api.AddWatchLaterAsync(p.Text("bvid"), ct));
            case "SendDanmaku":
                return Result(await api.SendDanmakuAsync(p.Id("aid"), p.Id("cid"), p.Text("message"),
                    p.Int("progressMs", 0), (uint)p.Int("color", 0xFFFFFF), p.Int("mode", 1), ct));
            case "SendComment":
                var comment = await api.SendCommentAsync(p.Id("aid"), p.Text("message"),
                    p.OptionalId("rootRpid"), p.OptionalId("parentRpid"), ct);
                return new { comment.Ok, comment.Message, comment.Rpid };

            case "GetMyBangumiFollowList":
                return await api.GetMyBangumiFollowListAsync(p.Id("mid"), p.Int("type", 1),
                    p.Int("followStatus", 0), p.Page, p.Size(), ct);
            case "GetBangumiIndex":
                return await api.GetBangumiIndexAsync(p.Int("seasonType", 1), p.Int("order", 3), p.Page, p.Size(), ct);
            case "GetBangumiTimeline":
                return await api.GetBangumiTimelineAsync(p.Int("types", 1), ct);
            case "GetBangumiSeasonDetail":
                return await api.GetBangumiSeasonDetailAsync(p.OptionalId("seasonId"), p.OptionalId("epId"), ct)
                    ?? throw new InvalidOperationException("未找到该番剧或暂无可播放剧集");
            case "ModifyBangumiFollow":
                return Result(await api.ModifyBangumiFollowAsync(p.Id("seasonId"), p.Flag("follow"), ct));

            case "GetFollowedLiveRooms":
                return await api.GetFollowedLiveRoomsAsync(p.Page, p.Size(), ct);
            case "GetRecommendedLiveRooms":
                var rooms = await api.GetRecommendedLiveRoomsAsync(p.Int("parentAreaId", 0), p.Page, p.Size(), ct);
                return new { rooms.Items, rooms.HasMore };
            case "GetLiveRoomDetail":
                return await api.GetLiveRoomDetailAsync(p.Id("roomId"), ct)
                    ?? throw new InvalidOperationException("未找到该直播间");
            case "GetLivePlayInfo":
                var qn = p.Int("quality", 10000);
                return playback.Live(await api.GetLivePlayInfoAsync(p.Id("realRoomId"), qn, ct), qn);
            case "SendLiveDanmaku":
                return Result(await api.SendLiveDanmakuAsync(p.Id("realRoomId"), p.Text("message"), ct));
            case "StartLiveChat":
                await chat.StartAsync(p.Id("realRoomId"), ct);
                return new { ok = true };
            case "ReadLiveChat":
                return chat.Read(p.OptionalId("realRoomId"));
            case "StopLiveChat":
                chat.Stop(p.OptionalId("realRoomId"));
                return new { ok = true };
            default:
                throw new ArgumentException("不支持的客户端请求");
        }
    }

    private static object Result((bool Ok, string Message) result) => new { result.Ok, result.Message };

    private async Task<string?> ResolveIdentifierAsync(string input, CancellationToken ct)
    {
        // Pass only a recognized ID or the short link itself, never unrelated
        // URLs that may also be present in text pasted from the clipboard.
        var id = Regex.Match(input, @"BV[a-zA-Z0-9]{10}|\bav[0-9]+\b", RegexOptions.IgnoreCase);
        if (id.Success)
        {
            var prefix = id.Value.StartsWith("av", StringComparison.OrdinalIgnoreCase) ? "av" : "BV";
            return prefix + id.Value[2..];
        }
        var link = Regex.Match(input, @"\b(?:https?://)?b23\.tv/([a-zA-Z0-9]+)", RegexOptions.IgnoreCase);
        return link.Success ? await api.ResolveVideoIdentifierAsync("https://b23.tv/" + link.Groups[1].Value, ct) : null;
    }

    public void Dispose() => chat.Dispose();

    // Bilibili IDs can exceed Number.MAX_SAFE_INTEGER. Accept decimal strings
    // without any intermediate conversion to a floating-point value.
    private readonly struct Parameters(JsonElement args)
    {
        private JsonElement Value(string key) =>
            args.ValueKind == JsonValueKind.Object && args.TryGetProperty(key, out var value) ? value : default;

        private static ArgumentException Invalid(string key) => new($"参数无效：{key}");

        public string Text(string key, string? fallback = null) => Value(key).ValueKind switch
        {
            JsonValueKind.String => Value(key).GetString()!,
            JsonValueKind.Null or JsonValueKind.Undefined when fallback != null => fallback,
            _ => throw Invalid(key)
        };

        public bool Flag(string key, bool? fallback = null) => Value(key).ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Undefined when fallback.HasValue => fallback.Value,
            _ => throw Invalid(key)
        };

        public int Int(string key, int fallback)
        {
            var value = Value(key);
            if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return fallback;
            return int.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
                ? n : throw Invalid(key);
        }

        public int Page => Math.Max(1, Int("page", 1));
        public int Size(int fallback = 24) => Math.Clamp(Int("pageSize", fallback), 1, 100);

        private static long ParseId(string key, JsonElement value) =>
            long.TryParse(value.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                ? n : throw Invalid(key);

        public long Id(string key) => OptionalId(key) ?? throw Invalid(key);

        public long? OptionalId(string key)
        {
            var value = Value(key);
            if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return null;
            var n = ParseId(key, value);
            return n > 0 ? n : null;
        }

        public long[] Ids(string key) =>
            Value(key).EnumerateArray().Select(item => ParseId(key, item)).ToArray();
    }
}
