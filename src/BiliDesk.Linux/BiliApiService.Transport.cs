namespace BiliDesk.Services;

public sealed partial class BiliApiService
{
    // A replaceable transport lets the Linux IPC tests exercise account
    // actions without a real account or any outgoing HTTP connections.
    internal BiliApiService(HttpMessageHandler transport)
    {
        _http = new HttpClient(transport);
        _redirectHttp = _http;
    }
}
