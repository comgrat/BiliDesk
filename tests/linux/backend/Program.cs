using System.Text.Json;
using BiliDesk.Linux;
using BiliDesk.Models;
using BiliDesk.Services;

// Offline checks. No listener is started and no network calls are possible.
var transport = new FixtureTransport();
using var api = new BiliApiService(transport);
using var media = new LocalMediaServer();
using var desk = new DeskApi(api, media);
var playback = new Playback(media);
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new IdConverter() } };
var passed = 0;

void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException($"Check failed: {name}");
    passed++;
}

JsonElement Json(object? value) => JsonSerializer.SerializeToElement(value, json);
var defaults = Json(new AppSettings());
Check(defaults.GetProperty("defaultVolume").GetDouble() == 0.85, "default volume");
Check(defaults.GetProperty("autoPlayCountdownSeconds").GetInt32() == 5, "default autoplay countdown");
async Task<JsonElement> Call(string method, object input) =>
    Json(await desk.InvokeAsync(method, Json(input), CancellationToken.None));

async Task Reject(string method, object input)
{
    try { await Call(method, input); }
    catch (ArgumentException) { passed++; return; }
    throw new InvalidOperationException($"Expected {method} to reject this request");
}

var bv = await Call("ResolveVideoIdentifier", new { rawInput = "分享 https://www.bilibili.com/video/BV1GJ411x7h7?p=1" });
Check(bv.GetString() == "BV1GJ411x7h7", "BVID retains case");
var av = await Call("ResolveVideoIdentifier", new { rawInput = "AV2020" });
Check(av.GetString() == "av2020", "AV number");
var search = await Call("ResolveVideoIdentifier", new { rawInput = "Linux 桌面" });
Check(search.ValueKind == JsonValueKind.Null, "plain search text");

const long rpid = 9007199254740997L;
var wireId = Json(new CommentItem { Rpid = rpid }).GetProperty("rpid");
Check(wireId.GetString() == "9007199254740997" && wireId.Deserialize<long>(json) == rpid, "64-bit comment ID");
var like = await Call("LikeComment", new { aid = 1234, rpid = wireId, like = true });
Check(!like.GetProperty("ok").GetBoolean(), "guest comment like blocked");
var dm = await Call("SendDanmaku", new { aid = "1234", cid = "4567", message = "test", progressMs = 1000 });
Check(!dm.GetProperty("ok").GetBoolean(), "guest danmaku blocked");
var folders = await Call("UpdateVideoFavorites", new { aid = 1, addFolderIds = new object[] { "12345", 3456 }, delFolderIds = Array.Empty<int>() });
Check(!folders.GetProperty("ok").GetBoolean(), "guest favorites blocked");
Check((await Call("ReadLiveChat", new { })).GetArrayLength() == 0, "empty chat");
Check((await Call("StopLiveChat", new { })).GetProperty("ok").GetBoolean(), "stop without room");
await Reject("GetCookieValue", new { name = "SESSDATA" });
await Reject("ExportSession", new { });
await Reject("GetLiveDanmuInfo", new { realRoomId = 1 });
await Reject("GetVideoDetail", new { bvidOrAid = "av123&other=1" });
await Reject("GetLiveRoomDetail", new { roomId = "-1" });
Check(transport.Calls == 0, "guest mutations rejected locally");

api.ApplySession(new BiliSession { Cookies = { ["bili_jct"] = "fixture", ["buvid3"] = "offline" } });
async Task<JsonElement> Post(string method, object args, string path, params (string Key, string Value)[] fields)
{
    var before = transport.Calls;
    var result = await Call(method, args);
    Check(result.GetProperty("ok").GetBoolean() && transport.Calls == before + 1 && transport.Path == path
        && transport.Form["csrf"] == "fixture" && fields.All(f => transport.Form[f.Key] == f.Value), method);
    return result;
}

const string bvid = "BV1GJ411x7h7";
await Post("LikeVideo", new { bvid, like = false }, "/x/web-interface/archive/like", ("like", "2"));
await Post("CoinVideo", new { aid = "11", multiply = 1, selectLike = false }, "/x/web-interface/coin/add", ("multiply", "1"), ("select_like", "0"));
var triple = await Post("TripleVideo", new { bvid }, "/x/web-interface/archive/like/triple", ("bvid", bvid));
Check(triple.GetProperty("liked").GetBoolean() && !triple.GetProperty("coined").GetBoolean()
    && triple.GetProperty("favorited").GetBoolean(), "partial triple result");
