using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BiliDesk.Models;

public sealed class BangumiCard
{
    public long SeasonId { get; set; }
    public long MediaId { get; set; }
    public long EpisodeId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public string Badge { get; set; } = string.Empty;
    public string IndexShow { get; set; } = string.Empty;
    public string ProgressText { get; set; } = string.Empty;
    public string ScoreText { get; set; } = string.Empty;
    public string OrderText { get; set; } = string.Empty;
    public string SeasonTypeName { get; set; } = string.Empty;
    public string PubTimeText { get; set; } = string.Empty;
    public bool IsPublished { get; set; } = true;
    public int FollowStatus { get; set; }

    public string SecondaryLine
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(ProgressText)) return ProgressText;
            if (!string.IsNullOrWhiteSpace(PubTimeText))
                return IsPublished ? $"{PubTimeText} 已更新" : $"{PubTimeText} 更新";
            if (!string.IsNullOrWhiteSpace(OrderText)) return OrderText;
            if (!string.IsNullOrWhiteSpace(Subtitle)) return Subtitle;
            return SeasonTypeName;
        }
    }

    public bool HasProgress => !string.IsNullOrWhiteSpace(ProgressText);
}

public sealed partial class BangumiTimelineDay : ObservableObject
{
    public string DateText { get; set; } = string.Empty;
    public int DayOfWeek { get; set; }
    public bool IsToday { get; set; }
    [ObservableProperty] private bool _isSelected;
    public string DayLabel => IsToday ? $"今天 ({DateText})" : $"{GetChineseWeekday(DayOfWeek)} ({DateText})";
    public ObservableCollection<BangumiCard> Episodes { get; } = [];

    private static string GetChineseWeekday(int d) => d switch
    {
        1 => "周一",
        2 => "周二",
        3 => "周三",
        4 => "周四",
        5 => "周五",
        6 => "周六",
        7 => "周日",
        _ => "每日"
    };
}

public sealed class BangumiEpisodeItem
{
    public long EpId { get; set; }
    public long Aid { get; set; }
    public string Bvid { get; set; } = string.Empty;
    public long Cid { get; set; }
    public string Title { get; set; } = string.Empty;
    public string LongTitle { get; set; } = string.Empty;
    public string Badge { get; set; } = string.Empty;
    public int DurationSeconds { get; set; }
    public string CoverUrl { get; set; } = string.Empty;

    public string DisplayTitle
    {
        get
        {
            var epPrefix = int.TryParse(Title, out _) ? $"第 {Title} 话" : Title;
            return string.IsNullOrWhiteSpace(LongTitle) ? epPrefix : $"{epPrefix} · {LongTitle}";
        }
    }
}

public sealed class BangumiSeasonDetail
{
    public long SeasonId { get; set; }
    public long MediaId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Evaluate { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public string SeasonTypeName { get; set; } = "番剧";
    public string RatingScore { get; set; } = string.Empty;
    public string FollowText { get; set; } = string.Empty;
    public long ViewCount { get; set; }
    public long DanmakuCount { get; set; }
    public long FavoriteCount { get; set; }
    public long CoinCount { get; set; }
    public long LikeCount { get; set; }
    public long ReplyCount { get; set; }
    public long ShareCount { get; set; }
    public bool IsFollowed { get; set; }
    public int FollowStatus { get; set; }
    public long LastWatchedEpId { get; set; }
    public int LastWatchedSeconds { get; set; }
    public List<BangumiEpisodeItem> Episodes { get; set; } = [];
}

public sealed class BangumiPageResult
{
    public List<BangumiCard> Items { get; set; } = [];
    public bool HasMore { get; set; }
    public int Total { get; set; }
}
