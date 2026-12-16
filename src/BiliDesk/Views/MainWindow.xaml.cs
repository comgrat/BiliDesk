using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shell;
using System.Windows.Threading;
using BiliDesk.Helpers;
using BiliDesk.ViewModels;

namespace BiliDesk.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly WindowChrome? _savedWindowChrome;
    private WindowState _preFullscreenState = WindowState.Normal;
    private Rect _preFullscreenBounds = new(120, 80, 1360, 860);

    private Rect _preMiniBounds = new(120, 80, 1360, 860);
    private WindowState _preMiniState = WindowState.Normal;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        _savedWindowChrome = WindowChrome.GetWindowChrome(this);
        DataContext = vm;

        vm.LoginDialogRequested += OnLoginDialogRequested;
        vm.PlayerToastRequested += message => ActiveHost.SendMessageIfReady(new { type = "showOsd", message });
        vm.FullscreenChanged += OnFullscreenChanged;
        vm.MiniPlayerChanged += OnMiniPlayerChanged;
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.ShowNowPlayingBar)) UpdatePlayerLayout();
        };

        SourceInitialized += (_, _) =>
            WindowBackdropHelper.ApplyWindowChromeEffects(this, vm.ThemeService.IsEffectiveDark, enableMica: false);
        StateChanged += OnWindowStateChanged;
        Loaded += async (_, _) => await _vm.InitializeAsync();
        Closed += (_, _) => _vm.LivePlayerVm.Dispose();
        PreviewKeyUp += Window_PreviewKeyUp;
        PreviewMouseDown += Window_PreviewMouseDown;
        Deactivated += (_, _) => CancelPlayerKeys();
        PreviewGotKeyboardFocus += (_, e) =>
        {
            if (IsEditing(e.NewFocus)) CancelPlayerKeys();
        };
        DataObject.AddPastingHandler(SearchBox, SearchBox_Pasting);
    }

    private bool _compact;

    private void UpdatePlayerLayout()
    {
        bool compact = _vm.ShowNowPlayingBar || _vm.IsMiniPlayer;
        if (compact == _compact) return;
        _compact = compact;
        PlayerViewControl.SetMiniMode(compact);
        LivePlayerViewControl.SetMiniMode(compact);
        Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            UpdateLayout();
            PlayerViewControl.RefreshHostBounds();
            LivePlayerViewControl.RefreshHostBounds();
        });
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (_vm.IsFullscreen || _vm.IsMiniPlayer)
        {
            RootFrame.Margin = new Thickness(0);
            return;
        }

        if (WindowState == WindowState.Maximized)
        {
            RootFrame.Margin = new Thickness(7);
            MaxRestoreIcon.Data = (System.Windows.Media.Geometry)FindResource("GeoWinRestore");
        }
        else
        {
            RootFrame.Margin = new Thickness(0);
            MaxRestoreIcon.Data = (System.Windows.Media.Geometry)FindResource("GeoWinMaximize");
        }
    }

    private void OnFullscreenChanged(bool fullscreen)
    {
        if (fullscreen)
        {
            _preFullscreenState = WindowState;
            _preFullscreenBounds = WindowState == WindowState.Maximized
                ? RestoreBounds
                : new Rect(Left, Top, Width, Height);

            var (physRect, dipRect) = WindowBackdropHelper.GetCurrentMonitorBounds(this);

            // Detach WindowChrome so Windows DWM treats this as a true borderless fullscreen window
            // covering the taskbar cleanly with exact pixel bounds and zero bottom overflow.
            WindowChrome.SetWindowChrome(this, null);
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            RootFrame.Margin = new Thickness(0);

            Left = dipRect.Left;
            Top = dipRect.Top;
            Width = dipRect.Width;
            Height = dipRect.Height;
            WindowBackdropHelper.ApplyExactFullscreenBounds(this, physRect);

            PlayerViewControl.SetFullscreenMode(true);
            LivePlayerViewControl.SetFullscreenMode(true);
            Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
            {
                UpdateLayout();
                PlayerViewControl.RefreshHostBounds();
                LivePlayerViewControl.RefreshHostBounds();
            });
        }
        else
        {
            PlayerViewControl.SetFullscreenMode(false);
            LivePlayerViewControl.SetFullscreenMode(false);

            ResizeMode = ResizeMode.CanResize;
            WindowStyle = WindowStyle.SingleBorderWindow;
            if (_savedWindowChrome is not null)
            {
                _savedWindowChrome.CaptionHeight = 52;
                _savedWindowChrome.ResizeBorderThickness = new Thickness(6);
                WindowChrome.SetWindowChrome(this, _savedWindowChrome);
            }

            Left = _preFullscreenBounds.Left;
            Top = _preFullscreenBounds.Top;
            Width = Math.Max(MinWidth, _preFullscreenBounds.Width);
            Height = Math.Max(MinHeight, _preFullscreenBounds.Height);
            WindowState = _preFullscreenState;

            WindowBackdropHelper.ApplyWindowChromeEffects(this, _vm.ThemeService.IsEffectiveDark, enableMica: false, roundedCorners: true);
            OnWindowStateChanged(this, EventArgs.Empty);
            Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
            {
                UpdateLayout();
                PlayerViewControl.RefreshHostBounds();
                LivePlayerViewControl.RefreshHostBounds();
            });
        }
    }

    private void OnMiniPlayerChanged(bool mini)
    {
        if (mini)
        {
            _preMiniState = WindowState;
            if (WindowState == WindowState.Maximized)
            {
                _preMiniBounds = RestoreBounds;
                WindowState = WindowState.Normal;
            }
            else
            {
                _preMiniBounds = new Rect(Left, Top, Width, Height);
            }

            MinWidth = 340;
            MinHeight = 220;
            AppWindowChrome.CaptionHeight = 30;
            AppWindowChrome.ResizeBorderThickness = new Thickness(5);
            RootFrame.Margin = new Thickness(0);

            var area = SystemParameters.WorkArea;
            Width = 500;
            Height = 312; // 30px grip + 282px 16:9 stage
            Left = area.Right - Width - 22;
            Top = area.Bottom - Height - 22;
            Topmost = true;

        }
        else
        {
            Topmost = false;

            MinWidth = 960;
            MinHeight = 620;
            AppWindowChrome.CaptionHeight = 52;
            AppWindowChrome.ResizeBorderThickness = new Thickness(6);

            Left = _preMiniBounds.Left;
            Top = _preMiniBounds.Top;
            Width = Math.Max(960, _preMiniBounds.Width);
            Height = Math.Max(620, _preMiniBounds.Height);
            WindowState = _preMiniState;
            OnWindowStateChanged(this, EventArgs.Empty);
        }
    }

    private async void OnLoginDialogRequested()
    {
        var dialogVm = new LoginDialogViewModel(_vm.ExternalAuth);
        var dialog = new LoginDialog(dialogVm, _vm.ThemeService.IsEffectiveDark)
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true && dialog.AuthenticatedUser is not null)
        {
            await _vm.OnLoginSuccessAsync(dialog.AuthenticatedUser);
        }
    }

    private void AccountCard_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.Handled) return;
        _vm.HandleAccountCardClickCommand.Execute(null);
    }

    private void NowPlayingBar_Click(object sender, MouseButtonEventArgs e)
    {
        _vm.ReturnToActivePlayerCommand.Execute(null);
    }

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _vm.SubmitSearchCommand.Execute(null);
        }
    }

    private static void SearchBox_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        var format = e.DataObject.GetDataPresent(DataFormats.UnicodeText)
            ? DataFormats.UnicodeText
            : e.DataObject.GetDataPresent(DataFormats.Text)
                ? DataFormats.Text
                : null;
        if (format is null || e.DataObject.GetData(format) is not string text) return;
        if (!text.Contains('\r') && !text.Contains('\n')) return;

        var flattened = text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        var sanitized = new DataObject();
        sanitized.SetData(DataFormats.UnicodeText, flattened);
        sanitized.SetData(DataFormats.Text, flattened);
        e.DataObject = sanitized;
    }

    internal void FocusSearch()
    {
        _vm.ExitMiniPlayer();
        _vm.ExitFullscreen();
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private Controls.PlayerHostControl ActiveHost =>
        _vm.IsNowPlayingLive ? LivePlayerViewControl.Host : PlayerViewControl.Host;

    private static bool IsEditing(object? source) => source is TextBoxBase or PasswordBox or ComboBox or Slider;

    private void CancelPlayerKeys()
    {
        if (_vm.ActiveMediaKind != "none") ActiveHost.SendShortcut("", "cancel");
    }

    private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.XButton1) _ = _vm.GoBackAsync();
        else if (e.ChangedButton == MouseButton.XButton2) _ = _vm.GoForwardAsync();
        else return;
        e.Handled = true;
    }

    private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is System.Windows.Interop.HwndHost || IsEditing(e.OriginalSource)) return;
        if (e.Key is not (Key.Q or Key.Right) || Keyboard.Modifiers != ModifierKeys.None)
        {
            if (e.Key is Key.Q or Key.Right) CancelPlayerKeys();
            return;
        }
        if (!_vm.IsPlayerPage && !_vm.IsChromeHidden) return;
        ActiveHost.SendShortcut(e.Key == Key.Q ? "KeyQ" : "ArrowRight", "up");
        e.Handled = true;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        // Accelerators inside the native child window must consult DOM focus.
        if (e.OriginalSource is System.Windows.Interop.HwndHost) return;
        if (key == Key.K && modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            FocusSearch();
            return;
        }
        if (key != Key.Escape && IsEditing(e.OriginalSource)) return;
        if (modifiers == ModifierKeys.Alt && key is Key.Left or Key.Right)
        {
            e.Handled = true;
            if (!e.IsRepeat)
            {
                if (key == Key.Left) _ = _vm.GoBackAsync();
                else _ = _vm.GoForwardAsync();
            }
            return;
        }

        if (!_vm.IsPlayerPage && !_vm.IsChromeHidden && !(_vm.ShowNowPlayingBar && key is Key.P or Key.F or Key.F12)) return;
        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return;
        bool shift = modifiers == ModifierKeys.Shift;
        if (shift && key is not (Key.P or Key.N or Key.L or Key.OemComma or Key.OemPeriod or Key.OemQuestion)) return;
        if (!shift && key is Key.N or Key.OemComma or Key.OemPeriod) return;

        switch (key)
        {
            case Key.Space:
            case Key.K:
                if (!e.IsRepeat) _vm.ToggleNowPlayingPause();
                break;
            case Key.P when !shift:
                if (!e.IsRepeat) _vm.ToggleMiniPlayer();
                break;
            case Key.F:
            case Key.F12:
                if (!e.IsRepeat) _vm.ToggleFullscreen();
                break;
            case Key.T:
                if (e.IsRepeat) break;
                if (_vm.IsNowPlayingLive) _vm.LivePlayerVm.ToggleChatPanel();
                else _vm.PlayerVm.ToggleSidePanel();
                break;
            case Key.Escape:
                CancelPlayerKeys();
                if (!_vm.ClosePlayerDrawer())
                {
                    if (_vm.IsFullscreen) _vm.ExitFullscreen();
                    else if (_vm.IsMiniPlayer) _vm.ExitMiniPlayer();
                    else ActiveHost.SendShortcut("Escape");
                }
                break;
            default:
                var code = key switch
                {
                    Key.Left => "ArrowLeft", Key.Right => "ArrowRight",
                    Key.Up => "ArrowUp", Key.Down => "ArrowDown",
                    Key.OemOpenBrackets => "BracketLeft", Key.OemCloseBrackets => "BracketRight",
                    Key.OemComma => "Comma", Key.OemPeriod => "Period", Key.OemQuestion => "Slash",
                    Key.M or Key.D or Key.C or Key.I or Key.O or Key.Q or Key.W or Key.E or Key.S or Key.G or Key.A or
                        Key.L or Key.R or Key.P or Key.N => "Key" + key,
                    _ => null
                };
                if (code == null) return;
                if (!e.IsRepeat || key is Key.Left or Key.Up or Key.Down)
                    ActiveHost.SendShortcut(code, shiftKey: shift);
                break;
        }
        e.Handled = true;
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaxRestore_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
