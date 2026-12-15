namespace BiliDesk.ViewModels;

public abstract record NavigationEntry;
public sealed record BrowseEntry(string Section, string? Tab = null, string Keyword = "", long Mid = 0, int Filter = 0) : NavigationEntry;
public sealed record SeriesEntry(long? SeasonId, long? EpId) : NavigationEntry;
public sealed record LiveEntry(long RoomId) : NavigationEntry;
public sealed record VideoEntry(string Bvid, long? Cid, int? Page = null) : NavigationEntry
{
    public bool SameVideo(VideoEntry other) => string.Equals(Bvid, other.Bvid, StringComparison.OrdinalIgnoreCase);
}

// Keep just the route and its display name, never player controls or streams.
public sealed class NavigationHistory
{
    private readonly record struct Step(NavigationEntry Entry, string Title);
    private readonly List<Step> _back = [];
    // Normally a single step. Collapsing the player groups consecutive media
    // so Forward can resume the last one without loading the intervening videos.
    private readonly List<List<Step>> _forward = [];

    public bool CanGoBack => _back.Count > 0;
    public bool CanGoForward => _forward.Count > 0;
    public string? BackTitle => CanGoBack ? _back[^1].Title : null;
    public string? ForwardTitle => CanGoForward ? _forward[^1][^1].Title : null;
    private NavigationEntry? ForwardTarget => CanGoForward ? _forward[^1][^1].Entry : null;

    public void Visit(NavigationEntry current, NavigationEntry next, string title = "")
    {
        if (current == next || current is VideoEntry a && next is VideoEntry b && a.SameVideo(b)) return;
        if (current is BrowseEntry && next is not BrowseEntry && next == ForwardTarget)
        {
            Forward(current, title);
            return;
        }
        Push(_back, new Step(current, title));
        _forward.Clear();
    }

    public NavigationEntry? Back(NavigationEntry current, string title = "")
    {
        if (!CanGoBack) return null;
        Push(_forward, [new Step(current, title)]);
        return Pop(_back).Entry;
    }

    public NavigationEntry? Forward(NavigationEntry current, string title = "")
    {
        if (!CanGoForward) return null;
        var group = Pop(_forward);
        Push(_back, new Step(current, title));
        var target = Pop(group);
        foreach (var step in group) Push(_back, step);
        return target.Entry;
    }

    public BrowseEntry Collapse(NavigationEntry current, string title)
    {
        var start = _back.FindLastIndex(s => s.Entry is BrowseEntry) + 1;
        var group = _back.GetRange(start, _back.Count - start);
        _back.RemoveRange(start, group.Count);
        group.Add(new Step(current, title));
        Push(_forward, group);
        return CanGoBack ? (BrowseEntry)Pop(_back).Entry : new BrowseEntry("home");
    }

    // Auto-advance in a corner preview stays on the browsing page. Preserve
    // the prior video, but only update the current step when changing parts.
    public void UpdatePreview(NavigationEntry? previous, NavigationEntry current, string title)
    {
        if (previous == null || previous != ForwardTarget) return;
        var group = _forward[^1];
        var step = new Step(current, title);
        if (previous == current || previous is VideoEntry a && current is VideoEntry b && a.SameVideo(b))
            group[^1] = step;
        else
        {
            // A new video starts a fresh branch, just like advancing in the foreground.
            _forward.RemoveRange(0, _forward.Count - 1);
            Push(group, step);
        }
    }

    private static T Pop<T>(List<T> entries)
    {
        var last = entries[^1];
        entries.RemoveAt(entries.Count - 1);
        return last;
    }

    private static void Push<T>(List<T> entries, T entry)
    {
        entries.Add(entry);
        if (entries.Count > 100) entries.RemoveAt(0);
    }
}
