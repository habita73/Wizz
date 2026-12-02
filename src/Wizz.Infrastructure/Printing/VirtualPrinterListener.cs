namespace Wizz.Infrastructure.Printing;

using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;

/// <summary>
/// مستمع TCP محلي يستقبل بيانات RAW المُرسلة إلى منفذ الطابعة الشبكية الافتراضية
/// (الافتراضي 127.0.0.1:9100، وهو المنفذ القياسي لطابعات الإيصالات الحرارية على الشبكة)
/// ويحفظ ما يستقبله في مخزن الذاكرة للعرض داخل Wizz.
/// لا يفتح المنفذ على الشبكة الخارجية، ولا يتصل بأي جهاز أو خدمة سحابية.
/// </summary>
public sealed class VirtualPrinterListener
{
    private const int MaxJobBytes = 1_048_576;
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);

    private readonly VirtualPrintStore _store;
    private readonly IPAddress _address;
    private readonly int _port;
    private readonly ILogger<VirtualPrinterListener> _logger;

    private CancellationTokenSource? _cts;
    private TcpListener? _listener;
    private Task? _loop;

    public VirtualPrinterListener(
        VirtualPrintStore store,
        string host,
        int port,
        ILogger<VirtualPrinterListener> logger)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(logger);

        _store = store;
        _address = string.IsNullOrWhiteSpace(host) || !IPAddress.TryParse(host, out var parsed)
            ? IPAddress.Loopback
            : parsed;
        _port = port > 0 && port <= 65535 ? port : 9100;
        _logger = logger;
    }

    /// <summary>عنوان الاستماع الفعلي.</summary>
    public string Endpoint => $"{_address}:{_port}";

    /// <summary>هل المستمع يعمل الآن؟</summary>
    public bool IsListening { get; private set; }

    /// <summary>يبدأ الاستماع في الخلفية.</summary>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var listener = new TcpListener(_address, _port);
            listener.Start();
            _listener = listener;
            IsListening = true;
            _loop = Task.Run(() => ListenAsync(listener, _cts.Token), CancellationToken.None);
        }
        catch (Exception ex)
        {
            // منفذ مشغول أو صلاحية مفقودة: لا يُفشل ذلك تشغيل التطبيق نفسه.
            _logger.LogWarning(ex, "تعذّر فتح {Endpoint}. المستمع غير نشط.", Endpoint);
            IsListening = false;
        }

        return Task.CompletedTask;
    }

    /// <summary>يوقف الاستماع ويحرر المنفذ.</summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_cts is null)
        {
            return;
        }

        _cts.Cancel();
        _listener?.Stop();

        if (_loop is not null)
        {
            try
            {
                await _loop.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // إيقاف متوقع.
            }
        }

        _cts.Dispose();
        _cts = null;
        _listener = null;
        _loop = null;
        IsListening = false;
    }

    private async Task ListenAsync(TcpListener listener, CancellationToken stoppingToken)
    {
        try
        {
            _logger.LogInformation("مستمع الطابعة الافتراضية يعمل على {Endpoint}.", Endpoint);

            while (!stoppingToken.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (SocketException ex)
                {
                    _logger.LogWarning(ex, "تعذّر قبول اتصال على {Endpoint}.", Endpoint);
                    continue;
                }

                _ = Task.Run(() => HandleClientAsync(client, stoppingToken), CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "تعذّر تشغيل مستمع الطابعة الافتراضية على {Endpoint}.", Endpoint);
        }
        finally
        {
            listener.Stop();
            IsListening = false;
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken stoppingToken)
    {
        using (client)
        {
            try
            {
                using var stream = client.GetStream();
                using var payload = new MemoryStream();
                var chunk = new byte[8192];

                while (payload.Length < MaxJobBytes)
                {
                    using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    readTimeout.CancelAfter(ReadTimeout);

                    int read;
                    try
                    {
                        read = await stream.ReadAsync(chunk, readTimeout.Token);
                    }
                    catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                    {
                        // سكون الطرف المرسِل: نعتبر ما وصل مهمة كاملة.
                        break;
                    }

                    if (read <= 0)
                    {
                        break;
                    }

                    payload.Write(chunk, 0, read);
                }

                if (payload.Length == 0)
                {
                    return;
                }

                var bytes = payload.ToArray();
                var source = client.Client.RemoteEndPoint?.ToString() ?? "محلي";
                _store.Add(new CapturedPrintJob(
                    Guid.NewGuid(),
                    DateTimeOffset.Now,
                    source,
                    bytes.Length,
                    DecodeUtf8OrLatin1(bytes)));

                _logger.LogInformation(
                    "استقبل المستمع إيصالًا من {Source} بحجم {Bytes} بايت.",
                    source,
                    bytes.Length);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "تعذّت قراءة مهمة الطباعة الواردة.");
            }
        }
    }

    /// <summary>يفك ترميز UTF-8 صارمًا، ويعود إلى Latin1 حتى لا تُفقد أي بايتات.</summary>
    public static string DecodeUtf8OrLatin1(byte[] bytes)
    {
        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }
}
