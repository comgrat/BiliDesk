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
    private readonly Action<string> _notify;

    [ObservableProperty] private AppThemeMode _selectedTheme;
    [ObservableProperty] private QualityChoice _selectedQuality;
    [ObservableProperty] private bool _danmakuEnabled;
    [ObservableProperty] private double _danmakuOpacity;
    [ObservableProperty] private double _danmakuScale;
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
        Action<string> notify)
    {
        _settings = settings;
        _store = store;
        _themeService = themeService;
        _onFilterChanged = onFilterChanged;
        _notify = notify;

        _selectedTheme = settings.ThemeMode;
        _selectedQuality = QualityChoices.FirstOrDefault(q => q.Id == settings.PreferredQuality) ?? QualityChoices[3];
        _danmakuEnabled = settings.DanmakuEnabled;
        _danmakuOpacity = settings.DanmakuOpacity;
        _danmakuScale = settings.DanmakuScale;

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

    partial void OnDanmakuEnabledChanged(bool value)
    {
        _settings.DanmakuEnabled = value;
        _store.SaveSettings(_settings);
    }

    partial void OnDanmakuOpacityChanged(double value)
    {
        _settings.DanmakuOpacity = value;
        _store.SaveSettings(_settings);
    }

    partial void OnDanmakuScaleChanged(double value)
    {
        _settings.DanmakuScale = value;
        _store.SaveSettings(_settings);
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
