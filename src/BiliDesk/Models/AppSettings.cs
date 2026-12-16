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
    public bool AdvancedDanmakuEnabled { get; set; } = true;
    public double DanmakuOpacity { get; set; } = 0.85;
    public double DanmakuScale { get; set; } = 1.0;
    public double DanmakuSpeed { get; set; } = 1.0;
    public double DanmakuAreaRatio { get; set; } = 0.65;
    public string DanmakuStroke { get; set; } = "heavy";
    public bool SubtitleEnabled { get; set; } = true;
    public double SubtitleScale { get; set; } = 1.0;
    public double SubtitleBgOpacity { get; set; } = 0.62;
    public double DefaultVolume { get; set; } = 0.85;
    public bool DefaultMuted { get; set; } = false;
    public double DefaultPlaybackRate { get; set; } = 1.0;
    public bool AutoPlayNext { get; set; } = true;
    public bool LoopSingle { get; set; } = false;
    public int AutoPlayCountdownSeconds { get; set; } = 5;
    public bool CompactFeedMode { get; set; } = false;
    public bool SidebarCollapsed { get; set; } = false;
    public string PanelPlacementComments { get; set; } = "side";
    public string PanelPlacementDescription { get; set; } = "bottom";
    public string PanelPlacementRelated { get; set; } = "side";
    public string PanelPlacementDanmaku { get; set; } = "side";
    public string PanelPlacementPlaylist { get; set; } = "side";
    public List<string> BlockedKeywords { get; set; } = [];
    public List<string> BlockedAuthors { get; set; } = [];

    public static string NormalizePlacement(string? value, string fallback)
        => string.Equals(value, "bottom", StringComparison.OrdinalIgnoreCase)
            ? "bottom"
            : string.Equals(value, "side", StringComparison.OrdinalIgnoreCase)
                ? "side"
                : fallback;
}
