namespace Wizz.Infrastructure.Printing;

using System.Net.Sockets;

/// <summary>
/// يرسل بايتات RAW إلى طابعة شبكية عبر TCP. المنفذ الافتراضي 9100 هو المنفذ القياسي
/// الذي تستقبل عليه طابعات الإيصالات الحرارية أوامر الطباعة الخام. يُستخدم هنا محليًا
/// لمحاكاة تلك الطابعة داخل Wizz، بلا اتصال بأي جهاز فعلي أو خدمة خارجية.
/// </summary>
public sealed class ThermalNetworkSender
{
    private readonly string _host;
    private readonly int _port;
    private readonly int _timeoutMs;

    public ThermalNetworkSender(string host, int port, int timeoutMs = 3000)
    {
        _host = string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host.Trim();
        _port = port > 0 && port <= 65535 ? port : 9100;
        _timeoutMs = timeoutMs > 0 ? timeoutMs : 3000;
    }

    /// <summary>الوجهة التي تُرسل إليها البيانات.</summary>
    public string Endpoint => $"{_host}:{_port}";

    /// <summary>يرسل البايتات كما هي، ويعيد false إذا لم يكن المستمع متاحًا.</summary>
    public async Task<bool> SendAsync(byte[] data, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(data);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_timeoutMs);

        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(_host, _port, timeout.Token);
            using var stream = client.GetStream();
            await stream.WriteAsync(data, timeout.Token);
            await stream.FlushAsync(timeout.Token);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
