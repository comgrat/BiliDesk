using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BiliDesk.Models;

public sealed class VideoCard
{
    public long Aid { get; set; }
    public string Bvid { get; set; } = string.Empty;
    public long Cid { get; set; }
    public string Title { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    public long AuthorMid { get; set; }
    public string AuthorFace { get; set; } = string.Empty;
    public long ViewCount { get; set; }
    public long DanmakuCount { get; set; }
    public int DurationSeconds { get; set; }
    public long PubDate { get; set; }
    public string Badge { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;

    public string DurationText => FormatDuration(DurationSeconds);
    public string ViewCountText => FormatCount(ViewCount);
    public string DanmakuCountText => FormatCount(DanmakuCount);
    public string PubDateText => FormatTimestamp(PubDate);

    public static string FormatDuration(int totalSeconds)
    {
        if (totalSeconds <= 0) return "00:00";
        var ts = TimeSpan.FromSeconds(totalSeconds);
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes:D2}:{ts.Seconds:D2}";
    }

    public static string FormatCount(long count)
    {
        if (count < 0) return "0";
        if (count >= 100_000_000) return $"{count / 100_000_000.0:0.#}亿";
        if (count >= 10_000) return $"{count / 10_000.0:0.#}万";
        return count.ToString();
    }

    public static string FormatTimestamp(long unixSeconds)
    {
        if (unixSeconds <= 0) return string.Empty;
        var dt = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToLocalTime();
        var diff = DateTimeOffset.Now - dt;
        if (diff.TotalMinutes < 1) return "刚刚";
        if (diff.TotalHours < 1) return $"{(int)diff.TotalMinutes}分钟前";
        if (diff.TotalHours < 24) return $"{(int)diff.TotalHours}小时前";
        if (diff.TotalDays < 7) return $"{(int)diff.TotalDays}天前";
        return dt.Year == DateTimeOffset.Now.Year
            ? dt.ToString("MM-dd")
            : dt.ToString("yyyy-MM-dd");
    }
}

public sealed class VideoDetail
{
    public long Aid { get; set; }
    public string Bvid { get; set; } = string.Empty;
    public long Cid { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public string TypeName { get; set; } = string.Empty;
    public long PubDate { get; set; }
    public int DurationSeconds { get; set; }

    public long OwnerMid { get; set; }
    public string OwnerName { get; set; } = string.Empty;
    public string OwnerFace { get; set; } = string.Empty;

    public long ViewCount { get; set; }
    public long DanmakuCount { get; set; }
    public long ReplyCount { get; set; }
    public long FavoriteCount { get; set; }
    public long CoinCount { get; set; }
    public long LikeCount { get; set; }
    public long ShareCount { get; set; }

    public bool IsBangumi { get; set; }
    public long SeasonId { get; set; }
    public string RatingScore { get; set; } = string.Empty;

    public int DimensionWidth { get; set; }
    public int DimensionHeight { get; set; }
    public double AspectRatio => DimensionWidth > 0 && DimensionHeight > 0
        ? (double)DimensionWidth / DimensionHeight
        : 16.0 / 9.0;

    public List<VideoPageItem> Pages { get; set; } = [];
    public VideoCollectionInfo? Collection { get; set; }
}

public sealed class VideoCollectionInfo
{
    public long SeasonId { get; set; }
    public string Title { get; set; } = string.Empty;
    public int TotalCount { get; set; }
    public List<VideoCollectionSection> Sections { get; set; } = [];
}

public sealed class VideoCollectionSection
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public List<VideoCollectionEpisode> Episodes { get; set; } = [];
}

public sealed partial class VideoCollectionEpisode : ObservableObject
{
    public long Id { get; set; }
    public long Aid { get; set; }
    public long Cid { get; set; }
    public string Bvid { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public int DurationSeconds { get; set; }
    public string SectionTitle { get; set; } = string.Empty;
    public int Index { get; set; }

    [ObservableProperty] private bool _isCurrent;

    public string DurationText => VideoCard.FormatDuration(DurationSeconds);
    public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? $"第 {Index} 集" : Title;
    public string NumberPrefix => Index > 0 ? $"{Index:D2}" : string.Empty;
}

public sealed partial class VideoPageItem : ObservableObject
{
    public long Cid { get; set; }
    public int Page { get; set; }
    public string PartTitle { get; set; } = string.Empty;
    public int DurationSeconds { get; set; }
    public int DimensionWidth { get; set; }
    public int DimensionHeight { get; set; }

