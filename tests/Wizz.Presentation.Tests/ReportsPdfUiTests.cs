using Bunit;
using Microsoft.EntityFrameworkCore;
using Wizz.Application.Security;
using Wizz.Domain;
using Wizz.Presentation.Pages.Reports;
using Wizz.Presentation.Services;

namespace Wizz.Presentation.Tests;

/// <summary>
/// زر «تنزيل PDF» في شاشة التقارير: يبني صفحة التقرير العربية ثم ينزّل PDF فعليًا
/// عبر wizzDownloadBase64. يتطلب متصفح Chromium مثبتًا على الجهاز.
/// </summary>
public sealed class ReportsPdfUiTests
{
    [Fact]
    public async Task ReportsDashboard_ExportPdf_DownloadsRealPdf()
    {
        if (ReportPdfService.FindBrowser() is null)
        {
            return;
        }

        await using var host = await UiTestHost.CreateAsync();
        var store = await host.SeedStoreAsync();
        var product = await host.SeedProductAsync(name: "منتج PDF", barcode: "PDF-UI-001");
        var admin = await host.SeedUserAsync(UserRole.Admin, "admin.pdf");
        host.SignIn(admin);

        await host.WithDbAsync(async db =>
        {
            var unitId = product.Units[0].Id;
            var item = new SaleItem(product.Id, unitId, 1m, product.RetailPrice, false);
            db.Sales.Add(new Sale(
                store.Id,
                admin.Id,
                new[] { item },
                0m,
                product.RetailPrice,
                PaymentMethod.Cash,
                operationId: Guid.NewGuid()));
            await db.SaveChangesAsync();
            return 0;
        });

        var cut = host.Context.Render<ReportsDashboard>();
        cut.WaitForAssertion(() => Assert.Contains("تنزيل PDF", cut.Markup));

        var button = cut.FindAll("button")
            .First(b => b.TextContent.Contains("تنزيل PDF", StringComparison.Ordinal));
        button.Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(host.Context.JSInterop.Invocations["wizzDownloadBase64"]), TimeSpan.FromSeconds(20));

        var call = host.Context.JSInterop.Invocations["wizzDownloadBase64"].Last();
        var base64 = Assert.IsType<string>(call.Arguments[0]);
        var fileName = Assert.IsType<string>(call.Arguments[1]);
        var mime = Assert.IsType<string>(call.Arguments[2]);
        Assert.StartsWith("wizz-summary-", fileName);
        Assert.EndsWith(".pdf", fileName);
        Assert.Equal("application/pdf", mime);

        var pdf = Convert.FromBase64String(base64);
        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(pdf, 0, 5));
    }
}
