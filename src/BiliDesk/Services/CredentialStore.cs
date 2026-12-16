using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BiliDesk.Models;

namespace BiliDesk.Services;

public sealed class CredentialStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _appDataDir;
    private readonly string _sessionPath;
    private readonly string _settingsPath;
    private readonly object _settingsLock = new();

    public CredentialStore()
    {
        _appDataDir = Path.Combine(
            AppContext.GetData("BiliDesk.DataRoot") as string ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BiliDesk");
        Directory.CreateDirectory(_appDataDir);
        _sessionPath = Path.Combine(_appDataDir, "session.dat");
        _settingsPath = Path.Combine(_appDataDir, "settings.json");
    }

    public string AppDataDirectory => _appDataDir;

    public BiliSession? LoadSession()
    {
        try
        {
            if (!File.Exists(_sessionPath)) return null;
            var encrypted = File.ReadAllBytes(_sessionPath);
            var decrypted = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            var json = Encoding.UTF8.GetString(decrypted);
            return JsonSerializer.Deserialize<BiliSession>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public void SaveSession(BiliSession session)
    {
        session.UpdatedAt = DateTimeOffset.UtcNow;
        var json = JsonSerializer.Serialize(session, JsonOptions);
        var plain = Encoding.UTF8.GetBytes(json);
        var encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(_sessionPath, encrypted);
    }

    public void ClearSession()
    {
        try
        {
            if (File.Exists(_sessionPath)) File.Delete(_sessionPath);
        }
        catch
        {
            // Ignore IO errors on cleanup
        }
    }

    public AppSettings LoadSettings()
    {
        lock (_settingsLock)
        {
            try
            {
                if (!File.Exists(_settingsPath)) return new AppSettings();
                var json = File.ReadAllText(_settingsPath, Encoding.UTF8);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                NormalizeSettings(settings);
                return settings;
            }
            catch
            {
                return new AppSettings();
            }
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        lock (_settingsLock)
        {
            NormalizeSettings(settings);
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            var tmpPath = _settingsPath + ".tmp";

            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(_appDataDir);
                    File.WriteAllText(tmpPath, json, Encoding.UTF8);
                    File.Move(tmpPath, _settingsPath, overwrite: true);
                    return;
                }
                catch
                {
                    if (attempt < 2) Thread.Sleep(15);
                }
            }

            try
            {
                File.WriteAllText(_settingsPath, json, Encoding.UTF8);
            }
            catch
            {
                // Ignore unrecoverable IO failures
            }
        }
    }

    private static void NormalizeSettings(AppSettings settings)
    {
        settings.DefaultVolume = double.IsFinite(settings.DefaultVolume)
            ? Math.Round(Math.Clamp(settings.DefaultVolume, 0.0, 1.0), 2)
            : 0.85;
        settings.AutoPlayCountdownSeconds = Math.Clamp(settings.AutoPlayCountdownSeconds, 3, 15);
        settings.DefaultPlaybackRate = double.IsFinite(settings.DefaultPlaybackRate)
            ? Math.Clamp(settings.DefaultPlaybackRate, 0.5, 2.0)
            : 1.0;
        settings.DanmakuOpacity = double.IsFinite(settings.DanmakuOpacity)
            ? Math.Clamp(settings.DanmakuOpacity, 0.2, 1.0)
            : 0.85;
        settings.DanmakuScale = double.IsFinite(settings.DanmakuScale)
            ? Math.Clamp(settings.DanmakuScale, 0.7, 1.4)
            : 1.0;
        settings.DanmakuSpeed = double.IsFinite(settings.DanmakuSpeed)
            ? Math.Round(Math.Clamp(settings.DanmakuSpeed, 0.5, 2.0), 1)
            : 1.0;
        settings.DanmakuAreaRatio = double.IsFinite(settings.DanmakuAreaRatio)
            ? Math.Clamp(settings.DanmakuAreaRatio, 0.2, 1.0)
            : 0.65;
        if (string.IsNullOrWhiteSpace(settings.DanmakuStroke))
        {
            settings.DanmakuStroke = "heavy";
        }
        settings.SubtitleScale = double.IsFinite(settings.SubtitleScale)
            ? Math.Round(Math.Clamp(settings.SubtitleScale, 0.7, 1.6), 1)
            : 1.0;
        settings.SubtitleBgOpacity = double.IsFinite(settings.SubtitleBgOpacity)
            ? Math.Round(Math.Clamp(settings.SubtitleBgOpacity, 0.0, 0.95), 2)
            : 0.62;
    }
}
