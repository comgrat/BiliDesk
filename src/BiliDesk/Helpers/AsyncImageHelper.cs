using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using BiliDesk.Services;

namespace BiliDesk.Helpers;

/// <summary>
/// Two-tier asynchronous image cache (In-Memory Frozen BitmapImage LRU + Local Disk Cache).
/// Switching pages/tabs reuses already-decoded Frozen BitmapImages in <0.1ms with zero network traffic or UI flicker.
/// </summary>
public static class AsyncImageHelper
{
    private const int MaxMemoryEntries = 260;

    private static readonly HttpClient ImageHttp = CreateImageHttpClient();
    private static readonly string DiskCacheDir = InitDiskCacheDir();

    private static readonly object LruLock = new();
    private static readonly Dictionary<string, LinkedListNode<(string Key, BitmapImage Image)>> MemoryMap = new(StringComparer.Ordinal);
    private static readonly LinkedList<(string Key, BitmapImage Image)> MemoryLru = new();
    private static readonly ConcurrentDictionary<string, Task<BitmapImage?>> InFlight = new(StringComparer.Ordinal);

    public static readonly DependencyProperty SourceUrlProperty =
        DependencyProperty.RegisterAttached(
            "SourceUrl",
            typeof(string),
            typeof(AsyncImageHelper),
            new PropertyMetadata(null, OnSourceUrlChanged));

    public static readonly DependencyProperty DecodeWidthProperty =
        DependencyProperty.RegisterAttached(
            "DecodeWidth",
            typeof(int),
            typeof(AsyncImageHelper),
            new PropertyMetadata(420));

    public static string? GetSourceUrl(DependencyObject obj) => (string?)obj.GetValue(SourceUrlProperty);
    public static void SetSourceUrl(DependencyObject obj, string? value) => obj.SetValue(SourceUrlProperty, value);

    public static int GetDecodeWidth(DependencyObject obj) => (int)obj.GetValue(DecodeWidthProperty);
    public static void SetDecodeWidth(DependencyObject obj, int value) => obj.SetValue(DecodeWidthProperty, value);

