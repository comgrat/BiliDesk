using System.Net;
using BiliDesk.Models;
using BiliDesk.Services;

namespace BiliDesk.Linux;

// Same player.js contract as the WPF host. The UI supplies the title,
// resume time and preferences, while URL signing/proxying stays in .NET.
internal sealed class Playback(LocalMediaServer media)
{
    public object Video(PlayUrlInfo? info, int preferred)
    {
        if (info is null || (info.VideoStreams.Count == 0 && string.IsNullOrWhiteSpace(info.FallbackMp4Url)))
            throw new InvalidOperationException("无法获取播放流，可能需要登录、大会员或受地区限制");

        var ids = info.VideoStreams.Select(s => s.Id).Distinct().OrderDescending().ToArray();
        var selected = ids.FirstOrDefault(id => id <= preferred, ids.FirstOrDefault(info.CurrentQuality));
        return new
        {
            currentQuality = selected,
            qualities = Qualities(info.AvailableQualities),
            videoStreams = info.VideoStreams.Where(s => s.Id == selected).Select(Dash).ToArray(),
            fallbackVideoStreams = info.VideoStreams.Where(s => s.Id != selected)
                .OrderByDescending(s => s.Id).Select(Dash).ToArray(),
            audioStreams = info.AudioStreams.OrderByDescending(s => s.Bandwidth).Select(Dash).ToArray(),
            fallbackMp4Url = string.IsNullOrWhiteSpace(info.FallbackMp4Url) ? null : media.BuildProxyUrl(info.FallbackMp4Url)
        };
    }

    private object Dash(DashStreamItem stream)
    {
        var urls = stream.BackupUrls.Prepend(stream.BaseUrl)
            .Where(url => !string.IsNullOrWhiteSpace(url))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(HostPriority)
            .Select(url => media.BuildProxyUrl(url))
            .ToArray();
        return new
        {
            stream.Id,
            stream.CodecId,
            proxyUrl = urls.FirstOrDefault() ?? "",
            backupProxyUrls = urls.Length > 1 ? urls[1..] : Array.Empty<string>(),
            stream.MimeType,
            stream.Codecs,
            stream.InitRange,
            stream.IndexRange
        };
    }

    private static int HostPriority(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host)) return 3;
        var host = uri.Host.ToLowerInvariant();
        if (IPAddress.TryParse(host, out _) || host.Contains("mcdn") || host.Contains("pcdn")
            || host.EndsWith(".szbdyd.com", StringComparison.Ordinal)) return 2;
        return host.StartsWith("upos-", StringComparison.Ordinal) ? 0 : 1;
    }

    public object Live(LivePlayInfo? info, int preferred)
    {
        if (info is null || info.Streams.Count == 0)
            throw new InvalidOperationException("无法获取直播流，主播可能已下播或直播间受限");

        var streams = info.Streams
            .Where(s => string.Equals(s.Protocol, "http_hls", StringComparison.OrdinalIgnoreCase)
                     && string.Equals(s.Format, "fmp4", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(s => string.Equals(s.Codec, "avc", StringComparison.OrdinalIgnoreCase))
            .Select(s => new { codec = s.Codec.ToLowerInvariant(), rawUrl = s.Url })
            .ToArray();
        if (streams.Length == 0) throw new InvalidOperationException("该直播间暂未提供 HLS-fMP4 流，请用浏览器观看");

        // HLS resolves playlist-relative segment URLs in the player itself.
        // Register the CDN hosts before the first segment request.
        foreach (var stream in streams) media.BuildProxyUrl(stream.rawUrl, isLive: true);
        return new
        {
            currentQuality = info.CurrentQuality > 0 ? info.CurrentQuality : preferred,
            qualities = Qualities(info.AvailableQualities),
            liveStreams = streams
        };
    }

    private static object[] Qualities(IEnumerable<QualityOption> options) =>
        options.Select(q => new { id = q.QualityId, q.Label, available = q.IsAvailable }).ToArray();
}
