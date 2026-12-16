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
Check(!defaults.GetProperty("loopSingle").GetBoolean(), "default loopSingle false");
Check(defaults.GetProperty("advancedDanmakuEnabled").GetBoolean(), "default advanced danmaku enabled");
Check(defaults.GetProperty("subtitleEnabled").GetBoolean(), "default subtitle enabled");
Check(Math.Abs(defaults.GetProperty("subtitleScale").GetDouble() - 1.0) < 0.001, "default subtitle scale");
Check(Math.Abs(defaults.GetProperty("subtitleBgOpacity").GetDouble() - 0.62) < 0.001, "default subtitle bg opacity");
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

// Comprehensive ResolveInput checks (offline local + mocked HTTP redirect / API resolution)
Check((await Call("ResolveInput", new { rawInput = "我的世界 EP01" })).ValueKind == JsonValueKind.Null, "plain text with EP01 stays search");
Check((await Call("ResolveInput", new { rawInput = "RTX 5090 AV1 编码" })).ValueKind == JsonValueKind.Null, "plain text with AV1 stays search");
Check((await Call("ResolveInput", new { rawInput = "高达 SS100 拼装" })).ValueKind == JsonValueKind.Null, "plain text with SS100 stays search");
Check((await Call("ResolveInput", new { rawInput = "md5 校验工具" })).ValueKind == JsonValueKind.Null, "plain text with md5 stays search");
Check((await Call("ResolveInput", new { rawInput = "https://evil-b23.tv/abc1234" })).ValueKind == JsonValueKind.Null && transport.Calls == 0,
    "non-bilibili spoofed short host never triggers HTTP");

var lowerBv = await Call("ResolveInput", new { rawInput = "bv1GJ411x7h7?p=3" });
Check(lowerBv.GetProperty("kind").GetString() == "video"
      && lowerBv.GetProperty("bvidOrAid").GetString() == "BV1GJ411x7h7"
      && lowerBv.GetProperty("page").GetInt32() == 3, "lowercase bv prefix + ?p=3");

var mobileLive = await Call("ResolveInput", new { rawInput = "【直播】https://live.bilibili.com/h5/214532?from=share，快来！" });
Check(mobileLive.GetProperty("kind").GetString() == "live" && mobileLive.GetProperty("roomId").GetString() == "214532",
    "live h5 URL with trailing Chinese punctuation");

var spaceLink = await Call("ResolveInput", new { rawInput = "UP主 m.bilibili.com/space/42" });
Check(spaceLink.GetProperty("kind").GetString() == "space" && spaceLink.GetProperty("mid").GetString() == "42",
    "schemeless mobile space URL");

var legacyAcg = await Call("ResolveInput", new { rawInput = "acg.tv/u42" });
Check(legacyAcg.GetProperty("kind").GetString() == "space" && legacyAcg.GetProperty("mid").GetString() == "42",
    "legacy acg.tv user link");

var deepVideo = await Call("ResolveInput", new { rawInput = "bilibili://video/170001?p=2" });
Check(deepVideo.GetProperty("kind").GetString() == "video"
      && deepVideo.GetProperty("bvidOrAid").GetString() == "av170001"
      && deepVideo.GetProperty("page").GetInt32() == 2, "bilibili:// numeric aid deep link");

var festival = await Call("ResolveInput", new { rawInput = "https://www.bilibili.com/festival/2025bnj?bvid=BV1xx411c7mD&cid=9988" });
Check(festival.GetProperty("kind").GetString() == "video"
      && festival.GetProperty("bvidOrAid").GetString() == "BV1xx411c7mD"
      && festival.GetProperty("cid").GetString() == "9988", "festival URL with bvid and cid");

var wrappedJump = await Call("ResolveInput", new { rawInput = "https://mall.bilibili.com/jump.html?url=https%3A%2F%2Fwww.bilibili.com%2Fvideo%2FBV1xx411c7mD%3Fp%3D4" });
Check(wrappedJump.GetProperty("kind").GetString() == "video"
      && wrappedJump.GetProperty("bvidOrAid").GetString() == "BV1xx411c7mD"
      && wrappedJump.GetProperty("page").GetInt32() == 4, "mall jump wrapper URL");

