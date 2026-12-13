using System.Security.Cryptography;
using System.Text;

namespace BiliDesk.Helpers;

public static class WbiSigner
{
    private static readonly int[] MixinKeyEncTab =
    [
        46, 47, 18, 2, 53, 8, 23, 32, 15, 50, 10, 31, 58, 3, 45, 35,
        27, 43, 5, 49, 33, 9, 42, 19, 29, 28, 14, 39, 12, 38, 41, 13,
        37, 48, 7, 16, 24, 55, 40, 61, 26, 17, 0, 1, 60, 51, 30, 4,
        22, 25, 54, 21, 56, 59, 6, 63, 57, 62, 11, 36, 20, 34, 44, 52
    ];

    public static string ExtractKeyFromUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return string.Empty;
        var lastSlash = url.LastIndexOf('/');
        var fileName = lastSlash >= 0 ? url[(lastSlash + 1)..] : url;
        var dotIndex = fileName.LastIndexOf('.');
        return dotIndex > 0 ? fileName[..dotIndex] : fileName;
    }

    public static string GetMixinKey(string imgKey, string subKey)
    {
        var raw = imgKey + subKey;
        if (raw.Length < 64) return string.Empty;

        var sb = new StringBuilder(32);
        for (int i = 0; i < 32; i++)
        {
            var idx = MixinKeyEncTab[i];
            if (idx < raw.Length)
            {
                sb.Append(raw[idx]);
            }
        }
        return sb.ToString();
    }

    public static string SignQuery(
        IDictionary<string, string> parameters,
        string imgKey,
        string subKey)
    {
        var mixinKey = GetMixinKey(imgKey, subKey);
        var sorted = new SortedDictionary<string, string>(parameters, StringComparer.Ordinal)
        {
            ["wts"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString()
        };

        var pairs = new List<string>(sorted.Count + 1);
        foreach (var kv in sorted)
        {
            var cleaned = FilterValue(kv.Value);
            pairs.Add($"{EscapeUpper(kv.Key)}={EscapeUpper(cleaned)}");
        }

        var query = string.Join("&", pairs);
        if (string.IsNullOrEmpty(mixinKey))
        {
            return query;
        }

        var hashBytes = MD5.HashData(Encoding.UTF8.GetBytes(query + mixinKey));
        var wRid = Convert.ToHexString(hashBytes).ToLowerInvariant();
        return $"{query}&w_rid={wRid}";
    }

    private static string FilterValue(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (ch is not ('!' or '\'' or '(' or ')' or '*'))
            {
                sb.Append(ch);
            }
        }
        return sb.ToString();
    }

    private static string EscapeUpper(string value)
    {
        // Uri.EscapeDataString encodes UTF-8 bytes with uppercase %XX and space as %20.
        return Uri.EscapeDataString(value);
    }
}
