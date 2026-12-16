using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using BiliDesk.Models;
using BiliDesk.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliDesk.ViewModels;

public sealed record QualityChoice(int Id, string Label);

public partial class SettingsViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly CredentialStore _store;
    private readonly ThemeService _themeService;
    private readonly Action _onFilterChanged;
    private readonly Action<string?> _onWatchLayoutChanged;
    private readonly Action? _onPlaybackSettingsChanged;
    private readonly Action<string> _notify;
    private bool _isSyncing;

    [ObservableProperty] private AppThemeMode _selectedTheme;
    [ObservableProperty] private QualityChoice _selectedQuality;
    [ObservableProperty] private bool _danmakuEnabled;
    [ObservableProperty] private bool _advancedDanmakuEnabled;
    [ObservableProperty] private double _danmakuOpacity;
    [ObservableProperty] private double _danmakuScale;
    [ObservableProperty] private double _danmakuSpeed;
    [ObservableProperty] private bool _subtitleEnabled;
    [ObservableProperty] private double _subtitleScale;
    [ObservableProperty] private double _subtitleBgOpacity;
    [ObservableProperty] private bool _autoPlayNext;
    [ObservableProperty] private bool _loopSingle;
    [ObservableProperty] private int _autoPlayCountdownSeconds;
    [ObservableProperty] private string _panelPlacementComments = "side";
    [ObservableProperty] private string _panelPlacementDescription = "bottom";
    [ObservableProperty] private string _panelPlacementRelated = "side";
    [ObservableProperty] private string _panelPlacementDanmaku = "side";
    [ObservableProperty] private string _panelPlacementPlaylist = "side";
    [ObservableProperty] private string _newKeyword = string.Empty;
    [ObservableProperty] private string _newAuthor = string.Empty;

    public List<QualityChoice> QualityChoices { get; } =
    [
        new(120, "4K 超清 (需大会员)"),
        new(116, "1080P 60帧 (需大会员)"),
        new(112, "1080P+ 高码率 (需大会员)"),
        new(80, "1080P 高清 (默认推荐)"),
        new(64, "720P 高清"),
        new(32, "480P 清晰")
    ];

    public ObservableCollection<string> BlockedKeywords { get; } = [];
    public ObservableCollection<string> BlockedAuthors { get; } = [];

    public string ExtensionDirectory => ExternalAuthService.LocateExtensionDirectory() ?? "未找到扩展目录";
    public string DataDirectory => _store.AppDataDirectory;

    public SettingsViewModel(
        AppSettings settings,
        CredentialStore store,
        ThemeService themeService,
        Action onFilterChanged,
        Action<string?> onWatchLayoutChanged,
        Action<string> notify,
        Action? onPlaybackSettingsChanged = null)
    {
        _settings = settings;
        _store = store;
        _themeService = themeService;
        _onFilterChanged = onFilterChanged;
        _onWatchLayoutChanged = onWatchLayoutChanged;
        _onPlaybackSettingsChanged = onPlaybackSettingsChanged;
        _notify = notify;

        _selectedTheme = settings.ThemeMode;
        _selectedQuality = QualityChoices.FirstOrDefault(q => q.Id == settings.PreferredQuality) ?? QualityChoices[3];
        _danmakuEnabled = settings.DanmakuEnabled;
        _advancedDanmakuEnabled = settings.AdvancedDanmakuEnabled;
        _danmakuOpacity = settings.DanmakuOpacity;
        _danmakuScale = settings.DanmakuScale;
        _danmakuSpeed = Math.Clamp(settings.DanmakuSpeed, 0.5, 2.0);
        _subtitleEnabled = settings.SubtitleEnabled;
        _subtitleScale = Math.Clamp(settings.SubtitleScale, 0.7, 1.6);
        _subtitleBgOpacity = Math.Clamp(settings.SubtitleBgOpacity, 0.0, 0.95);
        _autoPlayNext = settings.AutoPlayNext;
        _loopSingle = settings.LoopSingle;
        _autoPlayCountdownSeconds = settings.AutoPlayCountdownSeconds;
        _panelPlacementComments = AppSettings.NormalizePlacement(settings.PanelPlacementComments, "side");
        _panelPlacementDescription = AppSettings.NormalizePlacement(settings.PanelPlacementDescription, "bottom");
        _panelPlacementRelated = AppSettings.NormalizePlacement(settings.PanelPlacementRelated, "side");
        _panelPlacementDanmaku = AppSettings.NormalizePlacement(settings.PanelPlacementDanmaku, "side");
        _panelPlacementPlaylist = AppSettings.NormalizePlacement(settings.PanelPlacementPlaylist, "side");

        foreach (var k in settings.BlockedKeywords) BlockedKeywords.Add(k);
        foreach (var a in settings.BlockedAuthors) BlockedAuthors.Add(a);
    }

    partial void OnSelectedThemeChanged(AppThemeMode value)
    {
        _settings.ThemeMode = value;
        _themeService.ApplyTheme(value);
        _store.SaveSettings(_settings);
    }

    partial void OnSelectedQualityChanged(QualityChoice value)
    {
        if (value is null) return;
        _settings.PreferredQuality = value.Id;
        _store.SaveSettings(_settings);
    }

    public void SyncFromSettings()
    {
        _isSyncing = true;
        try
        {
            DanmakuEnabled = _settings.DanmakuEnabled;
            AdvancedDanmakuEnabled = _settings.AdvancedDanmakuEnabled;
            DanmakuOpacity = _settings.DanmakuOpacity;
            DanmakuScale = _settings.DanmakuScale;
            DanmakuSpeed = Math.Clamp(_settings.DanmakuSpeed, 0.5, 2.0);
            SubtitleEnabled = _settings.SubtitleEnabled;
            SubtitleScale = Math.Clamp(_settings.SubtitleScale, 0.7, 1.6);
            SubtitleBgOpacity = Math.Clamp(_settings.SubtitleBgOpacity, 0.0, 0.95);
            AutoPlayNext = _settings.AutoPlayNext;
            LoopSingle = _settings.LoopSingle;
            AutoPlayCountdownSeconds = _settings.AutoPlayCountdownSeconds;
        }
        finally
        {
            _isSyncing = false;
        }
    }

    partial void OnDanmakuEnabledChanged(bool value)
    {
        if (_isSyncing) return;
        _settings.DanmakuEnabled = value;
        _store.SaveSettings(_settings);
        _onPlaybackSettingsChanged?.Invoke();
    }

    partial void OnAdvancedDanmakuEnabledChanged(bool value)
    {
        if (_isSyncing) return;
        _settings.AdvancedDanmakuEnabled = value;
        _store.SaveSettings(_settings);
        _onPlaybackSettingsChanged?.Invoke();
    }

    partial void OnSubtitleEnabledChanged(bool value)
    {
        if (_isSyncing) return;
        _settings.SubtitleEnabled = value;
        _store.SaveSettings(_settings);
        _onPlaybackSettingsChanged?.Invoke();
    }

    partial void OnSubtitleScaleChanged(double value)
    {
        if (_isSyncing) return;
        _settings.SubtitleScale = Math.Round(Math.Clamp(value, 0.7, 1.6), 1);
        _store.SaveSettings(_settings);
        _onPlaybackSettingsChanged?.Invoke();
    }

    partial void OnSubtitleBgOpacityChanged(double value)
    {
        if (_isSyncing) return;
        _settings.SubtitleBgOpacity = Math.Round(Math.Clamp(value, 0.0, 0.95), 2);
        _store.SaveSettings(_settings);
        _onPlaybackSettingsChanged?.Invoke();
    }

    partial void OnDanmakuOpacityChanged(double value)
    {
        if (_isSyncing) return;
        _settings.DanmakuOpacity = value;
        _store.SaveSettings(_settings);
        _onPlaybackSettingsChanged?.Invoke();
    }

    partial void OnDanmakuScaleChanged(double value)
    {
        if (_isSyncing) return;
        _settings.DanmakuScale = value;
        _store.SaveSettings(_settings);
        _onPlaybackSettingsChanged?.Invoke();
    }

    partial void OnDanmakuSpeedChanged(double value)
    {
        if (_isSyncing) return;
        _settings.DanmakuSpeed = Math.Round(Math.Clamp(value, 0.5, 2.0), 1);
        _store.SaveSettings(_settings);
        _onPlaybackSettingsChanged?.Invoke();
    }

    partial void OnAutoPlayCountdownSecondsChanged(int value)
    {
        if (_isSyncing) return;
        _settings.AutoPlayCountdownSeconds = Math.Clamp(value, 3, 15);
        _store.SaveSettings(_settings);
        _onPlaybackSettingsChanged?.Invoke();
    }

    partial void OnAutoPlayNextChanged(bool value)
    {
        if (_isSyncing) return;
        _settings.AutoPlayNext = value;
        _store.SaveSettings(_settings);
        _onPlaybackSettingsChanged?.Invoke();
    }

    partial void OnLoopSingleChanged(bool value)
    {
        if (_isSyncing) return;
        _settings.LoopSingle = value;
        _store.SaveSettings(_settings);
        _onPlaybackSettingsChanged?.Invoke();
    }

    partial void OnPanelPlacementCommentsChanged(string value)
    {
        _settings.PanelPlacementComments = AppSettings.NormalizePlacement(value, "side");
        _store.SaveSettings(_settings);
        _onWatchLayoutChanged(null);
    }

    partial void OnPanelPlacementDescriptionChanged(string value)
    {
        _settings.PanelPlacementDescription = AppSettings.NormalizePlacement(value, "bottom");
        _store.SaveSettings(_settings);
        _onWatchLayoutChanged(null);
    }

    partial void OnPanelPlacementRelatedChanged(string value)
    {
        _settings.PanelPlacementRelated = AppSettings.NormalizePlacement(value, "side");
        _store.SaveSettings(_settings);
        _onWatchLayoutChanged(null);
    }

    partial void OnPanelPlacementDanmakuChanged(string value)
    {
        _settings.PanelPlacementDanmaku = AppSettings.NormalizePlacement(value, "side");
        _store.SaveSettings(_settings);
        _onWatchLayoutChanged(null);
    }

    partial void OnPanelPlacementPlaylistChanged(string value)
    {
        _settings.PanelPlacementPlaylist = AppSettings.NormalizePlacement(value, "side");
        _store.SaveSettings(_settings);
        _onWatchLayoutChanged(null);
    }

    [RelayCommand]
    public void ApplyWatchLayoutPreset(string preset)
    {
        if (string.Equals(preset, "youtube", StringComparison.OrdinalIgnoreCase))
        {
            PanelPlacementComments = "bottom";
            PanelPlacementDescription = "bottom";
            PanelPlacementRelated = "side";
            PanelPlacementDanmaku = "side";
            PanelPlacementPlaylist = "side";
            _onWatchLayoutChanged(PlayerViewModel.ModuleRelated);
            _notify("已切换为「底栏长评（YouTube 风）」布局");
        }
        else
        {
            PanelPlacementComments = "side";
            PanelPlacementDescription = "bottom";
            PanelPlacementRelated = "side";
            PanelPlacementDanmaku = "side";
            PanelPlacementPlaylist = "side";
            _onWatchLayoutChanged(PlayerViewModel.ModuleComments);
            _notify("已切换为「侧栏刷评（推荐）」布局");
        }
    }

    [RelayCommand]
    public void AddBlockedKeyword()
    {
        var kw = NewKeyword.Trim();
        if (string.IsNullOrEmpty(kw) || BlockedKeywords.Contains(kw, StringComparer.OrdinalIgnoreCase)) return;
        BlockedKeywords.Add(kw);
        _settings.BlockedKeywords.Add(kw);
        _store.SaveSettings(_settings);
        NewKeyword = string.Empty;
        _onFilterChanged();
        _notify($"已屏蔽关键词「{kw}」");
    }

    [RelayCommand]
    public void RemoveBlockedKeyword(string? kw)
    {
        if (string.IsNullOrEmpty(kw)) return;
        BlockedKeywords.Remove(kw);
        _settings.BlockedKeywords.Remove(kw);
        _store.SaveSettings(_settings);
        _onFilterChanged();
    }

    [RelayCommand]
    public void AddBlockedAuthor()
    {
        var author = NewAuthor.Trim();
        if (string.IsNullOrEmpty(author) || BlockedAuthors.Contains(author, StringComparer.OrdinalIgnoreCase)) return;
        BlockedAuthors.Add(author);
        _settings.BlockedAuthors.Add(author);
        _store.SaveSettings(_settings);
        NewAuthor = string.Empty;
        _onFilterChanged();
        _notify($"已屏蔽 UP 主「{author}」");
    }

    public void BlockAuthorFromCard(string author)
    {
        author = author.Trim();
        if (string.IsNullOrEmpty(author) || BlockedAuthors.Contains(author, StringComparer.OrdinalIgnoreCase)) return;
        BlockedAuthors.Add(author);
        _settings.BlockedAuthors.Add(author);
        _store.SaveSettings(_settings);
        _onFilterChanged();
        _notify($"已屏蔽 UP 主「{author}」");
    }

    [RelayCommand]
    public void RemoveBlockedAuthor(string? author)
    {
        if (string.IsNullOrEmpty(author)) return;
        BlockedAuthors.Remove(author);
        _settings.BlockedAuthors.Remove(author);
        _store.SaveSettings(_settings);
        _onFilterChanged();
    }

    [RelayCommand]
    public void OpenExtensionDirectory()
    {
        var dir = ExternalAuthService.LocateExtensionDirectory();
        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
        }
    }

    [RelayCommand]
    public void OpenDataDirectory()
    {
        if (Directory.Exists(_store.AppDataDirectory))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", _store.AppDataDirectory) { UseShellExecute = true });
        }
    }
}
