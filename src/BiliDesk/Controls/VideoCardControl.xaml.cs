using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BiliDesk.Models;
using BiliDesk.ViewModels;

namespace BiliDesk.Controls;

public partial class VideoCardControl : UserControl
{
    public VideoCardControl()
    {
        InitializeComponent();
    }

    private void CardBorder_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is VideoCard card
            && Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            mainVm.OpenVideoCommand.Execute(card);
        }
    }

    private void QuickWatchLater_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is VideoCard card
            && Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            mainVm.CardAddWatchLaterCommand.Execute(card);
        }
    }

    private void AuthorChip_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is VideoCard card
            && Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            mainVm.CardOpenAuthorSpaceCommand.Execute(card);
        }
    }
}
