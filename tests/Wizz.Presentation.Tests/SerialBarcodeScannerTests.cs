using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Configuration;
using Wizz.Presentation.Services;

namespace Wizz.Presentation.Tests;

/// <summary>
/// قارئ الباركود الخارجي (COM/TCP): الإعداد، ورفع حدث القراءة من تدفق ذاكرة
/// دون الحاجة إلى منفذ COM حقيقي، مع تجاهل التكرار وإعادة التهيئة عند حفظ الإعدادات.
/// </summary>
public sealed class SerialBarcodeScannerTests
{
    [Fact]
    public async Task Scanner_IsDisabledWhenNoChannelConfigured()
    {
        var store = BarcodeReaderSettingsStore.CreateInMemory();
        using var scanner = new SerialBarcodeScanner(store);
        var scans = new List<string>();
        scanner.BarcodeScanned += scans.Add;

        await scanner.StartAsync(CancellationToken.None);
        await scanner.StopAsync(CancellationToken.None);

        Assert.False(scanner.IsEnabled);
        Assert.Empty(scans);
    }

    [Fact]
    public void Pump_RaisesEventForEachCompletedCode()
    {
        var store = BarcodeReaderSettingsStore.CreateInMemory(new BarcodeReaderSettings
        {
            SerialPort = "COM9",
            SerialBaudRate = 115200,
        });
        using var scanner = new SerialBarcodeScanner(store);
        var scans = new List<string>();
        scanner.BarcodeScanned += scans.Add;

        var bytes = Encoding.UTF8.GetBytes("TEST-0002\r\nABC-9\nPARTIAL");
        using var stream = new MemoryStream(bytes);

        scanner.Pump(stream, CancellationToken.None);

        Assert.True(scanner.IsEnabled);
        Assert.Contains("COM9", scanner.DeviceName);
        Assert.Equal(new[] { "TEST-0002", "ABC-9" }, scans);
        Assert.Equal("ABC-9", scanner.LastScanCode);
        Assert.NotNull(scanner.LastScanAt);
    }

    [Fact]
    public void Pump_IsolatesThrowingSubscriber()
    {
        var store = BarcodeReaderSettingsStore.CreateInMemory(new BarcodeReaderSettings
        {
            SerialPort = "COM9",
        });
        using var scanner = new SerialBarcodeScanner(store);
        var scans = new List<string>();
        scanner.BarcodeScanned += _ => throw new InvalidOperationException("subscriber failed");
        scanner.BarcodeScanned += scans.Add;

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("TEST-0003\r"));

        scanner.Pump(stream, CancellationToken.None);

