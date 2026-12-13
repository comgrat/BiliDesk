using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using BiliDesk.Models;
using BiliDesk.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QRCoder;

namespace BiliDesk.ViewModels;

public partial class LoginDialogViewModel : ObservableObject, IDisposable
{
    private readonly BiliApiService _api;
    private readonly ExternalAuthService _externalAuth;
    private readonly CredentialStore _store;

    private CancellationTokenSource? _qrPollCts;

    [ObservableProperty] private BitmapImage? _qrCodeImage;
    [ObservableProperty] private string _qrStatus = "正在生成官方二维码...";
    [ObservableProperty] private bool _isQrExpired;
    [ObservableProperty] private bool _showAdvancedOptions;

    [ObservableProperty] private string _manualCookieInput = string.Empty;
    [ObservableProperty] private string _statusNotice = string.Empty;
    [ObservableProperty] private bool _isBusy;

    public ExternalAuthService ExternalAuth => _externalAuth;

    public event Action<UserNavInfo>? LoginCompleted;
    public event Action? OfficialWebLoginRequested;

    public LoginDialogViewModel(
        BiliApiService api,
        ExternalAuthService externalAuth,
        CredentialStore store)
    {
        _api = api;
        _externalAuth = externalAuth;
        _store = store;
        _externalAuth.AuthSucceeded += OnExternalAuthSucceeded;
    }

    public async Task InitializeAsync()
    {
        await RefreshQrCodeAsync();
    }

    [RelayCommand]
    public void OpenOfficialWebLogin() => OfficialWebLoginRequested?.Invoke();

    [RelayCommand]
    public void ToggleAdvancedOptions() => ShowAdvancedOptions = !ShowAdvancedOptions;

    [RelayCommand]
    public void StartExternalBrowserExtensionLogin()
    {
        _externalAuth.BeginExternalBrowserLogin(openLoginPageDirectly: false);
        StatusNotice = $"已唤起系统浏览器（监听 127.0.0.1:{_externalAuth.CallbackPort}），请在页面右上角点击扩展确认授权。";
    }

    [RelayCommand]
    public void OpenExtensionFolder()
    {
        var dir = ExternalAuthService.LocateExtensionDirectory();
        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
        }
    }

    [RelayCommand]
    public async Task RefreshQrCodeAsync()
    {
        _qrPollCts?.Cancel();
        _qrPollCts = new CancellationTokenSource();
        var ct = _qrPollCts.Token;

        IsQrExpired = false;
        QrStatus = "正在生成官方二维码...";

        try
        {
            var qr = await _api.GenerateQrCodeAsync(ct);
            if (qr is null || string.IsNullOrEmpty(qr.Url))
            {
                QrStatus = "二维码获取失败，请点击刷新";
                IsQrExpired = true;
                return;
            }

            QrCodeImage = GenerateQrBitmap(qr.Url);
            QrStatus = "打开手机哔哩哔哩 App 扫一扫";
            _ = PollQrLoopAsync(qr.QrCodeKey, ct);
        }
        catch (Exception ex)
        {
            QrStatus = $"获取失败：{ex.Message}";
            IsQrExpired = true;
        }
    }

    private async Task PollQrLoopAsync(string qrcodeKey, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(1800, ct);
                var result = await _api.PollQrCodeAsync(qrcodeKey, ct);
                QrStatus = result.Message;

                if (result.State == QrPollState.Success)
                {
                    var nav = await _api.GetNavAsync(ct);
                    if (nav.IsLogin)
                    {
                        var session = _api.ExportSession(result.RefreshToken);
                        _store.SaveSession(session);
                        Application.Current?.Dispatcher.Invoke(() => LoginCompleted?.Invoke(nav));
                        return;
                    }
                    QrStatus = "未获取到完整登录态，请重试";
                    IsQrExpired = true;
                    return;
                }

                if (result.State == QrPollState.Expired)
                {
                    IsQrExpired = true;
                    return;
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                // Transient network error — keep polling
            }
        }
    }

    [RelayCommand]
    public async Task ImportManualCookieAsync()
    {
        if (string.IsNullOrWhiteSpace(ManualCookieInput))
        {
            StatusNotice = "请先粘贴包含 SESSDATA 的 Cookie 字符串。";
            return;
        }

        IsBusy = true;
        StatusNotice = "正在校验...";
        try
        {
            var (ok, msg, nav) = await _externalAuth.ImportRawCookieHeaderAsync(ManualCookieInput);
            StatusNotice = msg;
            if (ok && nav is not null)
            {
                LoginCompleted?.Invoke(nav);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void NotifyWebLoginSucceeded(UserNavInfo nav)
    {
        LoginCompleted?.Invoke(nav);
    }

    private void OnExternalAuthSucceeded(UserNavInfo nav)
    {
        Application.Current?.Dispatcher.Invoke(() => LoginCompleted?.Invoke(nav));
    }

    private static BitmapImage GenerateQrBitmap(string content)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.Q);
        var pngQr = new PngByteQRCode(data);
        var bytes = pngQr.GetGraphic(8);

        var bmp = new BitmapImage();
        using var ms = new MemoryStream(bytes);
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    public void Dispose()
    {
        _qrPollCts?.Cancel();
        _qrPollCts?.Dispose();
        _externalAuth.AuthSucceeded -= OnExternalAuthSucceeded;
        _externalAuth.CancelPendingAuth();
    }
}
