namespace Wizz.Integration.Tests;

using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Wizz.Infrastructure.Printing;

public sealed class VirtualPrintingTests
{
    [Fact]
    public void Store_KeepsNewestJobsAndNotifies()
    {
        var store = new VirtualPrintStore(2);
        var changes = 0;
        store.Changed += (_, _) => changes++;

        store.Add(Job("أول"));
        store.Add(Job("ثاني"));
        store.Add(Job("ثالث"));

        var snapshot = store.Snapshot();
        Assert.Equal(2, snapshot.Count);
        Assert.Equal("ثالث", snapshot[0].Text);
        Assert.Equal(3, changes);

        store.Clear();
        Assert.Empty(store.Snapshot());
        Assert.Equal(4, changes);
    }

    [Fact]
    public async Task Listener_ReceivesRawArabicBytesFromLocalSender()
    {
        var port = GetFreePort();
        var store = new VirtualPrintStore();
        var listener = new VirtualPrinterListener(
            store,
            "127.0.0.1",
            port,
            NullLogger<VirtualPrinterListener>.Instance);

        await listener.StartAsync(CancellationToken.None);
        try
        {
            Assert.True(listener.IsListening);

            var sender = new ThermalNetworkSender("127.0.0.1", port, 2000);
            var text = "إيصال اختباري — منتج x2\nالإجمالي 300.00\n";
            var bytes = Encoding.UTF8.GetBytes(text);

            Assert.True(await sender.SendAsync(bytes));

            CapturedPrintJob? captured = null;
            for (var i = 0; i < 40 && captured is null; i++)
            {
                captured = store.Snapshot().FirstOrDefault();
                if (captured is null)
                {
                    await Task.Delay(50);
                }
            }

            Assert.NotNull(captured);
            Assert.Equal(bytes.Length, captured.ByteCount);
            Assert.Equal(text, captured.Text);
            Assert.Contains("إيصال", captured.Text);
        }
        finally
        {
            await listener.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Sender_ReturnsFalse_WhenNoListenerIsRunning()
    {
        var port = GetFreePort();
        var sender = new ThermalNetworkSender("127.0.0.1", port, 300);

        Assert.False(await sender.SendAsync(Encoding.UTF8.GetBytes("test")));
    }

    [Fact]
    public void DecodeUtf8OrLatin1_KeepsArabicBytes()
    {
        var text = "مرحبا";

        Assert.Equal(text, VirtualPrinterListener.DecodeUtf8OrLatin1(Encoding.UTF8.GetBytes(text)));
    }

    [Fact]
    public void Store_PersistsReceiptAndLoadsItAfterRestart()
    {
        var folder = Path.Combine(Path.GetTempPath(), "wizz-vprint-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var first = new VirtualPrintStore(10, folder);
            first.Add(Job("إيصال باقٍ بعد إعادة التشغيل"));
            Assert.Single(Directory.GetFiles(folder, "*.txt"));

            var second = new VirtualPrintStore(10, folder);
            var restored = Assert.Single(second.Snapshot());
            Assert.Equal("إيصال باقٍ بعد إعادة التشغيل", restored.Text);

            second.Clear();
            Assert.Empty(second.Snapshot());
            Assert.Empty(Directory.GetFiles(folder, "*.txt"));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    private static CapturedPrintJob Job(string text) =>
        new(Guid.NewGuid(), DateTimeOffset.Now, "test", Encoding.UTF8.GetBytes(text).Length, text);

    private static int GetFreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }
}
