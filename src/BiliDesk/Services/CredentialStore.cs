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
        try
        {
            if (!File.Exists(_settingsPath)) return new AppSettings();
            var json = File.ReadAllText(_settingsPath, Encoding.UTF8);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        try
        {
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(_settingsPath, json, Encoding.UTF8);
        }
        catch
        {
            // Ignore transient IO failures
        }
    }
}
