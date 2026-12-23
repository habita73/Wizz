using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Wizz.Presentation.Components;
using Wizz.Presentation.Services;

namespace Wizz.Presentation.Tests;

/// <summary>
/// جسر القراءات الخارجية (TCP/COM/SPP): يستمع لحدث القارئ ويسلّم الرمز
/// إلى سكربت الالتقاط العام الذي يتحقق من الصفحة والنافذة ويسأل المستخدم،
/// ويمرّر إعدادات قارئ الباركود المحفوظة إلى السكربت.
/// </summary>
public sealed class ExternalScanRelayTests
{
    [Fact]
    public async Task BarcodeScanned_SendsTrimmedCodeToGlobalHandler()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var scanner = new FakeScanner();
        context.Services.AddSingleton<ISerialBarcodeScanner>(scanner);
        context.Services.AddSingleton(BarcodeReaderSettingsStore.CreateInMemory());

        var cut = context.Render<ExternalScanRelay>();

        await cut.InvokeAsync(() => scanner.Raise("  SYN-0002  "));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains(
                context.JSInterop.Invocations["wizzBarcodeCapture.handleExternalScan"],
                call => call.Arguments.Count == 1 && Equals(call.Arguments[0], "SYN-0002"));
        });
    }

    [Fact]
    public async Task BlankCode_IsIgnored()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var scanner = new FakeScanner();
        context.Services.AddSingleton<ISerialBarcodeScanner>(scanner);
        context.Services.AddSingleton(BarcodeReaderSettingsStore.CreateInMemory());

        var cut = context.Render<ExternalScanRelay>();

        await cut.InvokeAsync(() => scanner.Raise("   "));

        Assert.Empty(context.JSInterop.Invocations["wizzBarcodeCapture.handleExternalScan"]);
    }

    [Fact]
    public async Task SettingsChange_PushesScriptPayloadToBrowser()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var scanner = new FakeScanner();
        var store = BarcodeReaderSettingsStore.CreateInMemory();
        context.Services.AddSingleton<ISerialBarcodeScanner>(scanner);
        context.Services.AddSingleton(store);

        var cut = context.Render<ExternalScanRelay>();

        store.Save(new BarcodeReaderSettings
        {
            Mode = BarcodeReaderModes.Hid,
            OtherPageBehavior = BarcodeReaderOtherPageBehaviors.Navigate,
            DuplicateWindowMs = 1500,
        });

        cut.WaitForAssertion(() =>
        {
            Assert.Contains(
                context.JSInterop.Invocations["wizzBarcodeCapture.configure"],
                call => call.Arguments.Count == 1
                    && call.Arguments[0]?.ToString()?.Contains("navigate", StringComparison.Ordinal) == true
                    && call.Arguments[0]?.ToString()?.Contains("1500", StringComparison.Ordinal) == true);
        });
    }

    [Fact]
    public void Dispose_UnsubscribesFromScanner()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var scanner = new FakeScanner();
        context.Services.AddSingleton<ISerialBarcodeScanner>(scanner);
        context.Services.AddSingleton(BarcodeReaderSettingsStore.CreateInMemory());

        var cut = context.Render<ExternalScanRelay>();
        Assert.Equal(1, scanner.SubscriberCount);

        cut.Instance.Dispose();

        Assert.Equal(0, scanner.SubscriberCount);
    }

    private sealed class FakeScanner : ISerialBarcodeScanner
    {
        public event Action<string>? BarcodeScanned;

        public bool IsEnabled => true;

        public string DeviceName => "fake";

        public bool IsTcpListening => false;

        public int ConnectedClients => 0;

        public bool IsSerialOpen => false;

        public string? LastError => null;

        public string? LastScanCode => null;

        public DateTimeOffset? LastScanAt => null;

        public int SubscriberCount => BarcodeScanned?.GetInvocationList().Length ?? 0;

        public void Raise(string code) => BarcodeScanned?.Invoke(code);
    }
}
