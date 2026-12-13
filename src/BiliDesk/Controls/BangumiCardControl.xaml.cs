using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BiliDesk.Models;
using BiliDesk.ViewModels;

namespace BiliDesk.Controls;

public partial class BangumiCardControl : UserControl
{
    public BangumiCardControl()
    {
        InitializeComponent();
    }

    private void CardBorder_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is BangumiCard card && Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            mainVm.OpenBangumiCommand.Execute(card);
        }
    }
}
