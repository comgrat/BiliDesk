using System.Windows;
using BiliDesk.Services;
using BiliDesk.ViewModels;
using BiliDesk.Views;

namespace BiliDesk;

public partial class App : Application
{
    private BiliApiService? _api;
    private LocalMediaServer? _mediaServer;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var store = new CredentialStore();
        var settings = store.LoadSettings();
        var themeService = new ThemeService();
        themeService.ApplyTheme(settings.ThemeMode);

        _api = new BiliApiService();
        _mediaServer = new LocalMediaServer();
        _mediaServer.Start();

        var externalAuth = new ExternalAuthService(_api, store, _mediaServer);
        var mainVm = new MainViewModel(_api, store, _mediaServer, externalAuth, themeService, settings);

        var window = new MainWindow(mainVm);
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _mediaServer?.Dispose();
        _api?.Dispose();
        base.OnExit(e);
    }
}
