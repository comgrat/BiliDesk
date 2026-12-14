using System.Collections.ObjectModel;
using BiliDesk.Models;
using BiliDesk.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliDesk.ViewModels;

public partial class UserSpaceViewModel : ObservableObject
{
    private sealed class SpaceCacheEntry
    {
        public UserSpaceProfile Profile { get; set; } = new();
        public Dictionary<string, (List<VideoCard> Items, int Page, bool HasMore)> SortCaches { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly BiliApiService _api;
    private readonly Func<UserNavInfo?> _getCurrentUser;
    private readonly Action<string> _notify;
    private readonly Dictionary<long, SpaceCacheEntry> _spaceCache = new();
    private readonly LinkedList<long> _spaceLru = new();

    private int _currentPage = 1;
    private int _request;

    [ObservableProperty] private long _currentMid;
    [ObservableProperty] private UserSpaceProfile? _profile;
    [ObservableProperty] private string _sortOrder = "pubdate"; // pubdate | click | stow
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _hasMore;
    [ObservableProperty] private bool _isFollowing;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public ObservableCollection<VideoCard> Videos { get; } = [];
    public bool ShowSkeleton => IsLoading && Videos.Count == 0;
    public bool IsSelf => CurrentMid > 0 && _getCurrentUser()?.Mid == CurrentMid;

    public UserSpaceViewModel(BiliApiService api, Func<UserNavInfo?> getCurrentUser, Action<string> notify)
    {
        _api = api;
        _getCurrentUser = getCurrentUser;
        _notify = notify;
    }

    partial void OnCurrentMidChanged(long value) => OnPropertyChanged(nameof(IsSelf));
    partial void OnProfileChanged(UserSpaceProfile? value) => OnPropertyChanged(nameof(IsSelf));
    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(ShowSkeleton));

    public void RefreshSelfState() => OnPropertyChanged(nameof(IsSelf));

    public async Task LoadSpaceAsync(long mid, string? fallbackName = null, string order = "pubdate")
    {
        if (mid <= 0) return;
        int request = ++_request;
        IsLoading = false;
        CurrentMid = mid;
        SortOrder = order;
        StatusMessage = string.Empty;

        // Instant hit from in-memory LRU cache!
        if (_spaceCache.TryGetValue(mid, out var cached)
            && cached.SortCaches.TryGetValue(SortOrder, out var sortHit))
        {
            Profile = cached.Profile;
            IsFollowing = cached.Profile.IsFollowing;
            _currentPage = sortHit.Page;
            HasMore = sortHit.HasMore;
            Videos.Clear();
            foreach (var v in sortHit.Items) Videos.Add(v);
            if (Videos.Count == 0) StatusMessage = IsSelf ? "你还没有公开视频投稿。" : "该 UP 主暂无公开视频投稿。";
            return;
        }

        _currentPage = 1;
        Videos.Clear();
        IsLoading = true;

        try
        {
            var profileTask = _api.GetUserSpaceProfileAsync(mid);
            var videosTask = _api.GetUserSpaceVideosAsync(mid, SortOrder, 1, 24);
            await Task.WhenAll(profileTask, videosTask);
            if (request != _request) return;

            var selfUser = IsSelf ? _getCurrentUser() : null;
            var profile = profileTask.Result ?? new UserSpaceProfile
            {
                Mid = mid,
                Name = selfUser?.UserName ?? fallbackName ?? $"UID {mid}",
                FaceUrl = selfUser?.FaceUrl ?? string.Empty,
                Level = selfUser?.Level ?? 0,
                VipLabel = selfUser?.VipLabel ?? string.Empty
            };

            if (selfUser is not null)
            {
                if (string.IsNullOrWhiteSpace(profile.Name)) profile.Name = selfUser.UserName;
                if (string.IsNullOrWhiteSpace(profile.FaceUrl)) profile.FaceUrl = selfUser.FaceUrl;
                if (profile.Level <= 0) profile.Level = selfUser.Level;
                if (string.IsNullOrWhiteSpace(profile.VipLabel)) profile.VipLabel = selfUser.VipLabel;
            }

            Profile = profile;
            IsFollowing = profile.IsFollowing;

            var page = videosTask.Result;
            foreach (var v in page.Items) Videos.Add(v);
            HasMore = page.HasMore;
            if (Videos.Count == 0) StatusMessage = IsSelf ? "你还没有公开视频投稿。" : "该 UP 主暂无公开视频投稿。";

            var entry = GetOrCreateCacheEntry(mid, profile);
            entry.SortCaches[SortOrder] = (page.Items.ToList(), 1, page.HasMore);
        }
        catch (Exception ex)
        {
            if (request == _request) StatusMessage = $"加载空间失败：{ex.Message}";
        }
        finally
        {
            if (request == _request)
            {
                IsLoading = false;
                OnPropertyChanged(nameof(ShowSkeleton));
            }
        }
    }