// Mocked HTTP redirects & API lookups (still 100% offline via FixtureTransport)
var callsBeforeHttp = transport.Calls;
transport.CustomHandler = req =>
{
    var url = req.RequestUri!.AbsoluteUri;
    HttpResponseMessage Redirect(string to)
    {
        var r = new HttpResponseMessage(System.Net.HttpStatusCode.Found);
        r.Headers.Location = new Uri(to, UriKind.RelativeOrAbsolute);
        return r;
    }

    if (url.StartsWith("https://b23.tv/cm-abc_123", StringComparison.OrdinalIgnoreCase))
        return Redirect("http://www.bilibili.com/video/BV1xx411c7mD?p=2&share_source=copy_web");
    if (url.StartsWith("https://bili2233.cn/live777", StringComparison.OrdinalIgnoreCase))
        return Redirect("https://live.bilibili.com/h5/777?broadcast_type=0");
    if (url.StartsWith("https://bili22.cn/bgm888", StringComparison.OrdinalIgnoreCase))
        return Redirect("https://b23.tv/hop2bgm");
    if (url.StartsWith("https://b23.tv/hop2bgm", StringComparison.OrdinalIgnoreCase))
        return Redirect("https://m.bilibili.com/bangumi/play/ep200170?share_medium=android");
    if (url.StartsWith("https://bili33.cn/up42", StringComparison.OrdinalIgnoreCase))
        return Redirect("https://m.bilibili.com/space/42?share_source=copy_web");
    if (url.StartsWith("https://b23.tv/EP12345", StringComparison.Ordinal))
        return Redirect("https://www.bilibili.com/video/BV1GJ411x7h7");
    if (url.StartsWith("https://b23.tv/htmlRedir", StringComparison.OrdinalIgnoreCase))
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent(
                "<html><head><meta http-equiv=\"refresh\" content=\"0;url=https://www.bilibili.com/bangumi/play/ss12548\"></head></html>",
                System.Text.Encoding.UTF8, "text/html")
        };
    if (url.StartsWith("https://b23.tv/mdJump", StringComparison.OrdinalIgnoreCase))
        return Redirect("https://www.bilibili.com/bangumi/media/md28229899");
    if (url.StartsWith("https://api.bilibili.com/pgc/review/user?media_id=28229899", StringComparison.OrdinalIgnoreCase))
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("""{"code":0,"result":{"media":{"season_id":34430}}}""")
        };
    if (url.StartsWith("https://b23.tv/dynJump", StringComparison.OrdinalIgnoreCase))
        return Redirect("https://www.bilibili.com/opus/9876543210");
    if (url.StartsWith("https://api.bilibili.com/x/polymer/web-dynamic/v1/detail?id=9876543210", StringComparison.OrdinalIgnoreCase))
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("""{"code":0,"data":{"item":{"modules":{"module_dynamic":{"major":{"archive":{"bvid":"BV1xx411c7mD"}}}}}}}""")
        };
    if (url.StartsWith("https://www.bilibili.com/", StringComparison.OrdinalIgnoreCase))
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("") };
    return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
};

// Share text with misleading EP01 in title, newline, zero-width space, hyphen/underscore short code, Chinese punctuation, and HTTPS->HTTP redirect
var messyShort = await Call("ResolveInput", new { rawInput = "【实况 EP01】\r\n快来看https://b23.tv/\u200Bcm-abc_123，太好看了！" });
Check(messyShort.GetProperty("kind").GetString() == "video"
      && messyShort.GetProperty("bvidOrAid").GetString() == "BV1xx411c7mD"
      && messyShort.GetProperty("page").GetInt32() == 2,
    "b23.tv with hyphen/underscore, title EP01, zero-width char, Chinese punctuation, and HTTP downgrade");

// Schemeless bili2233.cn redirecting to live h5
var bili2233Live = await Call("ResolveInput", new { rawInput = "来看直播bili2233.cn/live777快进来" });
Check(bili2233Live.GetProperty("kind").GetString() == "live" && bili2233Live.GetProperty("roomId").GetString() == "777",
    "schemeless bili2233.cn redirecting to live h5 with adjacent CJK text");

// Multi-hop bili22.cn -> b23.tv -> mobile bangumi ep
var multiHopBgm = await Call("ResolveInput", new { rawInput = "(https://bili22.cn/bgm888)" });
Check(multiHopBgm.GetProperty("kind").GetString() == "bangumi" && multiHopBgm.GetProperty("epId").GetString() == "200170",
    "multi-hop bili22.cn -> b23.tv -> bangumi ep");

// bili33.cn -> mobile space
var spaceShort = await Call("ResolveInput", new { rawInput = "bili33.cn/up42" });
Check(spaceShort.GetProperty("kind").GetString() == "space" && spaceShort.GetProperty("mid").GetString() == "42",
    "schemeless bili33.cn -> user space");

