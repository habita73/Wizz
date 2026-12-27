using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using Wizz.Domain;
using Wizz.Presentation.Pages.Purchases;

namespace Wizz.Presentation.Tests;

/// <summary>مسح الباركود في شاشة المشتريات: إضافة سطر لباركود معروف وإنشاء منتج جديد عبر نافذة منبثقة للباركود غير المسجل.</summary>
public sealed class PurchasesScanUiTests
{
    [Fact]
    public async Task Purchases_KnownBarcode_AddsLineAndShowsMessage()
    {
        await using var host = await UiTestHost.CreateAsync(throwOnAi: true);
        await host.SeedStoreAsync(inventoryEnabled: true);
        var product = await host.SeedProductAsync(
            name: "منتج شراء ممسوح",
            retailPrice: 200m,
            wholesalePrice: 160m,
            stockQuantity: 5m,
            barcode: "PUR-0001");
        var manager = await host.SeedUserAsync(UserRole.Manager, "manager.purchasescan");
        host.SignIn(manager);

        var cut = host.Context.Render<PurchasesDashboard>();
        cut.WaitForAssertion(() =>
            Assert.Single(cut.FindAll("select[data-testid='purchase-line-product']")));

        await cut.InvokeAsync(() => cut.Instance.OnGlobalScan("PUR-0001"));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("تمت إضافة «منتج شراء ممسوح» عبر الباركود", cut.Markup);
            var select = cut.Find("select[data-testid='purchase-line-product']");
            Assert.Equal(product.Id.ToString(), select.GetAttribute("value"));
        });
    }

    [Fact]
    public async Task Purchases_UnknownBarcode_OpensQuickModal_CreatesProductAndKeepsExistingLines()
    {
        await using var host = await UiTestHost.CreateAsync(throwOnAi: true);
        await host.SeedStoreAsync(inventoryEnabled: true);
        var existing = await host.SeedProductAsync(
            name: "منتج شراء قائم",
            retailPrice: 100m,
            wholesalePrice: 80m,
            stockQuantity: 5m,
            barcode: "PUR-KNOWN");
        var manager = await host.SeedUserAsync(UserRole.Manager, "manager.quickproduct");
        host.SignIn(manager);

        var cut = host.Context.Render<PurchasesDashboard>();
        cut.WaitForAssertion(() => Assert.Contains("شراء جديد", cut.Markup));

        await cut.InvokeAsync(() => cut.Instance.OnGlobalScan("PUR-KNOWN"));
        cut.WaitForAssertion(() => Assert.Contains("تمت إضافة «منتج شراء قائم»", cut.Markup));

        await cut.InvokeAsync(() => cut.Instance.OnGlobalScan("PUR-NEW-999"));
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("منتج جديد من مسح الباركود", cut.Markup);
            Assert.Equal("PUR-NEW-999", cut.Find("#quick-product-barcode").GetAttribute("value"));
        });

        cut.Find("#quick-product-name").Change("منتج جديد سريع");
        cut.Find("#quick-product-retail").Change("300");
        cut.Find("#quick-product-wholesale").Change("250");
        await cut.Find("#save-quick-product").ClickAsync(new MouseEventArgs());

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("أُنشئ المنتج «منتج جديد سريع»", cut.Markup);
            Assert.DoesNotContain("منتج جديد من مسح الباركود", cut.Markup);
            Assert.Equal(2, cut.FindAll("select[data-testid='purchase-line-product']").Count);
        });

        var created = await host.WithDbAsync(db => db.Products
            .AsNoTracking()
            .Include(p => p.Units)
            .SingleOrDefaultAsync(p => p.Barcode == "PUR-NEW-999"));
        Assert.NotNull(created);
        Assert.Equal("منتج جديد سريع", created!.Name);
        Assert.Equal(300m, created.RetailPrice);
        Assert.Equal(250m, created.WholesalePrice);
        Assert.Single(created.Units);

        var selects = cut.FindAll("select[data-testid='purchase-line-product']");
        Assert.Equal(existing.Id.ToString(), selects[0].GetAttribute("value"));
        Assert.Equal(created.Id.ToString(), selects[1].GetAttribute("value"));

        var audit = await host.WithDbAsync(db => db.AuditLogs
            .SingleAsync(a => a.Action == AuditAction.ProductCreated));
        Assert.Contains("منتج جديد سريع", audit.Details ?? string.Empty);
    }

    [Fact]
    public async Task Purchases_UnknownBarcode_CancelQuickModal_AddsNothingAndKeepsLines()
    {
        await using var host = await UiTestHost.CreateAsync(throwOnAi: true);
        await host.SeedStoreAsync(inventoryEnabled: true);
        await host.SeedProductAsync(
            name: "منتج شراء قبل الإلغاء",
            retailPrice: 100m,
            wholesalePrice: 80m,
            stockQuantity: 5m,
            barcode: "PUR-BEFORE-CANCEL");
        var manager = await host.SeedUserAsync(UserRole.Manager, "manager.quickcancel");
        host.SignIn(manager);

        var cut = host.Context.Render<PurchasesDashboard>();
        cut.WaitForAssertion(() => Assert.Contains("شراء جديد", cut.Markup));

        await cut.InvokeAsync(() => cut.Instance.OnGlobalScan("PUR-BEFORE-CANCEL"));
        cut.WaitForAssertion(() => Assert.Contains("تمت إضافة «منتج شراء قبل الإلغاء»", cut.Markup));

        await cut.InvokeAsync(() => cut.Instance.OnGlobalScan("PUR-CANCEL-999"));
        cut.WaitForAssertion(() => Assert.Contains("منتج جديد من مسح الباركود", cut.Markup));

        await cut.FindAll("button")
            .First(b => b.TextContent.Contains("إلغاء", StringComparison.Ordinal))
            .ClickAsync(new MouseEventArgs());

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("منتج جديد من مسح الباركود", cut.Markup);
            Assert.Contains("أُلغي إنشاء المنتج الجديد", cut.Markup);
            Assert.Single(cut.FindAll("select[data-testid='purchase-line-product']"));
        });

        var created = await host.WithDbAsync(db => db.Products
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.Barcode == "PUR-CANCEL-999"));
        Assert.Null(created);
    }
}
