using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Wizz.Domain;
using Wizz.Presentation.Pages.Sales;

namespace Wizz.Presentation.Tests;

/// <summary>
/// التقاط المسح من أي مكان في شاشة البيع: القراءة القادمة من حارس لوحة المفاتيح
/// (OnGlobalScan) تمرّ بنفس مسار مطابقة الباركود وإضافة المنتج للسلة.
/// </summary>
public sealed class GlobalScanUiTests
{
    [Fact]
    public async Task NewSale_GlobalScan_AddsMatchedProductToCart()
    {
        await using var host = await UiTestHost.CreateAsync(throwOnAi: true);
        await host.SeedStoreAsync(inventoryEnabled: false);
        await host.SeedProductAsync(
            name: "منتج مسح شامل",
            retailPrice: 150m,
            wholesalePrice: 120m,
            stockQuantity: 10m,
            barcode: "SCAN-0002");
        var cashier = await host.SeedUserAsync(UserRole.Cashier, "cashier.globalscan");
        host.SignIn(cashier);

        var cut = host.Context.Render<NewSale>();

        await cut.InvokeAsync(() => cut.Instance.OnGlobalScan("SCAN-0002"));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("السلة (1)", cut.Markup);
            Assert.Contains("منتج مسح شامل", cut.Markup);
            Assert.Contains("150.00", cut.Markup);
        });
    }

    [Fact]
    public async Task NewSale_ScanQueryFromAnotherPage_AddsProductAndClearsQuery()
    {
        await using var host = await UiTestHost.CreateAsync(throwOnAi: true);
        await host.SeedStoreAsync(inventoryEnabled: false);
        await host.SeedProductAsync(
            name: "منتج مسح من صفحة أخرى",
            retailPrice: 200m,
            wholesalePrice: 160m,
            stockQuantity: 10m,
            barcode: "PAGE-0002");
        var cashier = await host.SeedUserAsync(UserRole.Cashier, "cashier.pagescan");
        host.SignIn(cashier);

        var nav = host.Context.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/sales/new?scan=PAGE-0002");

        var cut = host.Context.Render<NewSale>();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("السلة (1)", cut.Markup);
            Assert.Contains("منتج مسح من صفحة أخرى", cut.Markup);
            Assert.Contains("200.00", cut.Markup);
            Assert.EndsWith("/sales/new", nav.Uri);
            Assert.DoesNotContain("scan=", nav.Uri);
        });
    }

    [Fact]
    public async Task NewSale_PartialBarcode_ShowsExceptionInsteadOfAutoAdding()
    {
        await using var host = await UiTestHost.CreateAsync(throwOnAi: true);
        await host.SeedStoreAsync(inventoryEnabled: false);
        await host.SeedProductAsync(
            name: "منتج تطابق جزئي",
            retailPrice: 180m,
            wholesalePrice: 140m,
            stockQuantity: 10m,
            barcode: "PARTIAL-0002");
        var cashier = await host.SeedUserAsync(UserRole.Cashier, "cashier.partialscan");
        host.SignIn(cashier);

        var cut = host.Context.Render<NewSale>();

        await cut.InvokeAsync(() => cut.Instance.OnGlobalScan("PARTIAL-000"));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("السلة (0)", cut.Markup);
            Assert.Contains("المسح يحتاج قرارك", cut.Markup);
            Assert.Contains("يطابق جزءًا من الرمز", cut.Markup);
            Assert.DoesNotContain("السلة (1)", cut.Markup);
        });

        var candidateButton = cut.FindAll(".alert-warning button")
            .First(b => b.TextContent.Contains("منتج تطابق جزئي", StringComparison.Ordinal));
        await cut.InvokeAsync(() => candidateButton.Click());

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("السلة (1)", cut.Markup);
            Assert.Contains("180.00", cut.Markup);
        });
    }

    [Fact]
    public async Task NewSale_PartialBarcode_IgnoreSetting_LeavesCartUntouched()
    {
        await using var host = await UiTestHost.CreateAsync(throwOnAi: true);
        await host.SeedStoreAsync(inventoryEnabled: false);
        await host.SeedProductAsync(
            name: "منتج تجاهل جزئي",
            retailPrice: 210m,
            wholesalePrice: 170m,
            stockQuantity: 10m,
            barcode: "IGNORE-0002");
        var cashier = await host.SeedUserAsync(UserRole.Cashier, "cashier.partialignore");
        host.SignIn(cashier);
        host.Context.Services.GetRequiredService<Wizz.Presentation.Services.BarcodeReaderSettingsStore>()
            .Save(new Wizz.Presentation.Services.BarcodeReaderSettings
            {
                PartialMatchBehavior = Wizz.Presentation.Services.BarcodeReaderPartialMatchBehaviors.Ignore,
            });

        var cut = host.Context.Render<NewSale>();

        await cut.InvokeAsync(() => cut.Instance.OnGlobalScan("IGNORE-000"));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("السلة (0)", cut.Markup);
            Assert.DoesNotContain("المسح يحتاج قرارك", cut.Markup);
            Assert.DoesNotContain("السلة (1)", cut.Markup);
        });
    }

    [Fact]
    public async Task NewSale_PartialBarcode_AutoAddSingleSetting_AddsTheOnlyCandidate()
    {
        await using var host = await UiTestHost.CreateAsync(throwOnAi: true);
        await host.SeedStoreAsync(inventoryEnabled: false);
        await host.SeedProductAsync(
            name: "منتج إضافة تلقائية جزئية",
            retailPrice: 240m,
            wholesalePrice: 190m,
            stockQuantity: 10m,
            barcode: "AUTO-0002");
        var cashier = await host.SeedUserAsync(UserRole.Cashier, "cashier.partialauto");
        host.SignIn(cashier);
        host.Context.Services.GetRequiredService<Wizz.Presentation.Services.BarcodeReaderSettingsStore>()
            .Save(new Wizz.Presentation.Services.BarcodeReaderSettings
            {
                PartialMatchBehavior = Wizz.Presentation.Services.BarcodeReaderPartialMatchBehaviors.AutoAddSingle,
            });

        var cut = host.Context.Render<NewSale>();

        await cut.InvokeAsync(() => cut.Instance.OnGlobalScan("AUTO-000"));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("السلة (1)", cut.Markup);
            Assert.Contains("منتج إضافة تلقائية جزئية", cut.Markup);
            Assert.DoesNotContain("المسح يحتاج قرارك", cut.Markup);
        });
    }
}
