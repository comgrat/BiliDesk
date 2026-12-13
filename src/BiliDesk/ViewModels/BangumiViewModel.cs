using System.Collections.ObjectModel;
using BiliDesk.Models;
using BiliDesk.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliDesk.ViewModels;

public partial class BangumiViewModel : ObservableObject
{
    private sealed class ListCacheState
    {
        public List<BangumiCard> Items { get; set; } = [];
        public int Page { get; set; } = 1;
        public bool HasMore { get; set; }
        public int Total { get; set; }
    }

    private readonly BiliApiService _api;
    private readonly Func<UserNavInfo?> _userProvider;
    private readonly Dictionary<string, ListCacheState> _listCaches = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, List<BangumiTimelineDay>> _timelineCaches = new();

    private int _currentPage = 1;
    private bool _hasMore;

    [ObservableProperty] private string _activeTab = "my_anime"; // my_anime | my_cinema | timeline | popular
    [ObservableProperty] private int _followStatusFilter; // 0=全部 | 2=在看 | 1=想看 | 3=看过
    [ObservableProperty] private int _popularSeasonType = 1; // 1=番剧 | 4=国创 | 3=纪录片 | 2=电影 | 5=电视剧
    [ObservableProperty] private int _timelineType = 1; // 1=番剧 | 4=国创
    [ObservableProperty] private BangumiTimelineDay? _selectedTimelineDay;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _requiresLogin;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _totalHint = string.Empty;

    public ObservableCollection<BangumiCard> Items { get; } = [];
    public ObservableCollection<BangumiTimelineDay> TimelineDays { get; } = [];

    public bool ShowSkeleton => IsLoading && Items.Count == 0 && !RequiresLogin;
    public bool IsMyFollowTab => ActiveTab is "my_anime" or "my_cinema";
    public bool IsTimelineTab => ActiveTab == "timeline";
    public bool IsPopularTab => ActiveTab == "popular";

    public BangumiViewModel(BiliApiService api, Func<UserNavInfo?> userProvider)
    {
        _api = api;
        _userProvider = userProvider;
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(ShowSkeleton));
    partial void OnRequiresLoginChanged(bool value) => OnPropertyChanged(nameof(ShowSkeleton));
    partial void OnActiveTabChanged(string value)
    {
        OnPropertyChanged(nameof(IsMyFollowTab));
        OnPropertyChanged(nameof(IsTimelineTab));
        OnPropertyChanged(nameof(IsPopularTab));
    }

    partial void OnSelectedTimelineDayChanged(BangumiTimelineDay? value)
    {
        foreach (var d in TimelineDays) d.IsSelected = ReferenceEquals(d, value);
        if (!IsTimelineTab || value is null) return;
        Items.Clear();
        foreach (var ep in value.Episodes) Items.Add(ep);
        TotalHint = $"{value.DayLabel} · {value.Episodes.Count} 部更新";
        StatusMessage = Items.Count == 0 ? "当天暂无新番放送安排。" : string.Empty;
    }

    public async Task EnsureLoadedAsync()
    {
        if (IsTimelineTab)
        {
            if (TimelineDays.Count > 0) return;
            await LoadCurrentAsync(forceRefresh: false);
            return;
        }

        if (IsMyFollowTab && _userProvider()?.IsLogin != true)
        {
            RequiresLogin = true;
            Items.Clear();
            TotalHint = string.Empty;
            StatusMessage = "登录后即可查看你的追番 / 追剧列表与观看进度。";
            return;
        }

        if (Items.Count > 0 && !RequiresLogin) return;
        await LoadCurrentAsync(forceRefresh: false);
    }

    [RelayCommand]
    public async Task SwitchTabAsync(string tab)
    {
        if (ActiveTab == tab) return;
        ActiveTab = tab;
        await LoadCurrentAsync(forceRefresh: false);
    }

    [RelayCommand]
    public async Task SelectFollowStatusAsync(string statusStr)
    {
        if (!int.TryParse(statusStr, out var status) || FollowStatusFilter == status) return;
        FollowStatusFilter = status;
        await LoadCurrentAsync(forceRefresh: false);
    }

    [RelayCommand]
    public async Task SelectPopularTypeAsync(string typeStr)
    {
        if (!int.TryParse(typeStr, out var st) || PopularSeasonType == st) return;
        PopularSeasonType = st;
        await LoadCurrentAsync(forceRefresh: false);
    }

    [RelayCommand]
    public async Task SelectTimelineTypeAsync(string typeStr)
    {
        if (!int.TryParse(typeStr, out var t) || TimelineType == t) return;
        TimelineType = t;
        await LoadCurrentAsync(forceRefresh: false);
    }

    [RelayCommand]
    public void SelectTimelineDay(BangumiTimelineDay? day)
    {
        if (day is not null) SelectedTimelineDay = day;
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (IsTimelineTab)
        {
            _timelineCaches.Remove(TimelineType);
        }
        else
        {
            _listCaches.Remove(GetCurrentCacheKey());
        }
        await LoadCurrentAsync(forceRefresh: true);
    }

    [RelayCommand]
    public async Task LoadMoreAsync()
    {
        if (IsLoading || !_hasMore || IsTimelineTab || RequiresLogin) return;
        await FetchNextPageAsync();
    }