    // Optional Bangumi (PGC) episode fields
    public long EpId { get; set; }
    public long Aid { get; set; }
    public string Bvid { get; set; } = string.Empty;
    public string Badge { get; set; } = string.Empty;
    public string CustomDisplayTitle { get; set; } = string.Empty;

    [ObservableProperty] private bool _isCurrent;

    public string DurationText => VideoCard.FormatDuration(DurationSeconds);
    public double AspectRatio => DimensionWidth > 0 && DimensionHeight > 0
        ? (double)DimensionWidth / DimensionHeight
        : 0;
    public string DisplayTitle => !string.IsNullOrWhiteSpace(CustomDisplayTitle)
        ? CustomDisplayTitle
        : (string.IsNullOrWhiteSpace(PartTitle) ? $"P{Page}" : $"P{Page} · {PartTitle}");
}

public sealed class PlayUrlInfo
{
    public int CurrentQuality { get; set; }
    public List<QualityOption> AvailableQualities { get; set; } = [];
    public List<DashStreamItem> VideoStreams { get; set; } = [];
    public List<DashStreamItem> AudioStreams { get; set; } = [];
    public string? FallbackMp4Url { get; set; }
}

public sealed class QualityOption
{
    public int QualityId { get; set; }
    public string Label { get; set; } = string.Empty;
    public bool IsAvailable { get; set; }
}

public sealed class DashStreamItem
{
    public int Id { get; set; }
    public int CodecId { get; set; }
    public string BaseUrl { get; set; } = string.Empty;
    public List<string> BackupUrls { get; set; } = [];
    public string MimeType { get; set; } = string.Empty;
    public string Codecs { get; set; } = string.Empty;
    public long Bandwidth { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public string FrameRate { get; set; } = string.Empty;
    public string? InitRange { get; set; }
    public string? IndexRange { get; set; }
}

public sealed class DanmakuItem
{
    public long Id { get; set; }
    public double TimeSeconds { get; set; }
    public int Mode { get; set; } = 1; // 1..3 scroll, 4 bottom, 5 top, 6 reverse, 7 advanced, 8 code, 9 BAS
    public int FontSize { get; set; } = 25;
    public uint Color { get; set; } = 0xFFFFFF;
    public string Content { get; set; } = string.Empty;
    public long SendTime { get; set; }
    public int Pool { get; set; } // 0 normal, 1 subtitle, 2 special/advanced
    public int Weight { get; set; }

    public string TimeText => VideoCard.FormatDuration((int)Math.Max(0, TimeSeconds));
    public string HexColor => $"#{Color & 0xFFFFFF:X6}";
    public string DisplayContent => FormatDisplayContent(Mode, Content);

    public static string FormatDisplayContent(int mode, string? content)
    {
        if (string.IsNullOrWhiteSpace(content)) return string.Empty;
        if (mode == 7)
        {
            var extracted = TryExtractMode7Text(content);
            return string.IsNullOrWhiteSpace(extracted) ? "[高级弹幕]" : $"[高级] {extracted}";
        }
        if (mode == 9)
        {
            var extracted = TryExtractBasText(content);
            return string.IsNullOrWhiteSpace(extracted) ? "[BAS 高级弹幕]" : $"[BAS] {extracted}";
        }
        if (mode == 8) return "[代码弹幕]";
        return content;
    }

    private static string? TryExtractMode7Text(string raw)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array
                && doc.RootElement.GetArrayLength() > 4)
            {
                var el = doc.RootElement[4];
                if (el.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    return (el.GetString() ?? string.Empty)
                        .Replace("/n", " ")
                        .Replace("\r", " ")
                        .Replace("\n", " ")
                        .Trim();
                }
            }
        }
        catch
        {
            // Ignore malformed Mode 7 payload
        }
        return null;
    }

