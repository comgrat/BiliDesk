using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Text.Json;
using BiliDesk.Models;
using BiliDesk.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliDesk.ViewModels;

public partial class HomeViewModel : ObservableObject
{
    private sealed class FeedTabCache
    {
        public List<VideoCard> Items { get; set; } = [];
        public int PageIndex { get; set; } = 1;
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.MinValue;
    }

    private sealed class DiskHomeCache
    {
        public List<VideoCard> RcmdItems { get; set; } = [];
        public List<VideoCard> PopularItems { get; set; } = [];
        public DateTimeOffset SavedAt { get; set; }
    }

    private static readonly JsonSerializerOptions CacheJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly BiliApiService _api;
    private readonly Func<AppSettings> _settingsProvider;
    private readonly string _diskCachePath;
    private readonly Dictionary<string, FeedTabCache> _tabCaches = new(StringComparer.OrdinalIgnoreCase)
    {
        ["rcmd"] = new FeedTabCache { PageIndex = 1 },
        ["popular"] = new FeedTabCache { PageIndex = 1 }
    };

    [ObservableProperty] private string _activeFeedTab = "rcmd"; // "rcmd" | "popular"
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isCompactView;

    public ObservableCollection<VideoCard> Videos { get; } = [];
    public bool ShowSkeleton => IsLoading && Videos.Count == 0;

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(ShowSkeleton));

    public HomeViewModel(BiliApiService api, Func<AppSettings> settingsProvider, string appDataDirectory)
    {
        _api = api;
        _settingsProvider = settingsProvider;
        _isCompactView = settingsProvider().CompactFeedMode;
        _diskCachePath = Path.Combine(appDataDirectory, "home_cache.json");

        LoadDiskCacheIfFresh();
    }

    private void LoadDiskCacheIfFresh()
    {
        try
        {
            if (!File.Exists(_diskCachePath)) return;
            var json = File.ReadAllText(_diskCachePath, Encoding.UTF8);
            var disk = JsonSerializer.Deserialize<DiskHomeCache>(json, CacheJsonOptions);
            if (disk is null || DateTimeOffset.UtcNow - disk.SavedAt > TimeSpan.FromHours(6)) return;

            var settings = _settingsProvider();
            if (disk.RcmdItems.Count > 0)
            {
                _tabCaches["rcmd"].Items = disk.RcmdItems.Where(v => !IsBlocked(v, settings)).ToList();
                _tabCaches["rcmd"].UpdatedAt = disk.SavedAt;
            }
            if (disk.PopularItems.Count > 0)
            {
                _tabCaches["popular"].Items = disk.PopularItems.Where(v => !IsBlocked(v, settings)).ToList();
                _tabCaches["popular"].UpdatedAt = disk.SavedAt;
            }

            if (_tabCaches[ActiveFeedTab].Items.Count > 0)
            {
                RestoreVisibleCollection(_tabCaches[ActiveFeedTab].Items);
            }
        }
        catch
        {
            // Ignore malformed local cache
        }
    }

    private void SaveDiskCacheAsync()
    {
        var snapshot = new DiskHomeCache
        {
            RcmdItems = _tabCaches["rcmd"].Items.Take(48).ToList(),
            PopularItems = _tabCaches["popular"].Items.Take(48).ToList(),
            SavedAt = DateTimeOffset.UtcNow
        };

        _ = Task.Run(() =>
        {
            try
            {
                var json = JsonSerializer.Serialize(snapshot, CacheJsonOptions);
                File.WriteAllText(_diskCachePath, json, Encoding.UTF8);
            }
            catch
            {
                // Ignore transient IO failures
            }
        });
    }

    public async Task EnsureLoadedAsync()
    {
        var cache = _tabCaches[ActiveFeedTab];
        if (cache.Items.Count > 0)
        {
            if (Videos.Count == 0)
            {
                RestoreVisibleCollection(cache.Items);
            }
            return;
        }

        await RefreshAsync();
    }

    [RelayCommand]
    public async Task SwitchFeedTabAsync(string tab)
    {
        if (!_tabCaches.ContainsKey(tab)) return;
        if (ActiveFeedTab == tab && Videos.Count > 0) return;

        ActiveFeedTab = tab;
        StatusMessage = string.Empty;

        var cache = _tabCaches[tab];
        if (cache.Items.Count > 0)
        {
            // Instant 0ms restore from in-memory tab cache!
            RestoreVisibleCollection(cache.Items);
            return;
        }

        Videos.Clear();
        await RefreshAsync();
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        StatusMessage = string.Empty;
        var tab = ActiveFeedTab;
        var cache = _tabCaches[tab];

        try
        {
            List<VideoCard> items;
            if (tab == "popular")
            {
                cache.PageIndex = 1;
                items = await _api.GetPopularAsync(cache.PageIndex, 24);
            }
            else
            {
                cache.PageIndex++;
                items = await _api.GetRecommendedFeedAsync(cache.PageIndex, 24);
            }

            cache.Items.Clear();
            AppendFiltered(cache, items);
            cache.UpdatedAt = DateTimeOffset.UtcNow;

            if (ActiveFeedTab == tab)
            {
                RestoreVisibleCollection(cache.Items);
                if (Videos.Count == 0)
                {
                    StatusMessage = "暂无可展示的视频，请检查网络或屏蔽词设置。";
                }
            }

            SaveDiskCacheAsync();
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

    [RelayCommand]
    public async Task LoadMoreAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        var tab = ActiveFeedTab;
        var cache = _tabCaches[tab];

        try
        {
            List<VideoCard> items;
            if (tab == "popular")
            {
                cache.PageIndex++;
                items = await _api.GetPopularAsync(cache.PageIndex, 20);
            }
            else
            {
                cache.PageIndex++;
                items = await _api.GetRecommendedFeedAsync(cache.PageIndex, 20);
            }

            int beforeCount = cache.Items.Count;
            AppendFiltered(cache, items);
            cache.UpdatedAt = DateTimeOffset.UtcNow;

            if (ActiveFeedTab == tab)
            {
                for (int i = beforeCount; i < cache.Items.Count; i++)
                {
                    Videos.Add(cache.Items[i]);
                }
            }

            SaveDiskCacheAsync();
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
        foreach (var c in _tabCaches.Values)
        {
            c.Items.Clear();
            c.PageIndex = 1;
            c.UpdatedAt = DateTimeOffset.MinValue;
        }
        Videos.Clear();
        try
        {
            if (File.Exists(_diskCachePath)) File.Delete(_diskCachePath);
        }
        catch
        {
            // Ignore cleanup failure
        }
    }

    public void ReapplyFilters()
    {
        var settings = _settingsProvider();
        foreach (var cache in _tabCaches.Values)
        {
            cache.Items.RemoveAll(v => IsBlocked(v, settings));
        }

        for (int i = Videos.Count - 1; i >= 0; i--)
        {
            if (IsBlocked(Videos[i], settings))
            {
                Videos.RemoveAt(i);
            }
        }
    }

    private void RestoreVisibleCollection(List<VideoCard> source)
    {
        Videos.Clear();
        foreach (var item in source)
        {
            Videos.Add(item);
        }
    }

    private void AppendFiltered(FeedTabCache cache, IEnumerable<VideoCard> items)
    {
        var settings = _settingsProvider();
        var seen = new HashSet<string>(cache.Items.Select(v => v.Bvid), StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            if (string.IsNullOrEmpty(item.Bvid) || !seen.Add(item.Bvid)) continue;
            if (IsBlocked(item, settings)) continue;
            cache.Items.Add(item);
        }
    }

    private static bool IsBlocked(VideoCard card, AppSettings settings)
    {
        foreach (var kw in settings.BlockedKeywords)
        {
            if (!string.IsNullOrWhiteSpace(kw)
                && card.Title.Contains(kw.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        foreach (var author in settings.BlockedAuthors)
        {
            if (!string.IsNullOrWhiteSpace(author)
                && card.AuthorName.Equals(author.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