await Post("AddWatchLater", new { bvid }, "/x/v2/history/toview/add", ("bvid", bvid));
await Post("ModifyFollow", new { targetMid = "13", follow = true }, "/x/relation/modify", ("fid", "13"), ("act", "1"));
await Post("ModifyBangumiFollow", new { seasonId = "14", follow = false }, "/pgc/web/follow/del", ("season_id", "14"));
await Post("UpdateVideoFavorites", new { aid = "11", addFolderIds = new[] { "21", "22" }, delFolderIds = new[] { 23 } },
    "/x/v3/fav/resource/deal", ("add_media_ids", "21,22"), ("del_media_ids", "23"));
await Post("LikeComment", new { aid = 11, rpid = wireId, like = true }, "/x/v2/reply/action", ("rpid", "9007199254740997"));
var reply = await Post("SendComment", new { aid = 11, message = "测试 & +", rootRpid = wireId, parentRpid = "33" },
    "/x/v2/reply/add", ("root", "9007199254740997"), ("parent", "33"), ("message", "测试 & +"));
Check(reply.GetProperty("rpid").GetString() == "9007199254740999", "reply ID");
await Post("SendDanmaku", new { aid = 11, cid = 12, message = "测试", progressMs = 4080 },
    "/x/v2/dm/post", ("oid", "12"), ("msg", "测试"), ("progress", "4080"));
await Post("SendLiveDanmaku", new { realRoomId = "15", message = "测试" }, "/msg/send", ("roomid", "15"), ("msg", "测试"));
await Post("ReportHeartbeat", new { aid = 11, cid = 12, epId = "16", seasonId = 14, playedSeconds = 35 },
    "/x/click-interface/web/heartbeat", ("played_time", "35"), ("epid", "16"), ("sid", "14"));
transport.Response = """{"code":-101,"message":"请登录"}""";
var rejected = await Call("AddWatchLater", new { bvid });
Check(!rejected.GetProperty("ok").GetBoolean() && rejected.GetProperty("message").GetString() == "请登录", "server rejection");
api.ClearCookies();

var video = Json(playback.Video(new PlayUrlInfo
{
    VideoStreams =
    [
        new() { Id = 16, BaseUrl = "https://cdn.example/a" },
        new() { Id = 64, BaseUrl = "https://mcdn.example/b", BackupUrls = ["https://upos-abc.example/b", "https://mcdn.example/b"] },
        new() { Id = 120, BaseUrl = "https://cdn.example/c" }
    ],
    AudioStreams =
    [
        new() { Id = 8, BaseUrl = "https://cdn.example/d", Bandwidth = 4400 },
        new() { Id = 9, BaseUrl = "https://cdn.example/e", Bandwidth = 4800 }
    ],
    AvailableQualities = [new() { QualityId = 64, Label = "720p", IsAvailable = true }]
}, 80));
var stream = video.GetProperty("videoStreams")[0];
Check(video.GetProperty("currentQuality").GetInt32() == 64, "best quality below preference");
Check(stream.GetProperty("proxyUrl").GetString() == media.BuildProxyUrl("https://upos-abc.example/b"), "CDN priority");
Check(stream.GetProperty("backupProxyUrls").GetArrayLength() == 1, "backup deduplication");
Check(video.GetProperty("fallbackVideoStreams")[0].GetProperty("id").GetInt32() == 120, "fallback quality");
Check(video.GetProperty("audioStreams")[0].GetProperty("id").GetInt32() == 9, "audio bitrate");
Check(video.GetProperty("qualities")[0].GetProperty("available").GetBoolean(), "quality menu");
var mp4 = Json(playback.Video(new PlayUrlInfo { FallbackMp4Url = "https://cdn.example/movie.mp4" }, 80));
Check(mp4.GetProperty("fallbackMp4Url").GetString() == media.BuildProxyUrl("https://cdn.example/movie.mp4"), "MP4 fallback");

