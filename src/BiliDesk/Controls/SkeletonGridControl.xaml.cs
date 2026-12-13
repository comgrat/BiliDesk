using System.Windows.Controls;

namespace BiliDesk.Controls;

public partial class SkeletonGridControl : UserControl
{
    public SkeletonGridControl()
    {
        InitializeComponent();
        SkeletonItems.ItemsSource = Enumerable.Range(0, 12).ToList();
    }
}