    private static HttpClient CreateImageHttpClient()
    {
        var client = new HttpClient(new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            MaxConnectionsPerServer = 16
        })
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(BiliApiService.DefaultUserAgent);
        client.DefaultRequestHeaders.Referrer = new Uri("https://www.bilibili.com/");
        return client;
    }

    private static string InitDiskCacheDir()
    {
        var dir = Path.Combine(
            AppContext.GetData("BiliDesk.DataRoot") as string ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BiliDesk",
            "ImageCache");
        try
        {
            Directory.CreateDirectory(dir);
            _ = Task.Run(() => PruneDiskCacheIfNeeded(dir));
        }
        catch
        {
            // Ignore directory initialization errors
        }
        return dir;
    }

    private static void PruneDiskCacheIfNeeded(string dir)
    {
        try
        {
            var files = new DirectoryInfo(dir).GetFiles("*.img");
            if (files.Length <= 500) return;

            // Keep most recently accessed 350 thumbnails
            Array.Sort(files, (a, b) => b.LastAccessTimeUtc.CompareTo(a.LastAccessTimeUtc));
            for (int i = 350; i < files.Length; i++)
            {
                try { files[i].Delete(); } catch { }
            }
        }
        catch
        {
            // Non-critical housekeeping
        }
    }

    private static void OnSourceUrlChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Image image) return;
        var rawUrl = e.NewValue as string;
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            image.Source = null;
            return;
        }

        var url = NormalizeUrl(rawUrl);
        int decodeWidth = Math.Max(48, GetDecodeWidth(image));
        var cacheKey = $"{decodeWidth}|{url}";

        // Tier 1: Synchronous hit from Memory LRU (instant, zero flicker!)
        if (TryGetMemoryCache(cacheKey, out var cached))
        {
            image.Source = cached;
            return;
        }

        // Clear stale recycled image only when not already matched
        image.Source = null;
        _ = LoadAsync(image, rawUrl, url, decodeWidth, cacheKey);
    }

    private static async Task LoadAsync(Image image, string expectedRawUrl, string normalizedUrl, int decodeWidth, string cacheKey)
    {
        try
        {
            var task = InFlight.GetOrAdd(cacheKey, _ => FetchAndDecodeAsync(normalizedUrl, decodeWidth, cacheKey));
            BitmapImage? bmp;
            try
            {
                bmp = await task;
            }
            finally
            {
                InFlight.TryRemove(cacheKey, out _);
            }

            if (bmp is null) return;

            await image.Dispatcher.InvokeAsync(() =>
            {
                // Guard against recycled / rebound Image controls
                if (string.Equals(GetSourceUrl(image), expectedRawUrl, StringComparison.Ordinal))
                {
                    image.Source = bmp;
                }
            });
        }
        catch
        {
            // Ignore transient image decode/network failures
        }
    }

    private static async Task<BitmapImage?> FetchAndDecodeAsync(string url, int decodeWidth, string cacheKey)
    {
        if (TryGetMemoryCache(cacheKey, out var memHit))
        {
            return memHit;
        }

        var diskPath = GetDiskCachePath(url);
        byte[]? bytes = null;

        // Tier 2: Local Disk Cache
        if (File.Exists(diskPath))
        {
            try
            {
                bytes = await File.ReadAllBytesAsync(diskPath).ConfigureAwait(false);
            }
            catch
            {
                bytes = null;
            }
        }

        // Network fallback
        if (bytes is null || bytes.Length == 0)
        {
            try
            {
                bytes = await ImageHttp.GetByteArrayAsync(url).ConfigureAwait(false);
                if (bytes.Length > 0 && bytes.Length < 4 * 1024 * 1024)
                {
                    _ = Task.Run(() =>
                    {
                        try { File.WriteAllBytes(diskPath, bytes); } catch { }
                    });
                }
            }
            catch
            {
                return null;
            }
        }

        if (bytes.Length == 0) return null;

        // Decode & Freeze off the UI thread for buttery-smooth scrolling
        var bmp = await Task.Run(() => DecodeFrozenBitmap(bytes, decodeWidth)).ConfigureAwait(false);
        if (bmp is not null)
        {
            PutMemoryCache(cacheKey, bmp);
        }
        return bmp;
    }

    private static BitmapImage? DecodeFrozenBitmap(byte[] bytes, int decodeWidth)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.DecodePixelWidth = decodeWidth;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static bool TryGetMemoryCache(string key, out BitmapImage? image)
    {
        lock (LruLock)
        {
            if (MemoryMap.TryGetValue(key, out var node))
            {
                MemoryLru.Remove(node);
                MemoryLru.AddFirst(node);
                image = node.Value.Image;
                return true;
            }
        }
        image = null;
        return false;
    }

    private static void PutMemoryCache(string key, BitmapImage image)
    {
        lock (LruLock)
        {
            if (MemoryMap.TryGetValue(key, out var existing))
            {
                MemoryLru.Remove(existing);
                existing.Value = (key, image);
                MemoryLru.AddFirst(existing);
                return;
            }

            var node = new LinkedListNode<(string Key, BitmapImage Image)>((key, image));
            MemoryLru.AddFirst(node);
            MemoryMap[key] = node;

            while (MemoryMap.Count > MaxMemoryEntries && MemoryLru.Last is not null)
            {
                var tail = MemoryLru.Last;
                MemoryLru.RemoveLast();
                MemoryMap.Remove(tail.Value.Key);
            }
        }
    }

    private static string GetDiskCachePath(string url)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..24];
        return Path.Combine(DiskCacheDir, $"{hash}.img");
    }

    private static string NormalizeUrl(string url)
    {
        url = url.Trim();
        if (url.StartsWith("//")) return "https:" + url;
        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return "https://" + url[7..];
        return url;
    }
}
