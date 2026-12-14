using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using BiliDesk.ViewModels;

namespace BiliDesk.Controls.Watch;

public partial class WatchPlaylistModule : UserControl
{
    public WatchPlaylistModule()
    {
        InitializeComponent();
        Loaded += (_, _) => ScrollCurrentIntoView();
    }

    public void ScrollCurrentIntoView(ScrollViewer? hostScrollViewer = null, bool? preferCollection = null)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!TryScrollCurrentIntoView(hostScrollViewer, preferCollection))
            {
                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
                    TryScrollCurrentIntoView(hostScrollViewer, preferCollection));
            }
        });
    }

    public bool TryScrollCurrentIntoView(ScrollViewer? hostScrollViewer = null, bool? preferCollection = null)
    {
        if (DataContext is not PlayerViewModel vm || !vm.HasPlaylist) return true;

        bool useCollection = preferCollection ?? (vm.HasCollection && (!vm.HasMultiplePages || vm.CurrentPage?.Page <= 1));
        FrameworkElement? target = useCollection
            ? FindCurrentCollectionContainer(vm) ?? FindCurrentPageContainer(vm)
            : FindCurrentPageContainer(vm) ?? FindCurrentCollectionContainer(vm);

        if (target is null) return false;

        var scrollViewer = hostScrollViewer ?? FindParentScrollViewer(this);
        if (scrollViewer is not null && scrollViewer.ViewportHeight > 0 && target.ActualHeight > 0)
        {
            try
            {
                var pos = target.TransformToAncestor(scrollViewer).Transform(new Point(0, 0));
                var centeredOffset = scrollViewer.VerticalOffset + pos.Y - (scrollViewer.ViewportHeight - target.ActualHeight) / 2.0;
                var clamped = Math.Clamp(centeredOffset, 0, Math.Max(0, scrollViewer.ScrollableHeight));
                scrollViewer.ScrollToVerticalOffset(clamped);
                return true;
            }
            catch
            {
                return false;
            }
        }

        target.BringIntoView();
        return target.ActualHeight > 0;
    }

    private FrameworkElement? FindCurrentCollectionContainer(PlayerViewModel vm)
    {
        if (!vm.HasCollection) return null;
        var activeEp = vm.CollectionEpisodes.FirstOrDefault(e => e.IsCurrent);
        if (activeEp is null) return null;
        return CollectionItemsControl.ItemContainerGenerator.ContainerFromItem(activeEp) as FrameworkElement;
    }

    private FrameworkElement? FindCurrentPageContainer(PlayerViewModel vm)
    {
        if (!vm.HasMultiplePages) return null;
        var activePage = vm.Pages.FirstOrDefault(p => p.IsCurrent) ?? vm.CurrentPage;
        if (activePage is null) return null;
        return PagesItemsControl.ItemContainerGenerator.ContainerFromItem(activePage) as FrameworkElement;
    }

    private static ScrollViewer? FindParentScrollViewer(DependencyObject start)
    {
        var cur = VisualTreeHelper.GetParent(start);
        while (cur is not null)
        {
            if (cur is ScrollViewer sv) return sv;
            cur = VisualTreeHelper.GetParent(cur);
        }
        return null;
    }
}
