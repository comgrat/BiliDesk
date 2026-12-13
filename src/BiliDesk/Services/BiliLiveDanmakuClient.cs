using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using BiliDesk.Models;

namespace BiliDesk.Services;

/// <summary>
/// Native .NET ClientWebSocket implementation of Bilibili Live Danmaku binary protocol.
/// Supports protover 0/1 (raw JSON), 2 (Zlib), and 3 (Brotli) with OpAuthReply verification,
/// fast per-host failover (including port 443 fallback), 30-second heartbeats, and auto-reconnect.
/// </summary>
public sealed class BiliLiveDanmakuClient : IDisposable
{
    private const int HeaderSize = 16;
    private const int OpHeartbeat = 2;
    private const int OpHeartbeatReply = 3;
    private const int OpCommand = 5;
    private const int OpAuth = 7;
    private const int OpAuthReply = 8;

    private CancellationTokenSource? _cts;
    private ClientWebSocket? _ws;

    public event Action<LiveChatMessage>? MessageReceived;
    public event Action<string>? WatchedTextUpdated;
    public event Action<string>? ConnectionStateChanged;

    public async Task ConnectAsync(
        long roomId,
        long uid,
        string buvid,
        LiveDanmuHostInfo hostInfo,
        Func<CancellationToken, Task<LiveDanmuHostInfo?>>? refreshHostInfo = null)
    {
        await DisconnectAsync();

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _ = Task.Run(() => RunLoopAsync(roomId, uid, buvid, hostInfo, refreshHostInfo, ct), ct);
    }

    public async Task DisconnectAsync()
    {
        var oldCts = _cts;
        _cts = null;
        if (oldCts is not null)
        {
            oldCts.Cancel();
            oldCts.Dispose();
        }

        var oldWs = _ws;
        _ws = null;
        if (oldWs is not null)
        {
            try
            {
                if (oldWs.State == WebSocketState.Open)
                {
                    using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                    await oldWs.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", closeCts.Token);
                }
            }
            catch { }
            finally
            {
                oldWs.Dispose();
            }
        }
    }

    private async Task RunLoopAsync(
        long roomId,
        long uid,
        string buvid,
        LiveDanmuHostInfo initialHostInfo,
        Func<CancellationToken, Task<LiveDanmuHostInfo?>>? refreshHostInfo,
        CancellationToken ct)
    {
        var currentHostInfo = initialHostInfo;
        const int maxReconnectRounds = 4;

        for (int round = 0; round <= maxReconnectRounds && !ct.IsCancellationRequested; round++)
        {
            ConnectionStateChanged?.Invoke(round == 0 ? "connecting" : "reconnecting");

            if (round > 0)
            {
                var delaySec = Math.Min(8, round * 2);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(delaySec), ct);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                if (refreshHostInfo is not null)
                {
                    try
                    {
                        var refreshed = await refreshHostInfo(ct);
                        if (refreshed is not null && refreshed.Hosts.Count > 0)
                        {
                            currentHostInfo = refreshed;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    catch
                    {
                        // Keep existing host list
                    }
                }
            }

            var hosts = currentHostInfo.Hosts.Count > 0
                ? currentHostInfo.Hosts
                : [("broadcastlv.chat.bilibili.com", 443)];

            bool everAuthenticatedThisRound = false;

            foreach (var (host, port) in hosts)
            {
                if (ct.IsCancellationRequested) return;
                using var ws = new ClientWebSocket();
                _ws = ws;
                ws.Options.SetRequestHeader("Origin", "https://live.bilibili.com");
                ws.Options.SetRequestHeader("User-Agent", BiliApiService.DefaultUserAgent);

                using var connCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                try
                {
                    var uri = new Uri($"wss://{host}:{port}/sub");
                    using (var connectTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        connectTimeoutCts.CancelAfter(TimeSpan.FromSeconds(6));
                        await ws.ConnectAsync(uri, connectTimeoutCts.Token);
                    }

                    var authPayload = JsonSerializer.Serialize(new
                    {
                        uid,
                        roomid = roomId,
                        protover = 3,
                        buvid = buvid ?? string.Empty,
                        platform = "web",
                        type = 2,
                        key = currentHostInfo.Token ?? string.Empty
                    });

                    await SendPacketAsync(ws, OpAuth, Encoding.UTF8.GetBytes(authPayload), connCts.Token);

                    bool authenticated = false;
                    using (var authTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        authTimeoutCts.CancelAfter(TimeSpan.FromSeconds(8));
                        authenticated = await WaitForAuthReplyAsync(ws, authTimeoutCts.Token);
                    }

                    if (!authenticated)
                    {
                        continue;
                    }

                    everAuthenticatedThisRound = true;
                    ConnectionStateChanged?.Invoke("connected");
                    MessageReceived?.Invoke(new LiveChatMessage
                    {
                        IsSystem = true,
                        Content = round == 0 ? "已连接实时弹幕聊天室" : "实时弹幕聊天室已重新连接"
                    });

                    var heartbeatTask = HeartbeatLoopAsync(ws, connCts.Token);
                    try
                    {
                        await ReceiveLoopAsync(ws, connCts.Token);
                    }
                    finally
                    {
                        connCts.Cancel();
                        try { await heartbeatTask; } catch { }
                    }

                    // Connection dropped after succeeding; break inner host loop to trigger clean reconnect round
                    break;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch
                {
                    // Try next host in host_list
                }
                finally
                {
                    if (ReferenceEquals(_ws, ws)) _ws = null;
                }
            }

            if (ct.IsCancellationRequested) return;

            if (everAuthenticatedThisRound && round < maxReconnectRounds)
            {
                MessageReceived?.Invoke(new LiveChatMessage
                {
                    IsSystem = true,
                    Content = "弹幕连接中断，正在自动重连..."
                });
            }
        }

        if (!ct.IsCancellationRequested)
        {
            ConnectionStateChanged?.Invoke("disconnected");
            MessageReceived?.Invoke(new LiveChatMessage
            {
                IsSystem = true,
                Content = "实时弹幕连接已断开，可点击右上角「重连」恢复"
            });
        }
    }

    private async Task<bool> WaitForAuthReplyAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[16384];
        using var frameStream = new MemoryStream();

        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            frameStream.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close) return false;
                frameStream.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            if (result.MessageType != WebSocketMessageType.Binary || frameStream.Length < HeaderSize)
            {
                continue;
            }

            var span = frameStream.GetBuffer().AsSpan(0, (int)frameStream.Length);
            int? authCode = null;
            ProcessPacketStream(span, ref authCode);
            if (authCode.HasValue)
            {
                return authCode.Value == 0;
            }
        }

