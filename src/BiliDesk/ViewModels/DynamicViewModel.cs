using System.Collections.ObjectModel;
using BiliDesk.Models;
using BiliDesk.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliDesk.ViewModels;

public partial class DynamicViewModel : ObservableObject
{
    private readonly BiliApiService _api;
    private readonly Func<bool> _isLoggedInProvider;
    private string? _nextOffset;

    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _hasMore;
    [ObservableProperty] private bool _requiresLogin;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public ObservableCollection<VideoCard> Videos { get; } = [];
    public bool ShowSkeleton => IsLoading && Videos.Count == 0;

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(ShowSkeleton));

    public DynamicViewModel(BiliApiService api, Func<bool> isLoggedInProvider)
    {
        _api = api;
        _isLoggedInProvider = isLoggedInProvider;
    }

    public async Task EnsureLoadedAsync()
    {
        if (!_isLoggedInProvider())
        {
            RequiresLogin = true;
            Videos.Clear();
            return;
        }

        RequiresLogin = false;
        if (Videos.Count == 0)
        {
            await RefreshAsync();
        }
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (!_isLoggedInProvider())
        {
            RequiresLogin = true;
            Videos.Clear();
            return;
        }

        if (IsLoading) return;
        IsLoading = true;
        RequiresLogin = false;
        StatusMessage = string.Empty;
        _nextOffset = null;

        try
        {
            var page = await _api.GetDynamicVideosAsync(null);
            Videos.Clear();
            foreach (var v in page.Items) Videos.Add(v);
            _nextOffset = page.NextOffset;
            HasMore = page.HasMore && !string.IsNullOrEmpty(_nextOffset);
            if (Videos.Count == 0)
            {
                StatusMessage = "暂无关注 UP 主的视频动态。";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载动态失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task LoadMoreAsync()
    {
        if (IsLoading || !HasMore || string.IsNullOrEmpty(_nextOffset)) return;
        IsLoading = true;
        try
        {
            var page = await _api.GetDynamicVideosAsync(_nextOffset);
            var seen = new HashSet<string>(Videos.Select(v => v.Bvid), StringComparer.OrdinalIgnoreCase);
            foreach (var v in page.Items)
            {
                if (seen.Add(v.Bvid)) Videos.Add(v);
            }
            _nextOffset = page.NextOffset;
            HasMore = page.HasMore && !string.IsNullOrEmpty(_nextOffset);
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载更多失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    public void InvalidateCache()
    {
        _nextOffset = null;
        HasMore = false;
        Videos.Clear();
    }
}
