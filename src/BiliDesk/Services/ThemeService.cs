using System.Windows;
using BiliDesk.Helpers;
using BiliDesk.Models;
using Microsoft.Win32;

namespace BiliDesk.Services;

public sealed class ThemeService
{
    private const string DarkThemeUri = "Styles/ThemeDark.xaml";
    private const string LightThemeUri = "Styles/ThemeLight.xaml";

    public AppThemeMode CurrentMode { get; private set; } = AppThemeMode.Dark;
    public bool IsEffectiveDark { get; private set; } = true;

    public event Action<bool>? ThemeChanged;

    public void ApplyTheme(AppThemeMode mode)
    {
        CurrentMode = mode;
        IsEffectiveDark = mode switch
        {
            AppThemeMode.Dark => true,
            AppThemeMode.Light => false,
            AppThemeMode.System => IsSystemDarkMode(),
            _ => true
        };

        var app = Application.Current;
        if (app is null) return;

        var targetSource = new Uri(IsEffectiveDark ? DarkThemeUri : LightThemeUri, UriKind.Relative);
        var merged = app.Resources.MergedDictionaries;

        var existingTheme = merged.FirstOrDefault(d =>
            d.Source is not null &&
            (d.Source.OriginalString.EndsWith("ThemeDark.xaml", StringComparison.OrdinalIgnoreCase)
             || d.Source.OriginalString.EndsWith("ThemeLight.xaml", StringComparison.OrdinalIgnoreCase)));

        var newDict = new ResourceDictionary { Source = targetSource };
        if (existingTheme is not null)
        {
            var idx = merged.IndexOf(existingTheme);
            merged[idx] = newDict;
        }
        else
        {
            merged.Insert(0, newDict);
        }

        foreach (Window win in app.Windows)
        {
            WindowBackdropHelper.ApplyWindowChromeEffects(win, IsEffectiveDark, enableMica: false);
        }

        ThemeChanged?.Invoke(IsEffectiveDark);
    }

    public static bool IsSystemDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            return val is int i && i == 0;
        }
        catch
        {
            return true;
        }
    }
}