var live = Json(playback.Live(new LivePlayInfo
{
    Streams =
    [
        new() { Format = "flv", Protocol = "http_stream", Codec = "avc", Url = "https://cdn.example/a" },
        new() { Format = "fmp4", Protocol = "http_hls", Codec = "hevc", Url = "https://cdn.example/b" },
        new() { Format = "fmp4", Protocol = "http_hls", Codec = "avc", Url = "https://cdn.example/c" }
    ]
}, 10000));
Check(live.GetProperty("liveStreams").GetArrayLength() == 2, "HLS filtering");
Check(live.GetProperty("liveStreams")[0].GetProperty("rawUrl").GetString() == "https://cdn.example/c", "live AVC preferred");
Check(live.GetProperty("currentQuality").GetInt32() == 10000, "live quality");

// Verify offline VideoDetail parsing: rotated portrait dimension + UGC collection (合集) + multi-P pages
api.ApplySession(new BiliSession { Cookies = { ["buvid3"] = "offline" } });
transport.GetResponse = """
{
  "code": 0,
  "data": {
    "aid": 999,
    "bvid": "BV1GJ411x7h7",
    "cid": 1001,
    "title": "竖屏合集测试",
    "desc": "简介文本",
    "duration": 90,
    "dimension": { "width": 1920, "height": 1080, "rotate": 1 },
    "pages": [
      { "cid": 1001, "page": 1, "part": "P1", "duration": 45, "dimension": { "width": 1920, "height": 1080, "rotate": 1 } },
      { "cid": 1002, "page": 2, "part": "P2", "duration": 45, "dimension": { "width": 1080, "height": 1920, "rotate": 0 } }
    ],
    "ugc_season": {
      "id": 777,
      "title": "开发日志合集",
      "ep_count": 2,
      "sections": [
        {
          "id": 1,
          "title": "正片",
          "episodes": [
            { "id": 10, "aid": 999, "cid": 1001, "bvid": "BV1GJ411x7h7", "title": "第1期", "arc": { "duration": 90 } },
            { "id": 11, "aid": 1000, "cid": 2001, "bvid": "BV1xx411c7mD", "title": "第2期", "arc": { "duration": 120 } }
          ]
        }
      ]
    }
  }
}
""";
var parsedDetail = await Call("GetVideoDetail", new { bvidOrAid = "BV1GJ411x7h7" });
Check(parsedDetail.GetProperty("dimensionWidth").GetInt32() == 1080
      && parsedDetail.GetProperty("dimensionHeight").GetInt32() == 1920,
    "rotated portrait dimension swaps width and height");
Check(parsedDetail.GetProperty("pages").GetArrayLength() == 2
      && parsedDetail.GetProperty("pages")[0].GetProperty("dimensionWidth").GetInt32() == 1080,
    "page dimensions parsed with rotation");
var collection = parsedDetail.GetProperty("collection");
Check(collection.GetProperty("title").GetString() == "开发日志合集"
      && collection.GetProperty("sections")[0].GetProperty("episodes").GetArrayLength() == 2
      && collection.GetProperty("sections")[0].GetProperty("episodes")[1].GetProperty("bvid").GetString() == "BV1xx411c7mD",
    "UGC season collection parsed cleanly");
transport.GetResponse = null;
api.ClearCookies();

Console.WriteLine($"{passed} backend checks passed");

sealed class FixtureTransport : HttpMessageHandler
{
    public int Calls { get; private set; }
    public string? Path { get; private set; }
    public System.Collections.Specialized.NameValueCollection Form { get; private set; } = new();
    public string Response { get; set; } =
        """{"code":0,"data":{"rpid":9007199254740999,"like":true,"coin":false,"fav":true}}""";
    public string? GetResponse { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Calls++;
        Path = request.RequestUri!.AbsolutePath;
        if (request.Method == HttpMethod.Get && GetResponse is not null)
        {
            return new HttpResponseMessage { Content = new StringContent(GetResponse) };
        }
        if (request.Method != HttpMethod.Post || request.Content is null)
            throw new InvalidOperationException("Expected a form POST");
        Form = System.Web.HttpUtility.ParseQueryString(await request.Content.ReadAsStringAsync(ct));
        return new HttpResponseMessage { Content = new StringContent(Response) };
    }
}