    private static string? TryExtractBasText(string raw)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            raw,
            @"\b(?:content|text)\s*=\s*""((?:\\.|[^""\\])*)""",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (!match.Success) return null;
        return match.Groups[1].Value
            .Replace("\\n", " ")
            .Replace("\\\"", "\"")
            .Replace("\\\\", "\\")
            .Trim();
    }
}

public sealed class SubtitleTrack
{
    public long Id { get; set; }
    public string Lan { get; set; } = string.Empty;
    public string LanDoc { get; set; } = string.Empty;
    public string SubtitleUrl { get; set; } = string.Empty;
    public bool IsAi { get; set; }
}

public sealed class SubtitleCue
{
    public double From { get; set; }
    public double To { get; set; }
    public int Location { get; set; } = 2;
    public string Content { get; set; } = string.Empty;
}

public sealed partial class CommentItem : ObservableObject
{
    public long Rpid { get; set; }
    public long RootRpid { get; set; }
    public long ParentRpid { get; set; }
    public long AuthorMid { get; set; }
    public string AuthorName { get; set; } = string.Empty;
    public string AuthorFace { get; set; } = string.Empty;
    public int AuthorLevel { get; set; }
    public string Message { get; set; } = string.Empty;
    public long CreatedAt { get; set; }
    public string Location { get; set; } = string.Empty;

    [ObservableProperty] private long _likeCount;
    [ObservableProperty] private bool _isLiked;
    [ObservableProperty] private int _replyCount;

    public ObservableCollection<CommentItem> PreviewReplies { get; } = [];

    partial void OnLikeCountChanged(long value) => OnPropertyChanged(nameof(LikeCountText));
    partial void OnReplyCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasExpandableReplies));
        OnPropertyChanged(nameof(ExpandRepliesLabel));
    }

    public string CreatedAtText => VideoCard.FormatTimestamp(CreatedAt);
    public string MetaLine => string.IsNullOrWhiteSpace(Location) ? CreatedAtText : $"{CreatedAtText} · {Location}";
    public string LikeCountText => LikeCount > 0 ? VideoCard.FormatCount(LikeCount) : string.Empty;
    public bool HasExpandableReplies => ReplyCount > PreviewReplies.Count || ReplyCount > 3;
    public string ExpandRepliesLabel => $"共 {ReplyCount} 条回复，点击查看全部";
    public long EffectiveRootRpid => RootRpid > 0 ? RootRpid : Rpid;
}

public sealed class FavoriteFolder
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public int MediaCount { get; set; }
    public bool IsSelected { get; set; }
    public string DisplayTitle => $"{Title} ({MediaCount})";
}

public sealed class VideoRelationStatus
{
    public bool IsLiked { get; set; }
    public int CoinsGiven { get; set; }
    public bool IsFavorited { get; set; }
    public bool IsFollowingOwner { get; set; }
}

public sealed class UserSpaceProfile
{
    public long Mid { get; set; }
    public string Name { get; set; } = string.Empty;
    public string FaceUrl { get; set; } = string.Empty;
    public string Sign { get; set; } = string.Empty;
    public int Level { get; set; }
    public string VipLabel { get; set; } = string.Empty;
    public string VerifyTitle { get; set; } = string.Empty;
    public string BannerUrl { get; set; } = string.Empty;
    public long FollowerCount { get; set; }
    public long FollowingCount { get; set; }
    public bool IsFollowing { get; set; }

    public string FollowerText => VideoCard.FormatCount(FollowerCount);
    public string FollowingText => VideoCard.FormatCount(FollowingCount);
}

public sealed class FeedPageResult
{
    public List<VideoCard> Items { get; set; } = [];
    public string? NextOffset { get; set; }
    public long NextMax { get; set; }
    public long NextViewAt { get; set; }
    public bool HasMore { get; set; }
}
