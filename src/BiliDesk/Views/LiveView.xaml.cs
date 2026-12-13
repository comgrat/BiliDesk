using System.Windows;
using System.Windows.Controls;
using BiliDesk.Models;
using BiliDesk.ViewModels;

namespace BiliDesk.Views;

public partial class LiveView : UserControl
{
    public LiveView()
    {
        InitializeComponent();
    }

    private void AreaPill_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LiveAreaTab tab }
            && DataContext is LiveViewModel vm)
        {
            vm.SelectAreaCommand.Execute(tab.ParentAreaId);
        }
    }
}
