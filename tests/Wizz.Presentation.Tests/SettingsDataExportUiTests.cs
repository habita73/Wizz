using System.IO.Compression;
using System.Text;
using Bunit;
using Microsoft.EntityFrameworkCore;
using Wizz.Domain;
using Wizz.Presentation.Pages.Settings;

namespace Wizz.Presentation.Tests;

/// <summary>
/// زر «تصدير البيانات» في شاشة الإعدادات: ينزّل أرشيف ZIP فعليًا عبر wizzDownloadBase64،
/// ويحتوي CSV عربيًا بلا كلمة المرور أو بصمة الأمان، ويسجّل الإجراء في سجل التدقيق.
/// </summary>
public sealed class SettingsDataExportUiTests
{
    [Fact]
    public async Task SettingsDashboard_ExportData_DownloadsReadableZipWithoutSecrets_AndAudits()
    {
        await using var host = await UiTestHost.CreateAsync();
        await host.SeedStoreAsync();
        var product = await host.SeedProductAsync(name: "منتج واجهة التصدير", stockQuantity: 5m, barcode: "UI-EXP-001");
        var admin = await host.SeedUserAsync(UserRole.Admin, "admin.export");
        host.SignIn(admin);

        var cut = host.Context.Render<SettingsDashboard>();

        cut.WaitForAssertion(() => Assert.Contains("تصدير البيانات", cut.Markup));
        var button = cut.FindAll("button")
            .First(b => b.TextContent.Contains("تصدير البيانات", StringComparison.Ordinal));
        button.Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(host.Context.JSInterop.Invocations["wizzDownloadBase64"]));

        var call = host.Context.JSInterop.Invocations["wizzDownloadBase64"].Last();
        var base64 = Assert.IsType<string>(call.Arguments[0]);
        var fileName = Assert.IsType<string>(call.Arguments[1]);
        var mime = Assert.IsType<string>(call.Arguments[2]);
        Assert.EndsWith(".zip", fileName);
        Assert.Equal("application/zip", mime);

        var bytes = Convert.FromBase64String(base64);
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var entries = zip.Entries.ToDictionary(e => e.FullName, StringComparer.Ordinal);
        Assert.Contains("products.csv", entries.Keys);
        Assert.Contains("users.csv", entries.Keys);
        Assert.Contains("manifest.json", entries.Keys);

        var productsCsv = ReadText(entries["products.csv"]);
        Assert.Contains("منتج واجهة التصدير", productsCsv);
        Assert.Contains("UI-EXP-001", productsCsv);

        var usersCsv = ReadText(entries["users.csv"]);
        Assert.Contains("admin.export", usersCsv);
        Assert.DoesNotContain(admin.PasswordHash, usersCsv, StringComparison.Ordinal);
        Assert.DoesNotContain(admin.SecurityStamp, usersCsv, StringComparison.Ordinal);
        Assert.DoesNotContain("Password", usersCsv, StringComparison.Ordinal);

        var audit = await host.WithDbAsync(db => db.AuditLogs
            .SingleAsync(a => a.Action == AuditAction.DataExported && a.Outcome == AuditOutcome.Success));
        Assert.Equal(admin.Id, audit.UserId);
        Assert.Contains(fileName, audit.Details ?? string.Empty);
        Assert.Contains("تم تجهيز ملف التصدير", cut.Markup);
    }

    private static string ReadText(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var raw = buffer.ToArray();
        if (raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF)
            return Encoding.UTF8.GetString(raw, 3, raw.Length - 3);
        return Encoding.UTF8.GetString(raw);
    }
}
