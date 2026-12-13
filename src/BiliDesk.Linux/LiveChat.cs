using BiliDesk.Services;

namespace BiliDesk.Linux;

// A room owns its own socket and pending messages. Navigating while the
// host lookup is running must not reconnect the room the user just left.
internal sealed class LiveChat(BiliApiService api) : IDisposable
{
    private readonly object gate = new();
    private readonly Queue<object> messages = new();
    private BiliLiveDanmakuClient? client;
    private long room;
    private int generation;
    private bool disposed;

    public async Task StartAsync(long roomId, CancellationToken ct)
    {
        int current;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            Reset();
            room = roomId;
            current = generation;
        }

        var host = await api.GetLiveDanmuInfoAsync(roomId, ct);
        ct.ThrowIfCancellationRequested();
        if (host is null) throw new InvalidOperationException("无法获取直播弹幕服务器");

        var history = await api.GetLiveDanmuHistoryAsync(roomId, ct);
        ct.ThrowIfCancellationRequested();
        foreach (var h in history.TakeLast(20))
        {
            Enqueue(current, h);
        }

        var uid = long.TryParse(api.GetCookieValue("DedeUserID"), out var mid) ? mid : 0;
        var socket = new BiliLiveDanmakuClient();
        socket.MessageReceived += message => Enqueue(current, message);
        socket.WatchedTextUpdated += text => Enqueue(current, new { isSystem = true, watchedText = text });
        socket.ConnectionStateChanged += state => Enqueue(current, new { isSystem = true, connectionState = state });
        try
        {
            await socket.ConnectAsync(
                roomId,
                uid,
                api.GetCookieValue("buvid3") ?? "",
                host,
                refreshCt => api.GetLiveDanmuInfoAsync(roomId, refreshCt));
            lock (gate)
            {
                if (current == generation && !ct.IsCancellationRequested)
                {
                    client = socket;
                    return;
                }
            }
        }
        catch
        {
            socket.Dispose();
            throw;
        }
        socket.Dispose();
    }

    private void Enqueue(int current, object message)
    {
        lock (gate)
        {
            if (current != generation) return;
            if (messages.Count == 240) messages.Dequeue();
            messages.Enqueue(message);
        }
    }

    public object[] Read(long? roomId)
    {
        lock (gate)
        {
            if (roomId.HasValue && roomId != room) return [];
            var batch = messages.ToArray();
            messages.Clear();
            return batch;
        }
    }

    public void Stop(long? roomId = null)
    {
        lock (gate)
        {
            if (!roomId.HasValue || roomId == room) Reset();
        }
    }

    private void Reset()
    {
        generation++;
        room = 0;
        messages.Clear();
        client?.Dispose();
        client = null;
    }

    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            Reset();
        }
    }
}
