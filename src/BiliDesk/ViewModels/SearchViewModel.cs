using System.Collections.ObjectModel;
using BiliDesk.Models;
using BiliDesk.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliDesk.ViewModels;

public partial class SearchViewModel : ObservableObject
{
    private readonly BiliApiService _api;
    private int _currentPage = 1;
    private int _request;

    [ObservableProperty] private string _keyword = string.Empty;
    [ObservableProperty] private string _sortOrder = "totalrank"; // totalrank | click | pubdate | dm
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _hasMore;
    [ObservableProperty] private string _statusMessage = "输入关键词，或直接在顶部搜索栏粘贴 BV 号 / B 站链接秒开视频";

    public ObservableCollection<VideoCard> Results { get; } = [];
    public bool ShowSkeleton => IsLoading && Results.Count == 0;

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(ShowSkeleton));

    public SearchViewModel(BiliApiService api)
    {
        _api = api;
    }

    public async Task SearchAsync(string keyword)
    {
        Keyword = keyword.Trim();
        if (string.IsNullOrWhiteSpace(Keyword)) return;

        _currentPage = 1;
        await FetchAsync(reset: true);
    }

    [RelayCommand]
    public async Task ChangeSortAsync(string order)
    {
        if (SortOrder == order) return;
        SortOrder = order;
        if (!string.IsNullOrWhiteSpace(Keyword))
        {
            _currentPage = 1;
            await FetchAsync(reset: true);
        }
    }

    [RelayCommand]
    public async Task LoadMoreAsync()
    {
        if (IsLoading || !HasMore || string.IsNullOrWhiteSpace(Keyword)) return;
        _currentPage++;
        await FetchAsync(reset: false);
    }

    private async Task FetchAsync(bool reset)
    {
        if (IsLoading && !reset) return;
        int request = ++_request;
        IsLoading = true;
        StatusMessage = string.Empty;

        try
        {
            var items = await _api.SearchVideosAsync(Keyword, SortOrder, _currentPage, 24);
            if (request != _request) return;
            if (reset) Results.Clear();

            var seen = new HashSet<string>(Results.Select(v => v.Bvid), StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                if (seen.Add(item.Bvid)) Results.Add(item);
            }

            HasMore = items.Count >= 18;
            if (Results.Count == 0)
            {
                StatusMessage = $"没有找到与「{Keyword}」相关的视频。";
            }
        }
        catch (Exception ex)
        {
            if (request == _request) StatusMessage = $"搜索失败：{ex.Message}";
        }
        finally
        {
            if (request == _request) IsLoading = false;
        }
    }
}
