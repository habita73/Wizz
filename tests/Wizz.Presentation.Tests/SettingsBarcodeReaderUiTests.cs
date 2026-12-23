using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Wizz.Domain;
using Wizz.Presentation.Pages.Settings;
using Wizz.Presentation.Services;

namespace Wizz.Presentation.Tests;

/// <summary>
/// بطاقة «قارئ الباركود» في شاشة الإعدادات: تعرض الإعدادات الحالية وتحفظها محليًا
/// وتطبّقها على السكربت دون أي تغيير في قاعدة البيانات.
/// </summary>
public sealed class SettingsBarcodeReaderUiTests
{
    [Fact]
    public async Task SettingsDashboard_SaveBarcodeReaderSettings_PersistsLocalSettings()
    {
        await using var host = await UiTestHost.CreateAsync();
        await host.SeedStoreAsync();
        var admin = await host.SeedUserAsync(UserRole.Admin, "admin.barcodereader");
        host.SignIn(admin);

        var readerStore = host.Context.Services.GetRequiredService<BarcodeReaderSettingsStore>();

        var cut = host.Context.Render<SettingsDashboard>();

        Assert.NotNull(cut.Find("#settings-card-barcode-reader"));
        Assert.Contains("قارئ الباركود", cut.Markup);

        cut.Find("#readerMode").Change("external");
        cut.Find("#readerTcpPort").Change("52345");
        cut.Find("#readerTcpBind").Change("0.0.0.0");
        cut.Find("#readerSerialPort").Change("COM4");
        cut.Find("#readerSerialBaud").Change("19200");
        cut.Find("#readerOtherPage").Change("navigate");
        cut.Find("#readerDuplicateWindow").Change("750");
        cut.Find("#readerPartialMatch").Change("ignore");

        cut.Find("#settings-card-barcode-reader button.btn-primary").Click();

        cut.WaitForAssertion(() =>
        {
            var saved = readerStore.Current;
            Assert.Equal(BarcodeReaderModes.External, saved.Mode);
            Assert.Equal(52345, saved.TcpPort);
            Assert.Equal("0.0.0.0", saved.TcpBind);
            Assert.Equal("COM4", saved.SerialPort);
            Assert.Equal(19200, saved.SerialBaudRate);
            Assert.Equal(BarcodeReaderOtherPageBehaviors.Navigate, saved.OtherPageBehavior);
            Assert.Equal(750, saved.DuplicateWindowMs);
            Assert.Equal(BarcodeReaderPartialMatchBehaviors.Ignore, saved.PartialMatchBehavior);
            Assert.Contains("تم حفظ إعدادات قارئ الباركود", cut.Markup);
        });

        Assert.Contains(
            host.Context.JSInterop.Invocations["wizzBarcodeCapture.configure"],
            call => call.Arguments.Count == 1);
    }

    [Fact]
    public async Task SettingsDashboard_ShowsLiveReaderChannelStatus()
    {
        await using var host = await UiTestHost.CreateAsync();
        await host.SeedStoreAsync();
        var admin = await host.SeedUserAsync(UserRole.Admin, "admin.readerstatus");
        host.SignIn(admin);

        var cut = host.Context.Render<SettingsDashboard>();

        // سطر الحالة الحيّة في أعلى البطاقة: بدون منفذ خارجي مضبوط يُبلّغ المستخدم
        // أن القراءة الخارجية غير مفعّلة بدل تركه دون تفسير.
        var status = cut.Find("#settings-card-barcode-reader [role=\"status\"]");
        Assert.Contains("القراءة الخارجية غير مفعّلة", status.TextContent);

        // بعد تفعيل منفذ TCP تتحول الحالة إلى وصف المنفذ الفعلي المطلوب.
        cut.Find("#readerMode").Change("external");
        cut.Find("#readerTcpPort").Change("52345");
        cut.Find("#settings-card-barcode-reader button.btn-primary").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("TCP", cut.Find("#settings-card-barcode-reader [role=\"status\"]").TextContent);
            Assert.Contains("52345", cut.Find("#settings-card-barcode-reader [role=\"status\"]").TextContent);
        });
    }
}
