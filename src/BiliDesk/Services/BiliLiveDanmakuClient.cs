using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using BiliDesk.Models;

namespace BiliDesk.Services;

/// <summary>
/// Native .NET 9 ClientWebSocket implementation of Bilibili Live Danmaku binary protocol.
/// Supports protover 0 (raw JSON), 2 (Zlib), and 3 (Brotli) with 30-second heartbeats.
/// </summary>
public sealed class BiliLiveDanmakuClient : IDisposable
{
    private const int HeaderSize = 16;
    private const int OpHeartbeat = 2;
    private const int OpCommand = 5;
    private const int OpAuth = 7;

    private CancellationTokenSource? _cts;
    private ClientWebSocket? _ws;

    public event Action<LiveChatMessage>? MessageReceived;
    public event Action<string>? WatchedTextUpdated;

    public async Task ConnectAsync(long roomId, long uid, string buvid, LiveDanmuHostInfo hostInfo)
    {
        await DisconnectAsync();

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        _ = Task.Run(() => RunLoopAsync(roomId, uid, buvid, hostInfo, ct), ct);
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
                    await oldWs.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
                }
            }
            catch { }
            finally
            {
                oldWs.Dispose();
            }
        }
    }

    private async Task RunLoopAsync(long roomId, long uid, string buvid, LiveDanmuHostInfo hostInfo, CancellationToken ct)
    {
        foreach (var (host, port) in hostInfo.Hosts)
        {
            if (ct.IsCancellationRequested) return;
            using var ws = new ClientWebSocket();
            _ws = ws;
            ws.Options.SetRequestHeader("Origin", "https://live.bilibili.com");
            ws.Options.SetRequestHeader("User-Agent", BiliApiService.DefaultUserAgent);

            try
            {
                var uri = new Uri($"wss://{host}:{port}/sub");
                await ws.ConnectAsync(uri, ct);

                var authPayload = JsonSerializer.Serialize(new
                {
                    uid,
                    roomid = roomId,
                    protover = 3,
                    buvid = buvid ?? string.Empty,
                    platform = "web",
                    type = 2,
                    key = hostInfo.Token
                });

                await SendPacketAsync(ws, OpAuth, Encoding.UTF8.GetBytes(authPayload), ct);
                MessageReceived?.Invoke(new LiveChatMessage
                {
                    IsSystem = true,
                    Content = "已连接直播间实时弹幕服务器"
                });

                var heartbeatTask = HeartbeatLoopAsync(ws, ct);
                await ReceiveLoopAsync(ws, ct);
                await heartbeatTask;
                return;
            }
            catch (OperationCanceledException)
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

        if (!ct.IsCancellationRequested)
        {
            MessageReceived?.Invoke(new LiveChatMessage
            {
                IsSystem = true,
                Content = "实时弹幕连接已断开（不影响观看直播画面）"
            });
        }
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
                ProcessPacketStream(frameStream.GetBuffer().AsSpan(0, (int)frameStream.Length));
            }
        }
    }

    private void ProcessPacketStream(ReadOnlySpan<byte> data)
    {
        int offset = 0;
        while (offset + HeaderSize <= data.Length)
        {
            int packetLen = (int)BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset, 4));
            int headerLen = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset + 4, 2));
            int protoVer = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset + 6, 2));
            int operation = (int)BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset + 8, 4));

            if (packetLen < HeaderSize || headerLen < HeaderSize || offset + packetLen > data.Length)
                break;

            var body = data.Slice(offset + headerLen, packetLen - headerLen);
            if (operation == OpCommand)
            {
                if (protoVer == 0)
                {
                    HandleCommandJson(body);
                }
                else if (protoVer == 2)
                {
                    var inflated = DecompressZlib(body);
                    if (inflated.Length > 0) ProcessPacketStream(inflated);
                }
                else if (protoVer == 3)
                {
                    var inflated = DecompressBrotli(body);
                    if (inflated.Length > 0) ProcessPacketStream(inflated);
                }
            }

            offset += packetLen;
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
                if (info[2].ValueKind == JsonValueKind.Array && info[2].GetArrayLength() >= 2)
                {
                    userName = info[2][1].GetString() ?? string.Empty;
                }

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
                    medalName = info[3][1].GetString() ?? string.Empty;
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
            else if (cmd == "SUPER_CHAT_MESSAGE" && root.TryGetProperty("data", out var scData) && scData.ValueKind == JsonValueKind.Object)
            {
                var msg = scData.TryGetProperty("message", out var m) ? m.GetString() ?? string.Empty : string.Empty;
                var price = scData.TryGetProperty("price", out var p) && p.TryGetInt32(out var pv) ? pv : 0;
                var uname = scData.TryGetProperty("user_info", out var ui) && ui.TryGetProperty("uname", out var u)
                    ? u.GetString() ?? string.Empty
                    : string.Empty;

                if (!string.IsNullOrWhiteSpace(msg))
                {
                    MessageReceived?.Invoke(new LiveChatMessage
                    {
                        UserName = uname,
                        Content = msg,
                        ColorHex = "#FBBF24",
                        IsSuperChat = true,
                        SuperChatPrice = price
                    });
                }
            }
            else if (cmd == "WATCHED_CHANGE" && root.TryGetProperty("data", out var wd) && wd.ValueKind == JsonValueKind.Object)
            {
                if (wd.TryGetProperty("text_small", out var ts) && ts.ValueKind == JsonValueKind.String)
                {
                    var label = ts.GetString();
                    if (!string.IsNullOrEmpty(label)) WatchedTextUpdated?.Invoke(label);
                }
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
