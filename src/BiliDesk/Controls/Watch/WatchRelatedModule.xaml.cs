using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BiliDesk.Models;
using BiliDesk.ViewModels;

namespace BiliDesk.Controls.Watch;

public partial class WatchRelatedModule : UserControl
{
    public WatchRelatedModule()
    {
        InitializeComponent();
    }

    private void RelatedCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: VideoCard card }
            && Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            mainVm.OpenVideoCommand.Execute(card);
        }
    }
}
