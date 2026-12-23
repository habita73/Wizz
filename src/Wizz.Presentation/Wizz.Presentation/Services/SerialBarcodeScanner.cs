namespace Wizz.Presentation.Services;

using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Wizz.Application.Devices;

/// <summary>
/// قارئ باركود خارجي: منفذ تسلسلي COM (USB-Serial أو Bluetooth SPP) و/أو مستقبل TCP
/// لتطبيق الهاتف عبر إضافة النقل الخارجية. يعمل فقط عندما تسمح إعدادات قارئ الباركود
/// بذلك ويوجد منفذ مضبوط واحد على الأقل.
/// </summary>
public interface ISerialBarcodeScanner
{
    /// <summary>يُرفع عند اكتمال قراءة باركود من أي قناة مفعّلة.</summary>
    event Action<string>? BarcodeScanned;

    /// <summary>هل هناك قناة إدخال خارجية مفعّلة؟</summary>
    bool IsEnabled { get; }

    /// <summary>اسم الجهاز/القناة للعرض.</summary>
    string DeviceName { get; }

    /// <summary>هل مستقبل TCP يعمل الآن؟</summary>
    bool IsTcpListening { get; }

    /// <summary>عدد عملاء TCP المتصلين حاليًا.</summary>
    int ConnectedClients { get; }

    /// <summary>هل منفذ COM/Bluetooth SPP مفتوح الآن؟</summary>
    bool IsSerialOpen { get; }

    /// <summary>آخر خطأ في قناة خارجية (COM أو TCP) دون أسرار.</summary>
    string? LastError { get; }

    /// <summary>آخر رمز استُقبل من القارئ الخارجي (للعرض في الإعدادات).</summary>
    string? LastScanCode { get; }

    /// <summary>وقت آخر قراءة خارجية.</summary>
    DateTimeOffset? LastScanAt { get; }
}

/// <summary>
/// يقرأ الباركود من منفذ COM ومن TCP حسب إعدادات <see cref="BarcodeReaderSettingsStore"/>
/// ويعيد تشغيل القنوات تلقائيًا عند حفظ إعدادات جديدة. يدعم الفصل بـ CR/LF أو بمهلة سكون قصيرة.
/// </summary>
public sealed class SerialBarcodeScanner : ISerialBarcodeScanner, IHostedService, IDisposable
{
    private const int TcpIdleFlushMs = 250;

    private readonly BarcodeReaderSettingsStore _settingsStore;
    private readonly ILogger<SerialBarcodeScanner>? _logger;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly object _gate = new();
    private readonly object _dedupeGate = new();
    private readonly List<TcpClient> _clients = new();

    private CancellationTokenSource? _runCts;
    private List<Task> _loops = new();
    private SerialPort? _activePort;
    private TcpListener? _tcpListener;
    private bool _started;
    private bool _disposed;
    private bool _serialOpen;
    private string? _lastError;
    private string? _lastScanCode;
    private DateTimeOffset? _lastScanAt;
    private string? _lastAcceptedCode;
    private long _lastAcceptedTick;

    public SerialBarcodeScanner(
        BarcodeReaderSettingsStore settingsStore,
        ILogger<SerialBarcodeScanner>? logger = null)
    {
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _logger = logger;
        _settingsStore.Changed += OnSettingsChanged;
    }

    public event Action<string>? BarcodeScanned;

    private BarcodeReaderSettings Settings => _settingsStore.Current;

    public bool IsEnabled => Settings.ExternalEnabled;

    public string DeviceName
    {
        get
        {
            var settings = Settings;
            if (!settings.ExternalEnabled)
            {
                return "غير مفعّل";
            }

            var parts = new List<string>();
            if (settings.SerialPort.Length > 0)
            {
                parts.Add($"{settings.SerialPort} ({settings.SerialBaudRate} baud)");
            }

            if (settings.TcpPort > 0)
            {
                parts.Add($"TCP {settings.TcpBind}:{settings.TcpPort}");
            }

            return string.Join(" · ", parts);
        }
    }

    public bool IsTcpListening
    {
        get
        {
            lock (_gate)
            {
                return _tcpListener is not null;
            }
        }
    }

    public int ConnectedClients
    {
        get
        {
            lock (_gate)
            {
                return _clients.Count;
            }
        }
    }

    public bool IsSerialOpen => Volatile.Read(ref _serialOpen);

    public string? LastError => Volatile.Read(ref _lastError);

    public string? LastScanCode
    {
        get
        {
            lock (_dedupeGate)
            {
                return _lastScanCode;
            }
        }
    }

