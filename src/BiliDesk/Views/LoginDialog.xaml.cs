using System.Windows;
using BiliDesk.Helpers;
using BiliDesk.Models;
using BiliDesk.ViewModels;

namespace BiliDesk.Views;

public partial class LoginDialog : Window
{
    private readonly LoginDialogViewModel _vm;
    private readonly bool _isDark;

    public UserNavInfo? AuthenticatedUser { get; private set; }

    public LoginDialog(LoginDialogViewModel vm, bool isDark)
    {
        InitializeComponent();
        _vm = vm;
        _isDark = isDark;
        DataContext = vm;

        vm.LoginCompleted += OnLoginCompleted;
        vm.OfficialWebLoginRequested += OnOfficialWebLoginRequested;

        SourceInitialized += (_, _) => WindowBackdropHelper.ApplyWindowChromeEffects(this, isDark, enableMica: true);
        Loaded += async (_, _) => await vm.InitializeAsync();
        Closed += (_, _) =>
        {
            vm.LoginCompleted -= OnLoginCompleted;
            vm.OfficialWebLoginRequested -= OnOfficialWebLoginRequested;
            vm.Dispose();
        };
    }

    private async void OnOfficialWebLoginRequested()
    {
        var webLogin = new OfficialWebLoginWindow(_vm.ExternalAuth, _isDark)
        {
            Owner = this
        };

        if (webLogin.ShowDialog() == true && webLogin.AuthenticatedUser is not null)
        {
            _vm.NotifyWebLoginSucceeded(webLogin.AuthenticatedUser);
        }
        else if (IsVisible)
        {
            await _vm.RefreshQrCodeAsync();
        }
    }

    private void OnLoginCompleted(UserNavInfo nav)
    {
        AuthenticatedUser = nav;
        DialogResult = true;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
