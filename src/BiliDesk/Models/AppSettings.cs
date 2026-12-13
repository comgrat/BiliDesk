namespace BiliDesk.Models;

public enum AppThemeMode
{
    Dark,
    Light,
    System
}

public sealed class AppSettings
{
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.Dark;
    public int PreferredQuality { get; set; } = 80; // 80=1080P, 112=1080P+, 116=1080P60, 120=4K
    public bool DanmakuEnabled { get; set; } = true;
    public double DanmakuOpacity { get; set; } = 0.85;
    public double DanmakuScale { get; set; } = 1.0;
    public double DanmakuAreaRatio { get; set; } = 0.65;
    public string DanmakuStroke { get; set; } = "heavy";
    public double DefaultVolume { get; set; } = 0.85;
    public double DefaultPlaybackRate { get; set; } = 1.0;
    public bool CompactFeedMode { get; set; } = false;
    public bool SidebarCollapsed { get; set; } = false;
    public List<string> BlockedKeywords { get; set; } = [];
    public List<string> BlockedAuthors { get; set; } = [];
}