// Uppercase EP12345 random short code resolves via HTTP rather than colliding with bangumi ep12345
var caseSensitiveShort = await Call("ResolveInput", new { rawInput = "https://b23.tv/EP12345" });
Check(caseSensitiveShort.GetProperty("kind").GetString() == "video" && caseSensitiveShort.GetProperty("bvidOrAid").GetString() == "BV1GJ411x7h7",
    "uppercase b23.tv/EP12345 resolves as short code rather than bangumi ep12345");

// Community purified mirror b23.tf rewritten locally to official b23.tv
var mirrorShort = await Call("ResolveInput", new { rawInput = "https://b23.tf/cm-abc_123" });
Check(mirrorShort.GetProperty("kind").GetString() == "video" && mirrorShort.GetProperty("bvidOrAid").GetString() == "BV1xx411c7mD",
    "b23.tf rewritten locally to official b23.tv");

// 200 OK HTML meta-refresh fallback
var htmlRedir = await Call("ResolveInput", new { rawInput = "https://b23.tv/htmlRedir" });
Check(htmlRedir.GetProperty("kind").GetString() == "bangumi" && htmlRedir.GetProperty("seasonId").GetString() == "12548",
    "200 OK HTML meta-refresh fallback");

// b23.tv -> bangumi/media/md -> season_id API lookup
var mdRedir = await Call("ResolveInput", new { rawInput = "https://b23.tv/mdJump" });
Check(mdRedir.GetProperty("kind").GetString() == "bangumi" && mdRedir.GetProperty("seasonId").GetString() == "34430",
    "b23.tv -> bangumi media md resolved to seasonId");

// b23.tv -> opus dynamic -> embedded archive bvid
var dynRedir = await Call("ResolveInput", new { rawInput = "https://b23.tv/dynJump" });
Check(dynRedir.GetProperty("kind").GetString() == "video" && dynRedir.GetProperty("bvidOrAid").GetString() == "BV1xx411c7mD",
    "b23.tv -> opus dynamic resolved to embedded video");

transport.CustomHandler = null;
transport.ResetCalls();
Check(callsBeforeHttp == 0, "local resolution before mocked HTTP made zero network calls");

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

// Verify DmWebViewReply specialDms + seg.so Mode 7/9 merging and CC/AI subtitles
static byte[] Varint(ulong v)
{
    var list = new List<byte>();
    do
    {
        byte b = (byte)(v & 0x7F);
        v >>= 7;
        if (v != 0) b |= 0x80;
        list.Add(b);
    } while (v != 0);
    return list.ToArray();
}
static byte[] FieldBytes(int fn, ReadOnlySpan<byte> payload) =>
    [.. Varint((ulong)((fn << 3) | 2)), .. Varint((ulong)payload.Length), .. payload];
static byte[] FieldStr(int fn, string s) => FieldBytes(fn, System.Text.Encoding.UTF8.GetBytes(s));
static byte[] FieldVarint(int fn, ulong v) => [.. Varint((ulong)(fn << 3)), .. Varint(v)];
static byte[] EncodeElem(long id, int progressMs, int mode, int fontSize, uint color, string content, int weight = 5, int pool = 0) =>
    FieldBytes(1, [
        .. FieldVarint(1, (ulong)id),
        .. FieldVarint(2, (ulong)progressMs),
        .. FieldVarint(3, (ulong)mode),
        .. FieldVarint(4, (ulong)fontSize),
        .. FieldVarint(5, color),
        .. FieldStr(7, content),
        .. FieldVarint(9, (ulong)weight),
        .. FieldVarint(11, (ulong)pool)
    ]);

var dmViewBytes = (byte[])[
    .. FieldBytes(4, FieldVarint(2, 1)),
    .. FieldStr(6, "http://i0.hdslb.com/bfs/dm/test-special.bin")
];
var segBytes = (byte[])[
    .. EncodeElem(1001, 2000, 1, 25, 0xFFFFFF, "普通弹幕"),
    .. EncodeElem(1002, 5000, 7, 32, 0xFF6600, """["0.5","0.5","1-0","3","高级定位弹幕","0","0","0.5","0.2","1000","0","true","黑体"]""", 9, 1)
];
var specialBytes = EncodeElem(2001, 3000, 9, 36, 0xFFFFFF, "def text t1 { content = \"BAS特效字幕\" x = 50% y = 50% }\nset t1 { alpha = 1 } 2s", 10, 2);

