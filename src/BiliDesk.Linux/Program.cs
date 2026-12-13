using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using BiliDesk.Linux;
using BiliDesk.Models;
using BiliDesk.Services;
using QRCoder;

// JSON lines over private stdin/stdout. No account or RPC endpoints on the media port.
Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new IdConverter() } };
void Send(object message) => Console.WriteLine(JsonSerializer.Serialize(message, json));

using var api = new BiliApiService();
using var media = new LocalMediaServer { DesktopToken = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)) };
using var desk = new DeskApi(api, media);
var store = new CredentialStore(session => Send(new { save = session }));
var auth = new ExternalAuthService(api, store, media);
auth.AuthSucceeded += user => Send(new { login = user });
media.Start();
Send(new { origin = media.BaseUrl, token = media.DesktopToken });

while (Console.ReadLine() is { } line)
{
    var request = JsonSerializer.Deserialize<Request>(line, json)!;
    _ = Dispatch(request);
}

async Task Dispatch(Request request)
{
    var (id, method, args) = request;
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(80));
    var ct = timeout.Token;
    try
    {
        object? result;
        switch (method)
        {
            case "Defaults":
                result = new AppSettings();
                break;
            case "Restore":
                api.ApplySession(args.Deserialize<BiliSession>(json));
                result = true;
                break;
            case "GetNav":
                result = await api.GetNavAsync(ct);
                break;
            case "Logout":
                auth.CancelPendingAuth();
                api.ClearCookies();
                result = true;
                break;
            case "BeginExtension":
                auth.BeginExternalBrowserLogin();
                result = auth.CallbackPort;
                break;
            case "CancelExtension":
                auth.CancelPendingAuth();
                result = true;
                break;
            case "ManualLogin":
            case "OfficialSession":
                var (ok, message, nav) = method == "ManualLogin"
                    ? await auth.ImportRawCookieHeaderAsync(args.GetProperty("cookie").GetString()!, ct)
                    : await auth.ValidateAndPersistCookiesAsync(args.Deserialize<Dictionary<string, string>>()!, null, ct);
                if (!ok) throw new InvalidOperationException(message);
                result = nav;
                break;
            case "GenerateQrCode":
                var qr = await api.GenerateQrCodeAsync(ct) ?? throw new InvalidOperationException("二维码获取失败");
                using (var generator = new QRCodeGenerator())
                using (var data = generator.CreateQrCode(qr.Url, QRCodeGenerator.ECCLevel.Q))
                using (var png = new PngByteQRCode(data))
                    result = new { image = "data:image/png;base64," + Convert.ToBase64String(png.GetGraphic(8)), qr.QrCodeKey };
                break;
            case "PollQrCode":
                var poll = await api.PollQrCodeAsync(args.GetProperty("qrcodeKey").GetString()!, ct);
                if (poll.State == QrPollState.Success)
                {
                    if (!(await api.GetNavAsync(ct)).IsLogin) throw new InvalidOperationException("登录未完成，请重试");
                    store.SaveSession(api.ExportSession(poll.RefreshToken));
                }
                result = new { poll.State, poll.Message };
                break;
            default:
                result = await desk.InvokeAsync(method, args, ct);
                break;
        }
        Send(new { id, result });
    }
    catch (Exception ex)
    {
        string error = ex switch
        {
            OperationCanceledException => "网络请求超时，请重试",
            HttpRequestException http => $"网络请求失败 {http.StatusCode}，请检查连接",
            JsonException => "返回的数据格式异常",
            _ => ex.Message
        };
        Send(new { id, error });
    }
}

internal record Request(int Id, string Method, JsonElement Args);

// Comment IDs and media identifiers can exceed Number.MAX_SAFE_INTEGER.
internal sealed class IdConverter : JsonConverter<long>
{
    public override long Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        => reader.TokenType == JsonTokenType.Number ? reader.GetInt64() : long.Parse(reader.GetString()!, CultureInfo.InvariantCulture);
    public override void Write(Utf8JsonWriter writer, long value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
}
