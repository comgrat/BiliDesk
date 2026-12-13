using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BiliDesk.Models;
using BiliDesk.ViewModels;

namespace BiliDesk.Controls;

public partial class LiveRoomCardControl : UserControl
{
    public LiveRoomCardControl()
    {
        InitializeComponent();
    }

    private void CardBorder_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is LiveRoomCard card
            && Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            mainVm.OpenLiveRoomCommand.Execute(card);
        }
    }

    private void AnchorChip_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is LiveRoomCard card
            && Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            mainVm.LiveCardOpenAnchorSpaceCommand.Execute(card);
        }
    }
}
