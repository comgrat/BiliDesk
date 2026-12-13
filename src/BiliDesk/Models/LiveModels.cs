namespace BiliDesk.Models;

public sealed class LiveRoomCard
{
    public long RoomId { get; set; }
    public long Uid { get; set; }
    public string Title { get; set; } = string.Empty;
    public string AnchorName { get; set; } = string.Empty;
    public string AnchorFace { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public string AreaName { get; set; } = string.Empty;
    public string ParentAreaName { get; set; } = string.Empty;
    public string WatchedText { get; set; } = string.Empty;
    public long OnlineCount { get; set; }
    public bool IsLive { get; set; } = true;

    public string DisplayViewerText => !string.IsNullOrWhiteSpace(WatchedText)
        ? WatchedText
        : VideoCard.FormatCount(OnlineCount) + " 人气";
}

public sealed class LiveRoomDetail
{
    public long RoomId { get; set; }
    public long ShortId { get; set; }
    public long Uid { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public string AreaName { get; set; } = string.Empty;
    public string ParentAreaName { get; set; } = string.Empty;
    public int LiveStatus { get; set; } // 0=offline, 1=live, 2=round
    public long OnlineCount { get; set; }
    public string LiveTime { get; set; } = string.Empty;

    public string AnchorName { get; set; } = string.Empty;
    public string AnchorFace { get; set; } = string.Empty;
    public long FollowerCount { get; set; }
    public bool IsFollowing { get; set; }

    public bool IsLive => LiveStatus == 1;
    public string StatusText => LiveStatus switch
    {
        1 => "直播中",
        2 => "轮播中",
        _ => "未开播"
    };
    public string AreaBadge => string.IsNullOrEmpty(ParentAreaName)
        ? AreaName
        : $"{ParentAreaName} · {AreaName}";
}

public sealed class LiveStreamCandidate
{
    public string Protocol { get; set; } = string.Empty; // http_hls | http_stream
    public string Format { get; set; } = string.Empty;   // fmp4 | ts | flv
    public string Codec { get; set; } = string.Empty;    // avc | hevc
    public string Url { get; set; } = string.Empty;
}

public sealed class LivePlayInfo
{
    public int CurrentQuality { get; set; }
    public List<QualityOption> AvailableQualities { get; set; } = [];
    public List<LiveStreamCandidate> Streams { get; set; } = [];
}

public sealed class LiveDanmuHostInfo
{
    public string Token { get; set; } = string.Empty;
    public List<(string Host, int WssPort)> Hosts { get; set; } = [];
}

public sealed class LiveChatMessage
{
    public string UserName { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#FFFFFF";
    public string MedalName { get; set; } = string.Empty;
    public int MedalLevel { get; set; }
    public bool IsSuperChat { get; set; }
    public int SuperChatPrice { get; set; }
    public bool IsSystem { get; set; }
    public bool IsSelf { get; set; }

    public bool HasMedal => !string.IsNullOrWhiteSpace(MedalName);
    public string MedalBadge => HasMedal ? $"{MedalName} {MedalLevel}" : string.Empty;
}

public sealed record LiveAreaTab(int ParentAreaId, string Name);
