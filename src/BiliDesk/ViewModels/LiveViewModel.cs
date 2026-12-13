using System.Collections.ObjectModel;
using BiliDesk.Models;
using BiliDesk.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliDesk.ViewModels;

public partial class LiveViewModel : ObservableObject
{
    private sealed class LiveListCache
    {
        public List<LiveRoomCard> Items { get; } = [];
        public int Page { get; set; } = 1;
        public bool HasMore { get; set; }
        public bool IsLoaded { get; set; }
    }

    private readonly BiliApiService _api;
    private readonly Func<bool> _isLoggedInProvider;

    private readonly LiveListCache _followedCache = new();
    private readonly Dictionary<int, LiveListCache> _areaCaches = new();

    [ObservableProperty] private string _activeTab = "discover"; // discover | following
    [ObservableProperty] private int _selectedAreaId = 0;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _hasMore;
    [ObservableProperty] private bool _requiresLogin;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public List<LiveAreaTab> AreaTabs { get; } =
    [
        new(0, "热门全部"),
        new(2, "网游"),
        new(3, "手游"),
        new(6, "单机游戏"),
        new(9, "虚拟主播"),
        new(1, "娱乐"),
        new(5, "电台"),
        new(11, "知识"),
        new(10, "生活")
    ];

    public ObservableCollection<LiveRoomCard> Rooms { get; } = [];
    public bool ShowSkeleton => IsLoading && Rooms.Count == 0;

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(ShowSkeleton));

    public LiveViewModel(BiliApiService api, Func<bool> isLoggedInProvider)
    {
        _api = api;
        _isLoggedInProvider = isLoggedInProvider;
    }

    public async Task EnsureLoadedAsync()
    {
        if (ActiveTab == "following")
        {
            if (!_isLoggedInProvider())
            {
                RequiresLogin = true;
                Rooms.Clear();
                return;
            }
            RequiresLogin = false;
            if (_followedCache.IsLoaded)
            {
                RestoreFromCache(_followedCache, "当前没有关注的 UP 主正在开播。");
                return;
            }
        }
        else
        {
            RequiresLogin = false;
            if (_areaCaches.TryGetValue(SelectedAreaId, out var c) && c.IsLoaded)
            {
                RestoreFromCache(c, "当前分区暂无直播间。");
                return;
            }
        }

        await RefreshAsync();
    }

    [RelayCommand]
    public async Task SwitchTabAsync(string tab)
    {
        if (ActiveTab == tab && Rooms.Count > 0) return;
        ActiveTab = tab;
        StatusMessage = string.Empty;
        await EnsureLoadedAsync();
    }

    [RelayCommand]
    public async Task SelectAreaAsync(int areaId)
    {
        if (ActiveTab == "discover" && SelectedAreaId == areaId && Rooms.Count > 0) return;
        ActiveTab = "discover";
        SelectedAreaId = areaId;
        StatusMessage = string.Empty;

        if (_areaCaches.TryGetValue(areaId, out var cached) && cached.IsLoaded)
        {
            RestoreFromCache(cached, "当前分区暂无直播间。");
            return;
        }

        Rooms.Clear();
        await RefreshAsync();
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (ActiveTab == "following" && !_isLoggedInProvider())
        {
            RequiresLogin = true;
            Rooms.Clear();
            HasMore = false;
            return;
        }

        RequiresLogin = false;
        if (IsLoading) return;
        IsLoading = true;
        StatusMessage = string.Empty;

        try
        {
            if (ActiveTab == "following")
            {
                var items = await _api.GetFollowedLiveRoomsAsync(1, 30);
                _followedCache.Items.Clear();
                _followedCache.Items.AddRange(items);
                _followedCache.IsLoaded = true;
                _followedCache.HasMore = false;
                RestoreFromCache(_followedCache, "当前没有关注的 UP 主正在开播。");
            }
            else
            {
                int areaId = SelectedAreaId;
                var cache = GetOrCreateAreaCache(areaId);
                cache.Page = 1;
                var (items, hasMore) = await _api.GetRecommendedLiveRoomsAsync(areaId, 1, 24);
                cache.Items.Clear();
                AppendUnique(cache.Items, items);
                cache.HasMore = hasMore;
                cache.IsLoaded = true;

                if (ActiveTab == "discover" && SelectedAreaId == areaId)
                {
                    RestoreFromCache(cache, "当前分区暂无直播间。");
                }
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载直播列表失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(ShowSkeleton));
        }
    }

    [RelayCommand]
    public async Task LoadMoreAsync()
    {
        if (IsLoading || !HasMore || ActiveTab != "discover") return;
        int areaId = SelectedAreaId;
        var cache = GetOrCreateAreaCache(areaId);

        IsLoading = true;
        try
        {
            cache.Page++;
            var (items, hasMore) = await _api.GetRecommendedLiveRoomsAsync(areaId, cache.Page, 24);
            int before = cache.Items.Count;
            AppendUnique(cache.Items, items);
            cache.HasMore = hasMore && items.Count > 0;

            if (ActiveTab == "discover" && SelectedAreaId == areaId)
            {
                for (int i = before; i < cache.Items.Count; i++)
                {
                    Rooms.Add(cache.Items[i]);
                }
                HasMore = cache.HasMore;
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载更多失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(ShowSkeleton));
        }
    }

    public void InvalidateAllCaches()
    {
        _followedCache.Items.Clear();
        _followedCache.IsLoaded = false;
        _areaCaches.Clear();
        Rooms.Clear();
    }

    private LiveListCache GetOrCreateAreaCache(int areaId)
    {
        if (!_areaCaches.TryGetValue(areaId, out var cache))
        {
            cache = new LiveListCache();
            _areaCaches[areaId] = cache;
        }
        return cache;
    }

    private void RestoreFromCache(LiveListCache cache, string emptyMessage)
    {
        Rooms.Clear();
        foreach (var r in cache.Items) Rooms.Add(r);
        HasMore = cache.HasMore;
        StatusMessage = Rooms.Count == 0 ? emptyMessage : string.Empty;
        OnPropertyChanged(nameof(ShowSkeleton));
    }

    private static void AppendUnique(List<LiveRoomCard> target, IEnumerable<LiveRoomCard> incoming)
    {
        var seen = new HashSet<long>(target.Select(r => r.RoomId));
        foreach (var r in incoming)
        {
            if (seen.Add(r.RoomId)) target.Add(r);
        }
    }
}
