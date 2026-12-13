using System.Diagnostics;
using System.IO;
using System.Net.Http;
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
    private readonly ExternalAuthService _externalAuth;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _qrPollCts;
    private long _qrAttempt;
    private bool _waitingForExtension;
    private bool _closed;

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

    public LoginDialogViewModel(ExternalAuthService externalAuth)
    {
        _externalAuth = externalAuth;
        _externalAuth.AuthSucceeded += OnExternalAuthSucceeded;
    }

    public async Task InitializeAsync()
    {
        await RefreshQrCodeAsync();
    }

    [RelayCommand]
    public void OpenOfficialWebLogin()
    {
        if (_closed || IsBusy) return;
        PauseQr();
        OfficialWebLoginRequested?.Invoke();
    }

    [RelayCommand]
    public void ToggleAdvancedOptions() => ShowAdvancedOptions = !ShowAdvancedOptions;

    [RelayCommand]
    public void StartExternalBrowserExtensionLogin()
    {
        if (_closed || IsBusy) return;
        PauseQr();
        _waitingForExtension = true;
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

    private void CancelQr()
    {
        if (_qrPollCts is not { } active) return;
        _qrPollCts = null;
        _externalAuth.CancelAttempt(_qrAttempt);
        active.Cancel();
    }

    private void PauseQr()
    {
        CancelQr();
        _waitingForExtension = false;
        _externalAuth.CancelPendingAuth();
        QrCodeImage = null;
        IsQrExpired = true;
        QrStatus = "扫码登录已暂停，点击刷新重新扫码";
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    public async Task RefreshQrCodeAsync()
    {
        if (_closed || IsBusy) return;
        CancelQr();
        _waitingForExtension = false;
        var attempt = _qrAttempt = _externalAuth.BeginQrAttempt();
        using var polling = new CancellationTokenSource();
        _qrPollCts = polling;
        var ct = polling.Token;
        // Generation, polling and navigation verification all use this attempt's
        // private cookie jar. A late Set-Cookie cannot mutate the active user.
        using var scanner = new BiliApiService();

        QrCodeImage = null;
        IsQrExpired = false;
        StatusNotice = string.Empty;
        QrStatus = "正在生成官方二维码...";

        try
        {
            var qr = await scanner.GenerateQrCodeAsync(ct);
            if (ct.IsCancellationRequested) return;
            if (qr is null || string.IsNullOrEmpty(qr.Url) || string.IsNullOrEmpty(qr.QrCodeKey))
            {
                QrStatus = "二维码获取失败，请点击刷新";
                IsQrExpired = true;
                return;
            }

            QrCodeImage = GenerateQrBitmap(qr.Url);
            QrStatus = "打开手机哔哩哔哩 App 扫一扫";
            await PollQrLoopAsync(scanner, qr.QrCodeKey, attempt, ct);
        }
        catch (Exception ex)
        {
            if (ct.IsCancellationRequested) return;
            QrStatus = $"扫码登录失败：{ex.Message}";
            IsQrExpired = true;
        }
        finally
        {
            if (_qrPollCts == polling)
            {
                _qrPollCts = null;
                _externalAuth.CancelAttempt(attempt);
            }
        }
    }

    private async Task PollQrLoopAsync(BiliApiService scanner, string qrcodeKey, long attempt, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(1800, ct);
            QrPollResult result;
            try
            {
                result = await scanner.PollQrCodeAsync(qrcodeKey, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException)
            {
                QrStatus = "网络异常，正在重试…";
                continue;
            }
            if (ct.IsCancellationRequested) return;
            QrStatus = result.Message;
            if (result.State == QrPollState.Success)
            {
                var nav = await scanner.GetNavAsync(ct);
                if (ct.IsCancellationRequested) return;
                if (nav.IsLogin && _externalAuth.TryCommitQrSession(attempt, scanner.ExportSession(result.RefreshToken)))
                    LoginCompleted?.Invoke(nav);
                else
                {
                    QrStatus = "未获取到完整登录态，请重试";
                    IsQrExpired = true;
                }
                return;
            }
            if (result.State is QrPollState.Expired or QrPollState.Error)
            {
                IsQrExpired = true;
                return;
            }
        }
    }

    [RelayCommand]
    public async Task ImportManualCookieAsync()
    {
        if (_closed || IsBusy) return;
        if (string.IsNullOrWhiteSpace(ManualCookieInput))
        {
            StatusNotice = "请先粘贴包含 SESSDATA 的 Cookie 字符串。";
            return;
        }

        PauseQr();
        IsBusy = true;
        StatusNotice = "正在校验...";
        try
        {
            var (ok, msg, nav) = await _externalAuth.ImportRawCookieHeaderAsync(ManualCookieInput, _lifetime.Token);
            if (_closed) return;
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
        if (!_closed) LoginCompleted?.Invoke(nav);
    }

    private void OnExternalAuthSucceeded(UserNavInfo nav)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            if (!_closed && _waitingForExtension) LoginCompleted?.Invoke(nav);
        });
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
        if (_closed) return;
        _closed = true;
        CancelQr();
        _lifetime.Cancel();
        _lifetime.Dispose();
        _externalAuth.AuthSucceeded -= OnExternalAuthSucceeded;
        _externalAuth.CancelPendingAuth();
    }
}
