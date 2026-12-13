namespace BiliDesk.Models;

public sealed class BiliSession
{
    public Dictionary<string, string> Cookies { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string? RefreshToken { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public bool HasLoginCookie =>
        Cookies.TryGetValue("SESSDATA", out var sess) && !string.IsNullOrWhiteSpace(sess);

    public string? Csrf =>
        Cookies.TryGetValue("bili_jct", out var jct) ? jct : null;

    public long UserMid =>
        Cookies.TryGetValue("DedeUserID", out var id) && long.TryParse(id, out var mid) ? mid : 0;
}

public sealed class UserNavInfo
{
    public bool IsLogin { get; set; }
    public long Mid { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string FaceUrl { get; set; } = string.Empty;
    public int Level { get; set; }
    public int VipStatus { get; set; }
    public string VipLabel { get; set; } = string.Empty;
    public double Coins { get; set; }
    public string ImgKey { get; set; } = string.Empty;
    public string SubKey { get; set; } = string.Empty;

    public bool IsVip => VipStatus == 1;
}

public sealed class QrGenerateResult
{
    public string Url { get; set; } = string.Empty;
    public string QrCodeKey { get; set; } = string.Empty;
}

public enum QrPollState
{
    WaitingScan,
    ScannedWaitingConfirm,
    Expired,
    Success,
    Error
}

public sealed class QrPollResult
{
    public QrPollState State { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? RefreshToken { get; set; }
}