    public DateTimeOffset? LastScanAt
    {
        get
        {
            lock (_dedupeGate)
            {
                return _lastScanAt;
            }
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await _lifecycleGate.WaitAsync(cancellationToken);
        try
        {
            if (_started || _disposed)
            {
                return;
            }

            _started = true;
            StartChannels(Settings);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _lifecycleGate.WaitAsync(cancellationToken);
        try
        {
            _started = false;
            await StopChannelsAsync(cancellationToken);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <summary>
    /// يقرأ من دفق متصل ويطلق حدث القراءة لكل رمز مكتمل. يُستخدم في الاختبارات
    /// وفي قناة COM؛ يتوقف عند نهاية الدفق القابل للبحث.
    /// </summary>
    public void Pump(Stream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var framer = new SerialScanFramer();
        var buffer = new byte[256];

        while (!cancellationToken.IsCancellationRequested)
        {
            int read;
            try
            {
                read = stream.Read(buffer, 0, buffer.Length);
            }
            catch (TimeoutException)
            {
                continue;
            }
            catch (IOException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (read <= 0)
            {
                if (stream.CanSeek)
                {
                    break;
                }

                Thread.Sleep(50);
                continue;
            }

            var text = Encoding.UTF8.GetString(buffer, 0, read);
            foreach (var code in framer.Feed(text))
            {
                Raise(code);
            }
        }
    }

    private static bool IsReadTimeout(IOException ex)
        => ex.InnerException is SocketException socket && socket.SocketErrorCode == SocketError.TimedOut;

    private static IPAddress ResolveBindAddress(string bind)
    {
        if (bind is "*" or "0.0.0.0")
        {
            return IPAddress.Any;
        }

        if (string.Equals(bind, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return IPAddress.Loopback;
        }

        return IPAddress.TryParse(bind, out var address) ? address : IPAddress.Loopback;
    }

    private void StartChannels(BarcodeReaderSettings settings)
    {
        var cts = new CancellationTokenSource();
        var loops = new List<Task>();
        _runCts = cts;
        _loops = loops;
        Volatile.Write(ref _lastError, null);

        if (!settings.ExternalEnabled)
        {
            return;
        }

        if (settings.SerialPort.Length > 0)
        {
            var serialPort = settings.SerialPort;
            var baudRate = settings.SerialBaudRate;
            loops.Add(Task.Run(() => RunSerial(serialPort, baudRate, cts.Token), CancellationToken.None));
        }

        if (settings.TcpPort > 0)
        {
            var bind = settings.TcpBind;
            var port = settings.TcpPort;
            loops.Add(Task.Run(() => RunTcpAsync(bind, port, cts.Token), CancellationToken.None));
        }
    }

    private async Task StopChannelsAsync(CancellationToken cancellationToken)
    {
        var cts = _runCts;
        var loops = _loops;
        _runCts = null;
        _loops = new List<Task>();

        try
        {
            cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // أُلغيت مسبقًا.
        }

        CloseActivePort();
        StopListener();
        CloseClients();

        if (loops.Count > 0)
        {
            try
            {
                await Task.WhenAll(loops).WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // مهلة إيقاف الخدمة.
            }
            catch (Exception)
            {
                // أخطاء الإغلاق لا يجب أن تُفشل إيقاف التطبيق.
            }
        }

        cts?.Dispose();
    }

    private void OnSettingsChanged(object? sender, BarcodeReaderSettings settings)
    {
        lock (_dedupeGate)
        {
            _lastAcceptedCode = null;
            _lastAcceptedTick = 0;
        }

        _ = Task.Run(RestartAsync);
    }

    private async Task RestartAsync()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            await _lifecycleGate.WaitAsync();
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        try
        {
            if (!_started || _disposed)
            {
                return;
            }

            await StopChannelsAsync(CancellationToken.None);
            StartChannels(Settings);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to apply updated barcode reader settings.");
        }
        finally
        {
            try
            {
                _lifecycleGate.Release();
            }
            catch (ObjectDisposedException)
            {
                // أُوقف التطبيق أثناء إعادة التهيئة.
            }
        }
    }

    private void PumpTcpClient(TcpClient client, CancellationToken cancellationToken)
    {
        var framer = new SerialScanFramer();
        var buffer = new byte[256];

        try
        {
            using var stream = client.GetStream();
            stream.ReadTimeout = TcpIdleFlushMs;
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    var read = stream.Read(buffer, 0, buffer.Length);
                    if (read <= 0)
                    {
                        break;
                    }

                    var text = Encoding.UTF8.GetString(buffer, 0, read);
                    foreach (var code in framer.Feed(text))
                    {
                        Raise(code);
                    }
                }
                catch (IOException ex) when (IsReadTimeout(ex))
                {
                    var pending = framer.Flush();
                    if (pending is not null)
                    {
                        Raise(pending);
                    }
                }
                catch (IOException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
            }

            var tail = framer.Flush();
            if (tail is not null)
            {
                Raise(tail);
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger?.LogWarning(ex, "TCP barcode client ended with an error.");
        }
    }

    private void RunSerial(string portName, int baudRate, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
                {
                    ReadTimeout = 500,
                    WriteTimeout = 500
                };
                port.Open();
                _activePort = port;
                Volatile.Write(ref _serialOpen, true);
                Volatile.Write(ref _lastError, null);
                _logger?.LogInformation(
                    "Serial barcode scanner listening on {Port} at {BaudRate} baud.",
                    portName,
                    baudRate);

                Pump(port.BaseStream, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                Volatile.Write(ref _lastError, $"COM {portName}: {ex.Message}");
                _logger?.LogWarning(
                    ex,
                    "Serial barcode scanner on {Port} stopped; retrying in 3 seconds.",
                    portName);

                if (cancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(3)))
                {
                    break;
                }
            }
            finally
            {
                Volatile.Write(ref _serialOpen, false);
                _activePort = null;
            }
        }
    }

    private async Task RunTcpAsync(string bind, int port, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpListener? listener = null;
            try
            {
                listener = new TcpListener(ResolveBindAddress(bind), port);
                listener.Start();
                lock (_gate)
                {
                    _tcpListener = listener;
                }

                Volatile.Write(ref _lastError, null);
                _logger?.LogInformation(
                    "TCP barcode scanner listening on {Bind}:{Port}.",
                    bind,
                    port);

                while (!cancellationToken.IsCancellationRequested)
                {
                    var client = await listener.AcceptTcpClientAsync(cancellationToken);
                    lock (_gate)
                    {
                        _clients.Add(client);
                    }

                    _ = Task.Run(
                        () =>
                        {
                            try
                            {
                                PumpTcpClient(client, cancellationToken);
                            }
                            finally
                            {
                                lock (_gate)
                                {
                                    _clients.Remove(client);
                                }

                                client.Dispose();
                            }
                        },
                        CancellationToken.None);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                Volatile.Write(ref _lastError, $"TCP {bind}:{port}: {ex.Message}");
                _logger?.LogWarning(
                    ex,
                    "TCP barcode scanner on {Bind}:{Port} stopped; retrying in 3 seconds.",
                    bind,
                    port);

                if (cancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(3)))
                {
                    break;
                }
            }
            finally
            {
                lock (_gate)
                {
                    if (ReferenceEquals(_tcpListener, listener))
                    {
                        _tcpListener = null;
                    }
                }

                try
                {
                    listener?.Stop();
                }
                catch (ObjectDisposedException)
                {
                    // أُغلق مسبقًا.
                }
            }
        }
    }

    private void Raise(string code)
    {
        lock (_dedupeGate)
        {
            _lastScanCode = code;
            _lastScanAt = DateTimeOffset.Now;
        }

        var window = Settings.DuplicateWindowMs;
        lock (_dedupeGate)
        {
            if (window > 0
                && string.Equals(_lastAcceptedCode, code, StringComparison.OrdinalIgnoreCase))
            {
                var elapsed = Environment.TickCount64 - _lastAcceptedTick;
                if (elapsed >= 0 && elapsed < window)
                {
                    return;
                }
            }

            _lastAcceptedCode = code;
            _lastAcceptedTick = Environment.TickCount64;
        }

        var handlers = BarcodeScanned;
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action<string>)handler)(code);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "A serial barcode subscriber failed for a scan.");
            }
        }
    }

    private void CloseActivePort()
    {
        try
        {
            _activePort?.Close();
        }
        catch (Exception)
        {
            // المنفذ قد يكون مغلقًا أصلًا.
        }
    }

    private void StopListener()
    {
        TcpListener? listener;
        lock (_gate)
        {
            listener = _tcpListener;
            _tcpListener = null;
        }

        try
        {
            listener?.Stop();
        }
        catch (Exception)
        {
            // المستمع قد يكون متوقفًا أصلًا.
        }
    }

    private void CloseClients()
    {
        List<TcpClient> clients;
        lock (_gate)
        {
            clients = new List<TcpClient>(_clients);
            _clients.Clear();
        }

        foreach (var client in clients)
        {
            try
            {
                client.Close();
            }
            catch (Exception)
            {
                // العميل قد يكون مغلقًا أصلًا.
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settingsStore.Changed -= OnSettingsChanged;
        try
        {
            _runCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // أُلغيت مسبقًا.
        }

        CloseActivePort();
        StopListener();
        CloseClients();
        _runCts?.Dispose();
        _lifecycleGate.Dispose();
    }
}
