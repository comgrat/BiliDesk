using System.Collections.ObjectModel;
using BiliDesk.Models;
using BiliDesk.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliDesk.ViewModels;

public partial class LibraryViewModel : ObservableObject
{
    private sealed class TabListCache
    {
        public List<VideoCard> Items { get; } = [];
        public bool IsLoaded { get; set; }
        public bool HasMore { get; set; }
        public long HistoryMax { get; set; }
        public long HistoryViewAt { get; set; }
        public int Page { get; set; } = 1;
    }

    private readonly BiliApiService _api;
    private readonly Func<UserNavInfo?> _userProvider;

    private readonly TabListCache _watchLaterCache = new();
    private readonly TabListCache _historyCache = new();
    private readonly Dictionary<long, TabListCache> _favFolderCaches = new();
    private bool _foldersLoaded;
    private bool _suppressFolderChangeLoad;

    [ObservableProperty] private string _activeTab = "watchlater"; // watchlater | history | favorites
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _hasMore;
    [ObservableProperty] private bool _requiresLogin;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private FavoriteFolder? _selectedFolder;

    public ObservableCollection<VideoCard> Videos { get; } = [];
    public ObservableCollection<FavoriteFolder> Folders { get; } = [];
    public bool ShowSkeleton => IsLoading && Videos.Count == 0;

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(ShowSkeleton));

    public LibraryViewModel(BiliApiService api, Func<UserNavInfo?> userProvider)
    {
        _api = api;
        _userProvider = userProvider;
    }

    public async Task OpenTabAsync(string tab)
    {
        var user = _userProvider();
        ActiveTab = tab;
        StatusMessage = string.Empty;

        if (user is null || !user.IsLogin)
        {
            RequiresLogin = true;
            Videos.Clear();
            HasMore = false;
            return;
        }

        RequiresLogin = false;

        switch (tab)
        {
            case "watchlater":
                if (_watchLaterCache.IsLoaded)
                {
                    RestoreFromCache(_watchLaterCache, "稍后再看列表为空。");
                    return;
                }
                break;

            case "history":
                if (_historyCache.IsLoaded)
                {
                    RestoreFromCache(_historyCache, "暂无历史记录。");
                    return;
                }
                break;

            case "favorites":
                if (_foldersLoaded && SelectedFolder is not null && _favFolderCaches.TryGetValue(SelectedFolder.Id, out var fc) && fc.IsLoaded)
                {
                    RestoreFromCache(fc, "该收藏夹暂无视频。");
                    return;
                }
                break;
        }

        await RefreshAsync();
    }

    partial void OnSelectedFolderChanged(FavoriteFolder? value)
    {
        if (_suppressFolderChangeLoad || ActiveTab != "favorites" || value is null) return;

        if (_favFolderCaches.TryGetValue(value.Id, out var cached) && cached.IsLoaded)
        {
            RestoreFromCache(cached, "该收藏夹暂无视频。");
            return;
        }

        _ = LoadFavoriteFolderAsync(value.Id, reset: true);
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        var user = _userProvider();
        if (user is null || !user.IsLogin)
        {
            RequiresLogin = true;
            Videos.Clear();
            Folders.Clear();
            HasMore = false;
            return;
        }

        RequiresLogin = false;
        if (IsLoading) return;
        IsLoading = true;
        StatusMessage = string.Empty;
        HasMore = false;

        try
        {
            Videos.Clear();
            switch (ActiveTab)
            {
                case "watchlater":
                    var wl = await _api.GetWatchLaterAsync();
                    _watchLaterCache.Items.Clear();
                    _watchLaterCache.Items.AddRange(wl);
                    _watchLaterCache.IsLoaded = true;
                    _watchLaterCache.HasMore = false;
                    RestoreFromCache(_watchLaterCache, "稍后再看列表为空。");
                    break;

                case "history":
                    var hist = await _api.GetHistoryAsync(0, 0, 24);
                    _historyCache.Items.Clear();
                    _historyCache.Items.AddRange(hist.Items);
                    _historyCache.HistoryMax = hist.NextMax;
                    _historyCache.HistoryViewAt = hist.NextViewAt;
                    _historyCache.HasMore = hist.HasMore;
                    _historyCache.IsLoaded = true;
                    RestoreFromCache(_historyCache, "暂无历史记录。");
                    break;

                case "favorites":
                    var folders = await _api.GetFavoriteFoldersAsync(user.Mid);
                    var prevSelectedId = SelectedFolder?.Id;
                    _suppressFolderChangeLoad = true;
                    Folders.Clear();
                    foreach (var f in folders) Folders.Add(f);
                    _foldersLoaded = true;
                    var targetFolder = Folders.FirstOrDefault(f => f.Id == prevSelectedId) ?? Folders.FirstOrDefault();
                    SelectedFolder = targetFolder;
                    _suppressFolderChangeLoad = false;

                    if (targetFolder is not null)
                    {
                        IsLoading = false;
                        await LoadFavoriteFolderAsync(targetFolder.Id, reset: true);
                        return;
                    }
                    StatusMessage = "暂无公开收藏夹。";
                    break;
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(ShowSkeleton));
        }
    }

    private async Task LoadFavoriteFolderAsync(long folderId, bool reset)
    {
        if (IsLoading) return;
        IsLoading = true;
        StatusMessage = string.Empty;

        if (!_favFolderCaches.TryGetValue(folderId, out var cache))
        {
            cache = new TabListCache();
            _favFolderCaches[folderId] = cache;
        }

        try
        {
            if (reset)
            {
                cache.Page = 1;
                cache.Items.Clear();
                Videos.Clear();
            }

            var page = await _api.GetFavoriteResourcesAsync(folderId, cache.Page, 20);
            var seen = new HashSet<string>(cache.Items.Select(v => v.Bvid), StringComparer.OrdinalIgnoreCase);
            foreach (var v in page.Items)
            {
                if (seen.Add(v.Bvid))
                {
                    cache.Items.Add(v);
                    Videos.Add(v);
                }
            }
            cache.HasMore = page.HasMore;
            cache.IsLoaded = true;
            HasMore = cache.HasMore;
            if (Videos.Count == 0) StatusMessage = "该收藏夹暂无视频。";
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载收藏夹失败：{ex.Message}";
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
        if (IsLoading || !HasMore) return;

        if (ActiveTab == "history")
        {
            IsLoading = true;
            try
            {
                var hist = await _api.GetHistoryAsync(_historyCache.HistoryMax, _historyCache.HistoryViewAt, 24);
                var seen = new HashSet<string>(_historyCache.Items.Select(v => v.Bvid), StringComparer.OrdinalIgnoreCase);
                foreach (var v in hist.Items)
                {
                    if (seen.Add(v.Bvid))
                    {
                        _historyCache.Items.Add(v);
                        Videos.Add(v);
                    }
                }
                _historyCache.HistoryMax = hist.NextMax;
                _historyCache.HistoryViewAt = hist.NextViewAt;
                _historyCache.HasMore = hist.HasMore;
                HasMore = _historyCache.HasMore;
            }
            finally
            {
                IsLoading = false;
                OnPropertyChanged(nameof(ShowSkeleton));
            }
        }
        else if (ActiveTab == "favorites" && SelectedFolder is not null && _favFolderCaches.TryGetValue(SelectedFolder.Id, out var cache))
        {
            cache.Page++;
            await LoadFavoriteFolderAsync(SelectedFolder.Id, reset: false);
        }
    }

    public void InvalidateWatchLater() => _watchLaterCache.IsLoaded = false;

    public void InvalidateHistory() => _historyCache.IsLoaded = false;

    public void InvalidateFavorites()
    {
        _foldersLoaded = false;
        _favFolderCaches.Clear();
    }

    public void InvalidateAll()
    {
        _watchLaterCache.Items.Clear();
        _watchLaterCache.IsLoaded = false;
        _historyCache.Items.Clear();
        _historyCache.IsLoaded = false;
        _favFolderCaches.Clear();
        _foldersLoaded = false;
        Videos.Clear();
        Folders.Clear();
        SelectedFolder = null;
    }

    private void RestoreFromCache(TabListCache cache, string emptyMessage)
    {
        Videos.Clear();
        foreach (var v in cache.Items) Videos.Add(v);
        HasMore = cache.HasMore;
        StatusMessage = Videos.Count == 0 ? emptyMessage : string.Empty;
        OnPropertyChanged(nameof(ShowSkeleton));
    }
}
