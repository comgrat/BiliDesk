using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BiliDesk.Models;
using BiliDesk.ViewModels;

namespace BiliDesk.Controls.Watch;

public partial class WatchCommentsModule : UserControl
{
    public WatchCommentsModule()
    {
        InitializeComponent();
    }

    public void FocusCommentBox()
    {
        CommentInputBox.BringIntoView();
        CommentInputBox.Focus();
    }

    public void FocusThreadBox()
    {
        ThreadInputBox.BringIntoView();
        ThreadInputBox.Focus();
    }

    private void CommentBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PlayerViewModel vm)
        {
            e.Handled = true;
            vm.SendCommentCommand.Execute(null);
        }
    }

    private void ThreadCommentBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PlayerViewModel vm)
        {
            e.Handled = true;
            vm.SendThreadCommentCommand.Execute(null);
        }
    }

    private void CommentAuthor_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CommentItem item } && item.AuthorMid > 0
            && Window.GetWindow(this)?.DataContext is MainViewModel mainVm)
        {
            _ = mainVm.OpenUserSpaceAsync(item.AuthorMid, item.AuthorName);
        }
    }
}
