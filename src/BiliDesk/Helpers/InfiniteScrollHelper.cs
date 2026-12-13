using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace BiliDesk.Helpers;

public static class InfiniteScrollHelper
{
    public static readonly DependencyProperty LoadMoreCommandProperty =
        DependencyProperty.RegisterAttached(
            "LoadMoreCommand",
            typeof(ICommand),
            typeof(InfiniteScrollHelper),
            new PropertyMetadata(null, OnCommandChanged));

    public static ICommand? GetLoadMoreCommand(DependencyObject obj) => (ICommand?)obj.GetValue(LoadMoreCommandProperty);
    public static void SetLoadMoreCommand(DependencyObject obj, ICommand? value) => obj.SetValue(LoadMoreCommandProperty, value);

    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer sv) return;
        sv.ScrollChanged -= OnScrollChanged;
        if (e.NewValue is ICommand)
        {
            sv.ScrollChanged += OnScrollChanged;
        }
    }

    private static void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer sv) return;
        if (sv.ScrollableHeight <= 100) return;

        // Trigger when within 280px of the bottom
        if (e.VerticalChange > 0 && sv.VerticalOffset >= sv.ScrollableHeight - 280)
        {
            var cmd = GetLoadMoreCommand(sv);
            if (cmd is not null && cmd.CanExecute(null))
            {
                cmd.Execute(null);
            }
        }
    }
}
