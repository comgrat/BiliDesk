namespace BiliDesk.Models;

public sealed record ResolvedLink
{
    public string Kind { get; init; } = string.Empty;
    public string? BvidOrAid { get; init; }
    public long? Cid { get; init; }
    public int? Page { get; init; }
    public long? SeasonId { get; init; }
    public long? EpId { get; init; }
    public long? RoomId { get; init; }
    public long? Mid { get; init; }

    public static ResolvedLink Video(string bvidOrAid, long? cid = null, int? page = null) =>
        new() { Kind = "video", BvidOrAid = bvidOrAid, Cid = cid is > 0 ? cid : null, Page = page is > 0 ? page : null };

    public static ResolvedLink Bangumi(long? seasonId = null, long? epId = null) =>
        new() { Kind = "bangumi", SeasonId = seasonId is > 0 ? seasonId : null, EpId = epId is > 0 ? epId : null };

    public static ResolvedLink Live(long roomId) =>
        new() { Kind = "live", RoomId = roomId };

    public static ResolvedLink Space(long mid) =>
        new() { Kind = "space", Mid = mid };
}