        Assert.Equal(new[] { "TEST-0003" }, scans);
    }

    [Fact]
    public void Pump_IgnoresRepeatedSameCodeWithinWindow()
    {
        var store = BarcodeReaderSettingsStore.CreateInMemory(new BarcodeReaderSettings
        {
            SerialPort = "COM9",
            DuplicateWindowMs = 60000,
        });
        using var scanner = new SerialBarcodeScanner(store);
        var scans = new List<string>();
        scanner.BarcodeScanned += scans.Add;

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("TEST-0002\rTEST-0002\rOTHER-1\r"));

        scanner.Pump(stream, CancellationToken.None);

        Assert.Equal(new[] { "TEST-0002", "OTHER-1" }, scans);
    }

    [Fact]
    public void Pump_AllowsRepeatsWhenDuplicateWindowIsZero()
    {
        var store = BarcodeReaderSettingsStore.CreateInMemory(new BarcodeReaderSettings
        {
            SerialPort = "COM9",
            DuplicateWindowMs = 0,
        });
        using var scanner = new SerialBarcodeScanner(store);
        var scans = new List<string>();
        scanner.BarcodeScanned += scans.Add;

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("TEST-0002\rTEST-0002\r"));

        scanner.Pump(stream, CancellationToken.None);

        Assert.Equal(new[] { "TEST-0002", "TEST-0002" }, scans);
    }

    [Fact]
    public async Task TcpListener_ReceivesTerminatedScanFromClient()
    {
        var port = GetFreeTcpPort();
        var store = BarcodeReaderSettingsStore.CreateInMemory(new BarcodeReaderSettings
        {
            TcpPort = port,
            TcpBind = "127.0.0.1",
        });
        using var scanner = new SerialBarcodeScanner(store);
        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        scanner.BarcodeScanned += code => received.TrySetResult(code);

        await scanner.StartAsync(CancellationToken.None);
        try
        {
            using var client = await ConnectWithRetryAsync(port);
            var payload = Encoding.UTF8.GetBytes("TEST-0002\r\n");
            await client.GetStream().WriteAsync(payload);

            var scan = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(scanner.IsEnabled);
            Assert.Contains("TCP", scanner.DeviceName);
            Assert.Equal("TEST-0002", scan);
            Assert.True(scanner.IsTcpListening);
            Assert.Equal(1, scanner.ConnectedClients);
        }
        finally
        {
            await scanner.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task TcpListener_FlushesScanWithoutNewlineAfterIdle()
    {
        var port = GetFreeTcpPort();
        var store = BarcodeReaderSettingsStore.CreateInMemory(new BarcodeReaderSettings
        {
            TcpPort = port,
            TcpBind = "127.0.0.1",
        });
        using var scanner = new SerialBarcodeScanner(store);
        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        scanner.BarcodeScanned += code => received.TrySetResult(code);

        await scanner.StartAsync(CancellationToken.None);
        try
        {
            using var client = await ConnectWithRetryAsync(port);
            var payload = Encoding.UTF8.GetBytes("TEST-0002");
            await client.GetStream().WriteAsync(payload);

            var scan = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal("TEST-0002", scan);
        }
        finally
        {
            await scanner.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task SavingSettings_RestartsListenerOnNewPort()
    {
        var firstPort = GetFreeTcpPort();
        var secondPort = GetFreeTcpPort();
        while (secondPort == firstPort)
        {
            secondPort = GetFreeTcpPort();
        }

        var store = BarcodeReaderSettingsStore.CreateInMemory(new BarcodeReaderSettings
        {
            TcpPort = firstPort,
            TcpBind = "127.0.0.1",
        });
        using var scanner = new SerialBarcodeScanner(store);
        await scanner.StartAsync(CancellationToken.None);
        try
        {
            Assert.True(await WaitUntilAsync(() => scanner.IsTcpListening, TimeSpan.FromSeconds(5)));

            store.Save(new BarcodeReaderSettings
            {
                TcpPort = secondPort,
                TcpBind = "127.0.0.1",
            });

            using var client = await ConnectWithRetryAsync(secondPort);
            var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            scanner.BarcodeScanned += code => received.TrySetResult(code);
            await client.GetStream().WriteAsync(Encoding.UTF8.GetBytes("NEW-0001\r\n"));

            var scan = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal("NEW-0001", scan);
        }
        finally
        {
            await scanner.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task SavingExternalOnlyMode_StopsListener()
    {
        var port = GetFreeTcpPort();
        var store = BarcodeReaderSettingsStore.CreateInMemory(new BarcodeReaderSettings
        {
            TcpPort = port,
            TcpBind = "127.0.0.1",
        });
        using var scanner = new SerialBarcodeScanner(store);
        await scanner.StartAsync(CancellationToken.None);
        try
        {
            Assert.True(await WaitUntilAsync(() => scanner.IsTcpListening, TimeSpan.FromSeconds(5)));

            store.Save(new BarcodeReaderSettings
            {
                Mode = BarcodeReaderModes.Hid,
                TcpPort = port,
                TcpBind = "127.0.0.1",
            });

            Assert.True(await WaitUntilAsync(() => !scanner.IsTcpListening, TimeSpan.FromSeconds(5)));
            Assert.False(scanner.IsEnabled);
        }
        finally
        {
            await scanner.StopAsync(CancellationToken.None);
        }
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(50);
        }

        return condition();
    }

    private static int GetFreeTcpPort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private static async Task<TcpClient> ConnectWithRetryAsync(int port)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var client = new TcpClient();
            try
            {
                await client.ConnectAsync(IPAddress.Loopback, port);
                return client;
            }
            catch (SocketException)
            {
                client.Dispose();
                await Task.Delay(100);
            }
        }

        var last = new TcpClient();
        await last.ConnectAsync(IPAddress.Loopback, port);
        return last;
    }
}