transport.CustomHandler = req =>
{
    var url = req.RequestUri!.AbsoluteUri;
    if (url.Contains("/x/v2/dm/web/view", StringComparison.Ordinal))
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(dmViewBytes) };
    if (url.Contains("/x/v2/dm/web/seg.so", StringComparison.Ordinal))
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(segBytes) };
    if (url == "https://i0.hdslb.com/bfs/dm/test-special.bin")
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(specialBytes) };
    if (url.Contains("/x/web-interface/nav", StringComparison.Ordinal))
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("""{"code":0,"data":{"wbi_img":{"img_url":"https://i0.hdslb.com/bfs/wbi/7cd084941338484aae1ad9425b84077c.png","sub_url":"https://i0.hdslb.com/bfs/wbi/4932caff0ff746eab6f01bf08b70ac45.png"}}}""")
        };
    if (url.Contains("/x/player/wbi/v2", StringComparison.Ordinal))
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("""{"code":0,"data":{"subtitle":{"subtitles":[{"id":501,"lan":"zh-CN","lan_doc":"中文（中国）","subtitle_url":"//aisubtitle.hdslb.com/bfs/subtitle/manual.json","type":0,"ai_type":0},{"id":502,"lan":"ai-zh","lan_doc":"中文（自动生成）","subtitle_url":"https://aisubtitle.hdslb.com/bfs/ai_subtitle/ai.json","type":1,"ai_type":2},{"id":503,"lan":"evil","lan_doc":"Blocked","subtitle_url":"https://evil.example.com/sub.json","type":0}]}}}""")
        };
    if (url == "https://aisubtitle.hdslb.com/bfs/subtitle/manual.json")
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("""{"body":[{"from":3.0,"to":5.0,"location":8,"content":"顶部注释"},{"from":0.5,"to":2.5,"location":2,"content":"第一句字幕"}]}""")
        };
    return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
};

var dmMerged = await Call("GetDanmaku", new { aid = 11, cid = 62131, durationSeconds = 120 });
Check(dmMerged.GetArrayLength() == 3
      && dmMerged[0].GetProperty("mode").GetInt32() == 1
      && dmMerged[1].GetProperty("mode").GetInt32() == 9
      && dmMerged[1].GetProperty("pool").GetInt32() == 2
      && dmMerged[1].GetProperty("displayContent").GetString() == "[BAS] BAS特效字幕"
      && dmMerged[2].GetProperty("mode").GetInt32() == 7
      && dmMerged[2].GetProperty("displayContent").GetString() == "[高级] 高级定位弹幕",
    "GetDanmaku merges seg.so Mode 7 and specialDms Mode 9 BAS sorted by time with readable displayContent");

var subTracks = await Call("GetPlayerSubtitles", new { aid = 11, bvid = "BV1GJ411x7h7", cid = 62131 });
Check(subTracks.GetArrayLength() == 2
      && subTracks[0].GetProperty("lan").GetString() == "zh-CN"
      && !subTracks[0].GetProperty("isAi").GetBoolean()
      && subTracks[0].GetProperty("subtitleUrl").GetString() == "https://aisubtitle.hdslb.com/bfs/subtitle/manual.json"
      && subTracks[1].GetProperty("lan").GetString() == "ai-zh"
      && subTracks[1].GetProperty("isAi").GetBoolean(),
    "GetPlayerSubtitles normalizes protocol, marks AI tracks, and filters untrusted hosts");

var subCues = await Call("GetSubtitleCues", new { url = "https://aisubtitle.hdslb.com/bfs/subtitle/manual.json" });
Check(subCues.GetArrayLength() == 2
      && subCues[0].GetProperty("content").GetString() == "第一句字幕"
      && subCues[0].GetProperty("location").GetInt32() == 2
      && subCues[1].GetProperty("content").GetString() == "顶部注释"
      && subCues[1].GetProperty("location").GetInt32() == 8,
    "GetSubtitleCues parses and sorts BCC cues with location");

var callsBeforeBlockedSub = transport.Calls;
var blockedSub = await Call("GetSubtitleCues", new { url = "https://evil.example.com/sub.json" });
Check(blockedSub.GetArrayLength() == 0 && transport.Calls == callsBeforeBlockedSub,
    "GetSubtitleCues rejects untrusted non-bilibili URLs without network call");

transport.CustomHandler = null;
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
    public Func<HttpRequestMessage, HttpResponseMessage>? CustomHandler { get; set; }

    public void ResetCalls() => Calls = 0;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Calls++;
        Path = request.RequestUri!.AbsolutePath;
        if (CustomHandler is not null)
        {
            return CustomHandler(request);
        }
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
