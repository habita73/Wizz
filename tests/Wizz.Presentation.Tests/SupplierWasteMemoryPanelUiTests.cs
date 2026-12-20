using Bunit;
using Wizz.Application.Security;
using Wizz.Domain;
using Wizz.Presentation.Pages.AI;
using Wizz.Presentation.Security;

namespace Wizz.Presentation.Tests;

/// <summary>
/// بطاقة ذاكرة الموردين والإتلاف: قيمة الخسارة المقدرة بحساب لحظي من متوسط تكلفة الشراء،
/// وتكلفة الشراء لا تظهر إلا لمن يملك صلاحية عرض التكلفة.
/// </summary>
public sealed class SupplierWasteMemoryPanelUiTests
{
    [Fact]
    public async Task Panel_ShowsEstimatedLossForCostPermission()
    {
        await using var host = await UiTestHost.CreateAsync();
        await SeedStoreWithPurchaseAndWasteAsync(host);
        var manager = await host.SeedUserAsync(UserRole.Manager, "manager.waste");
        host.SignIn(manager);

        var cut = host.Context.Render<AiSupplierWasteMemoryPanel>();

        cut.WaitForAssertion(() =>
        {
            var markup = cut.Markup;
            Assert.Contains("قيمة الخسارة المقدرة", markup);
            Assert.Contains("20.00", markup);
            Assert.Contains("إجمالي قيمة الخسارة المقدرة في الفترة (بسعر الشراء): 20.00", markup);
            Assert.Contains("إجمالي تكلفة الشراء في الفترة: 100.00", markup);
        });
    }

    [Fact]
    public async Task Panel_HidesCostsFromCashier()
    {
        await using var host = await UiTestHost.CreateAsync();
        await SeedStoreWithPurchaseAndWasteAsync(host);
        var cashier = await host.SeedUserAsync(UserRole.Cashier, "cashier.waste");
        host.SignIn(cashier);

        var cut = host.Context.Render<AiSupplierWasteMemoryPanel>();

        cut.WaitForAssertion(() =>
        {
            var markup = cut.Markup;
            Assert.Contains("إجمالي الكمية المتلفة", markup);
            Assert.DoesNotContain("قيمة الخسارة المقدرة (بسعر الشراء)", markup);
            Assert.DoesNotContain("إجمالي قيمة الخسارة المقدرة في الفترة", markup);
            Assert.DoesNotContain("إجمالي تكلفة الشراء في الفترة", markup);
            Assert.Contains("تكلفة الشراء مخفية لعدم صلاحية عرض التكلفة.", markup);
            Assert.Contains("قيمة الخسارة المقدرة مخفية لعدم صلاحية عرض تقدير الربح والخسارة.", markup);
        });
    }

    [Fact]
    public void ClaimsFactory_GrantsProfitLossClaimToManagerAndAdminOnly()
    {
        var cashier = new User("cashier.claim", "hash", "كاشير", UserRole.Cashier);
        var manager = new User("manager.claim", "hash", "مدير", UserRole.Manager);
        var admin = new User("admin.claim", "hash", "مدير عام", UserRole.Admin);

        Assert.False(UserClaimsFactory.Create(cashier, "test")
            .HasClaim(PermissionPolicy.ClaimType, nameof(Permission.ViewProfitLoss)));
        Assert.True(UserClaimsFactory.Create(manager, "test")
            .HasClaim(PermissionPolicy.ClaimType, nameof(Permission.ViewProfitLoss)));
        Assert.True(UserClaimsFactory.Create(admin, "test")
            .HasClaim(PermissionPolicy.ClaimType, nameof(Permission.ViewProfitLoss)));
    }

    private static async Task SeedStoreWithPurchaseAndWasteAsync(UiTestHost host)
    {
        var store = await host.SeedStoreAsync(inventoryEnabled: true);
        var product = await host.SeedProductAsync(
            name: "لبن اصطناعي",
            stockQuantity: 100m,
            barcode: "WASTE-UI-001");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await host.WithDbAsync(async db =>
        {
            var unitId = product.Units[0].Id;
            var purchase = new StockDocument(
                store.Id,
                StockDocumentType.Purchase,
                "SHR-UI-TEST-001",
                today.AddDays(-1),
                null,
                null,
                new[] { new StockDocumentLine(product.Id, unitId, 10m, 10m, 0m, 10m, unitCost: 10m) },
                supplierName: "مورد اصطناعي");
            var waste = new StockDocument(
                store.Id,
                StockDocumentType.Waste,
                "ITL-UI-TEST-001",
                today,
                null,
                "تالف",
                new[] { new StockDocumentLine(product.Id, unitId, 2m, -2m, 10m, 8m) });
            db.StockDocuments.Add(purchase);
            db.StockDocuments.Add(waste);
            await db.SaveChangesAsync();
            return 0;
        });
    }
}