    public void InvalidateMyFollowCaches()
    {
        var keys = _listCaches.Keys.Where(k => k.StartsWith("my_", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var k in keys) _listCaches.Remove(k);
    }

    public void InvalidateAllCaches()
    {
        _listCaches.Clear();
        _timelineCaches.Clear();
        Items.Clear();
        TimelineDays.Clear();
        SelectedTimelineDay = null;
        RequiresLogin = false;
        StatusMessage = string.Empty;
        TotalHint = string.Empty;
    }

    private string GetCurrentCacheKey() => ActiveTab switch
    {
        "my_anime" => $"my_anime:{FollowStatusFilter}",
        "my_cinema" => $"my_cinema:{FollowStatusFilter}",
        "popular" => $"popular:{PopularSeasonType}",
        _ => ActiveTab
    };

    private async Task LoadCurrentAsync(bool forceRefresh)
    {
        StatusMessage = string.Empty;
        RequiresLogin = false;

        if (IsTimelineTab)
        {
            await LoadTimelineAsync(forceRefresh);
            return;
        }

        if (IsMyFollowTab)
        {
            var user = _userProvider();
            if (user is null || !user.IsLogin || user.Mid <= 0)
            {
                RequiresLogin = true;
                Items.Clear();
                TotalHint = string.Empty;
                StatusMessage = "登录后即可查看你的追番 / 追剧列表与观看进度。";
                return;
            }
        }

        var key = GetCurrentCacheKey();
        if (!forceRefresh && _listCaches.TryGetValue(key, out var hit))
        {
            _currentPage = hit.Page;
            _hasMore = hit.HasMore;
            Items.Clear();
            foreach (var c in hit.Items) Items.Add(c);
            TotalHint = hit.Total > 0 ? $"共 {hit.Total} 部" : string.Empty;
            if (Items.Count == 0) StatusMessage = GetEmptyMessage();
            return;
        }

        _currentPage = 0;
        _hasMore = true;
        Items.Clear();
        TotalHint = string.Empty;
        await FetchNextPageAsync();
    }

    private async Task FetchNextPageAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        StatusMessage = string.Empty;
        var nextPage = _currentPage + 1;
        var key = GetCurrentCacheKey();

        try
        {
            BangumiPageResult page;
            if (ActiveTab == "my_anime")
            {
                var mid = _userProvider()?.Mid ?? 0;
                page = await _api.GetMyBangumiFollowListAsync(mid, type: 1, followStatus: FollowStatusFilter, page: nextPage, pageSize: 24);
            }
            else if (ActiveTab == "my_cinema")
            {
                var mid = _userProvider()?.Mid ?? 0;
                page = await _api.GetMyBangumiFollowListAsync(mid, type: 2, followStatus: FollowStatusFilter, page: nextPage, pageSize: 24);
            }
            else
            {
                page = await _api.GetBangumiIndexAsync(seasonType: PopularSeasonType, order: 3, page: nextPage, pageSize: 24);
            }

            if (GetCurrentCacheKey() != key) return;

            var seen = new HashSet<long>(Items.Select(x => x.SeasonId));
            foreach (var item in page.Items)
            {
                if (seen.Add(item.SeasonId)) Items.Add(item);
            }

            _currentPage = nextPage;
            _hasMore = page.HasMore && page.Items.Count > 0;
            TotalHint = page.Total > 0 ? $"共 {page.Total} 部" : string.Empty;

            _listCaches[key] = new ListCacheState
            {
                Items = Items.ToList(),
                Page = _currentPage,
                HasMore = _hasMore,
                Total = page.Total
            };

            if (Items.Count == 0) StatusMessage = GetEmptyMessage();
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载番剧列表失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(ShowSkeleton));
        }
    }

    private async Task LoadTimelineAsync(bool forceRefresh)
    {
        var type = TimelineType;
        if (!forceRefresh && _timelineCaches.TryGetValue(type, out var cachedDays))
        {
            ApplyTimelineDays(cachedDays);
            return;
        }

        IsLoading = true;
        Items.Clear();
        TimelineDays.Clear();
        SelectedTimelineDay = null;
        TotalHint = string.Empty;
        StatusMessage = string.Empty;

        try
        {
            var days = await _api.GetBangumiTimelineAsync(type);
            if (!IsTimelineTab || TimelineType != type) return;
            _timelineCaches[type] = days;
            ApplyTimelineDays(days);
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载新番时间表失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(ShowSkeleton));
        }
    }

    private void ApplyTimelineDays(List<BangumiTimelineDay> days)
    {
        TimelineDays.Clear();
        foreach (var d in days) TimelineDays.Add(d);
        var today = TimelineDays.FirstOrDefault(d => d.IsToday) ?? TimelineDays.FirstOrDefault();
        SelectedTimelineDay = today;
        if (today is null)
        {
            Items.Clear();
            StatusMessage = "暂无新番时间表数据。";
        }
    }

    private string GetEmptyMessage() => ActiveTab switch
    {
        "my_anime" => "当前筛选下还没有追番记录，去「热门索引」或「新番时间表」逛逛吧。",
        "my_cinema" => "当前筛选下还没有追剧 / 纪录片记录。",
        _ => "当前分类暂无番剧内容。"
    };
}