        return false;
    }

    private static async Task HeartbeatLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var body = Encoding.UTF8.GetBytes("[object Object]");
        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            try
            {
                await SendPacketAsync(ws, OpHeartbeat, body, ct);
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
            catch
            {
                break;
            }
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[65536];
        using var frameStream = new MemoryStream();

        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            frameStream.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close) return;
                frameStream.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            if (result.MessageType == WebSocketMessageType.Binary && frameStream.Length >= HeaderSize)
            {
                int? ignoredAuthCode = null;
                ProcessPacketStream(frameStream.GetBuffer().AsSpan(0, (int)frameStream.Length), ref ignoredAuthCode);
            }
        }
    }

    private void ProcessPacketStream(ReadOnlySpan<byte> data, ref int? authReplyCode)
    {
        int offset = 0;
        while (offset + HeaderSize <= data.Length)
        {
            int packetLen = (int)BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset, 4));
            int headerLen = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset + 4, 2));
            int protoVer = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset + 6, 2));
            int operation = (int)BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset + 8, 4));

            if (packetLen < HeaderSize || headerLen < HeaderSize || headerLen > packetLen || offset + packetLen > data.Length)
                break;

            var body = data.Slice(offset + headerLen, packetLen - headerLen);
            if (operation == OpAuthReply)
            {
                authReplyCode = ParseAuthReplyCode(body);
            }
            else if (operation == OpCommand)
            {
                if (protoVer is 0 or 1)
                {
                    HandleCommandJson(body);
                }
                else if (protoVer == 2)
                {
                    var inflated = DecompressZlib(body);
                    if (inflated.Length > 0) ProcessPacketStream(inflated, ref authReplyCode);
                }
                else if (protoVer == 3)
                {
                    var inflated = DecompressBrotli(body);
                    if (inflated.Length > 0) ProcessPacketStream(inflated, ref authReplyCode);
                }
            }
            else if (operation == OpHeartbeatReply)
            {
                // Valid keepalive reply
            }

            offset += packetLen;
        }
    }

    private static int ParseAuthReplyCode(ReadOnlySpan<byte> utf8Json)
    {
        if (utf8Json.IsEmpty) return 0;
        try
        {
            using var doc = JsonDocument.Parse(utf8Json.ToArray());
            if (doc.RootElement.TryGetProperty("code", out var codeProp) && codeProp.TryGetInt32(out var code))
            {
                return code;
            }
            return 0;
        }
        catch
        {
            return -1;
        }
    }

    private void HandleCommandJson(ReadOnlySpan<byte> utf8Json)
    {
        try
        {
            using var doc = JsonDocument.Parse(utf8Json.ToArray());
            var root = doc.RootElement;
            if (!root.TryGetProperty("cmd", out var cmdProp) || cmdProp.ValueKind != JsonValueKind.String)
                return;

            var cmd = cmdProp.GetString() ?? string.Empty;

            if (cmd.StartsWith("DANMU_MSG", StringComparison.Ordinal))
            {
                if (!root.TryGetProperty("info", out var info) || info.ValueKind != JsonValueKind.Array || info.GetArrayLength() < 3)
                    return;

                var text = info[1].ValueKind == JsonValueKind.String ? info[1].GetString() ?? string.Empty : string.Empty;
                if (string.IsNullOrWhiteSpace(text)) return;

                string userName = string.Empty;
                if (info[2].ValueKind == JsonValueKind.Array && info[2].GetArrayLength() >= 2 && info[2][1].ValueKind == JsonValueKind.String)
                {
                    userName = info[2][1].GetString() ?? string.Empty;
                }
                if (string.IsNullOrWhiteSpace(userName)) userName = "观众";

                uint color = 0xFFFFFF;
                if (info[0].ValueKind == JsonValueKind.Array && info[0].GetArrayLength() >= 4 && info[0][3].TryGetUInt32(out var c))
                {
                    color = c == 0 ? 0xFFFFFF : c;
                }

                string medalName = string.Empty;
                int medalLevel = 0;
                if (info.GetArrayLength() >= 4 && info[3].ValueKind == JsonValueKind.Array && info[3].GetArrayLength() >= 2)
                {
                    if (info[3][0].TryGetInt32(out var ml)) medalLevel = ml;
                    if (info[3][1].ValueKind == JsonValueKind.String) medalName = info[3][1].GetString() ?? string.Empty;
                }

                MessageReceived?.Invoke(new LiveChatMessage
                {
                    UserName = userName,
                    Content = text,
                    ColorHex = $"#{color & 0xFFFFFF:X6}",
                    MedalName = medalName,
                    MedalLevel = medalLevel
                });
            }
            else if ((cmd == "SUPER_CHAT_MESSAGE" || cmd == "SUPER_CHAT_MESSAGE_JPN")
                     && root.TryGetProperty("data", out var scData) && scData.ValueKind == JsonValueKind.Object)
            {
                var msg = scData.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() ?? string.Empty : string.Empty;
                var price = scData.TryGetProperty("price", out var p) && p.TryGetInt32(out var pv) ? pv : 0;
                var uname = scData.TryGetProperty("user_info", out var ui) && ui.ValueKind == JsonValueKind.Object
                            && ui.TryGetProperty("uname", out var u) && u.ValueKind == JsonValueKind.String
                    ? u.GetString() ?? string.Empty
                    : string.Empty;

                if (!string.IsNullOrWhiteSpace(msg))
                {
                    MessageReceived?.Invoke(new LiveChatMessage
                    {
                        UserName = string.IsNullOrWhiteSpace(uname) ? "观众" : uname,
                        Content = msg,
                        ColorHex = "#FBBF24",
                        IsSuperChat = true,
                        SuperChatPrice = price
                    });
                }
            }
            else if (cmd == "WATCHED_CHANGE" && root.TryGetProperty("data", out var wd) && wd.ValueKind == JsonValueKind.Object)
            {
                string? label = null;
                if (wd.TryGetProperty("text_large", out var tl) && tl.ValueKind == JsonValueKind.String)
                {
                    label = tl.GetString();
                }
                if (string.IsNullOrEmpty(label) && wd.TryGetProperty("text_small", out var ts) && ts.ValueKind == JsonValueKind.String)
                {
                    label = ts.GetString();
                }
                if (!string.IsNullOrEmpty(label)) WatchedTextUpdated?.Invoke(label);
            }
        }
        catch
        {
            // Ignore malformed individual messages
        }
    }

    private static async Task SendPacketAsync(ClientWebSocket ws, int operation, byte[] body, CancellationToken ct)
    {
        var packet = new byte[HeaderSize + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(0, 4), (uint)packet.Length);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(4, 2), HeaderSize);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(6, 2), 1);
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(8, 4), (uint)operation);
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(12, 4), 1);
        Buffer.BlockCopy(body, 0, packet, HeaderSize, body.Length);

        await ws.SendAsync(packet, WebSocketMessageType.Binary, true, ct);
    }

    private static byte[] DecompressZlib(ReadOnlySpan<byte> compressed)
    {
        try
        {
            using var input = new MemoryStream(compressed.ToArray());
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            zlib.CopyTo(output);
            return output.ToArray();
        }
        catch
        {
            return [];
        }
    }

    private static byte[] DecompressBrotli(ReadOnlySpan<byte> compressed)
    {
        try
        {
            using var input = new MemoryStream(compressed.ToArray());
            using var br = new BrotliStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            br.CopyTo(output);
            return output.ToArray();
        }
        catch
        {
            return [];
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _ws?.Dispose();
    }
}