    [RelayCommand]
    public async Task ChangeSortAsync(string order)
    {
        if (SortOrder == order || CurrentMid <= 0) return;
        if (IsLoading || Profile?.Mid != CurrentMid)
        {
            await LoadSpaceAsync(CurrentMid, order: order);
            return;
        }
        SortOrder = order;
        StatusMessage = string.Empty;

        if (_spaceCache.TryGetValue(CurrentMid, out var cached)
            && cached.SortCaches.TryGetValue(order, out var sortHit))
        {
            _currentPage = sortHit.Page;
            HasMore = sortHit.HasMore;
            Videos.Clear();
            foreach (var v in sortHit.Items) Videos.Add(v);
            return;
        }

        _currentPage = 1;
        Videos.Clear();
        await FetchVideosPageAsync();
    }

    [RelayCommand]
    public async Task LoadMoreAsync()
    {
        if (IsLoading || !HasMore || CurrentMid <= 0) return;
        _currentPage++;
        await FetchVideosPageAsync();
    }

    private async Task FetchVideosPageAsync()
    {
        int request = ++_request;
        IsLoading = true;
        try
        {
            var page = await _api.GetUserSpaceVideosAsync(CurrentMid, SortOrder, _currentPage, 24);
            if (request != _request) return;
            var seen = new HashSet<string>(Videos.Select(v => v.Bvid), StringComparer.OrdinalIgnoreCase);
            foreach (var v in page.Items)
            {
                if (seen.Add(v.Bvid)) Videos.Add(v);
            }
            HasMore = page.HasMore;

            if (_spaceCache.TryGetValue(CurrentMid, out var entry))
            {
                entry.SortCaches[SortOrder] = (Videos.ToList(), _currentPage, HasMore);
            }
        }
        catch (Exception ex)
        {
            if (request == _request) StatusMessage = $"加载投稿失败：{ex.Message}";
        }
        finally
        {
            if (request == _request)
            {
                IsLoading = false;
                OnPropertyChanged(nameof(ShowSkeleton));
            }
        }
    }

    [RelayCommand]
    public async Task ToggleFollowAsync()
    {
        if (IsSelf || Profile is null || Profile.Mid <= 0) return;
        var next = !IsFollowing;
        var (ok, msg) = await _api.ModifyFollowAsync(Profile.Mid, next);
        if (ok)
        {
            IsFollowing = next;
            Profile.IsFollowing = next;
        }
        _notify(msg);
    }

    [RelayCommand]
    public void OpenInBrowser()
    {
        if (CurrentMid > 0)
        {
            ExternalAuthService.OpenInExternalBrowser($"https://space.bilibili.com/{CurrentMid}");
        }
    }

    public void InvalidateCache()
    {
        _spaceCache.Clear();
        _spaceLru.Clear();
    }

    private SpaceCacheEntry GetOrCreateCacheEntry(long mid, UserSpaceProfile profile)
    {
        if (_spaceCache.TryGetValue(mid, out var existing))
        {
            existing.Profile = profile;
            return existing;
        }

        var entry = new SpaceCacheEntry { Profile = profile };
        _spaceCache[mid] = entry;
        _spaceLru.AddFirst(mid);

        while (_spaceCache.Count > 12 && _spaceLru.Last is not null)
        {
            var oldest = _spaceLru.Last.Value;
            _spaceLru.RemoveLast();
            _spaceCache.Remove(oldest);
        }

        return entry;
    }
}
