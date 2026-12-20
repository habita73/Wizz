using Bunit;
using Wizz.Application.UseCases.Reports;
using Wizz.Application.UseCases.Store;
using Wizz.Application.Reports;
using Wizz.Application.UseCases.Sales;
using Wizz.Application.UseCases.StockDocuments;
using Wizz.Domain;
using Wizz.Presentation.Pages.Reports;

namespace Wizz.Presentation.Tests;

/// <summary>
/// شاشة التقارير: خيار الأرباح والخسائر التقديري وتفاصيله يظهر للمدير،
/// ويُحسب من المستندات الفعلية المخزنة في SQLite عبر حالة الاستخدام الحقيقية.
/// </summary>
public sealed class ReportsDashboardProfitLossUiTests
{
    [Fact]
    public async Task Reports_ProfitLoss_IsComputedAndRenderedForManager()
    {
        await using var host = await UiTestHost.CreateAsync();
        await SeedAsync(host);
        var manager = await host.SeedUserAsync(UserRole.Manager, "manager.reports");
        host.SignIn(manager);

        var cut = host.Context.Render<ReportsDashboard>();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("الأرباح والخسائر (تقديري)", cut.Markup);
        });

        cut.Find("select").Change("profitloss");

        cut.WaitForAssertion(() =>
        {
            var markup = cut.Markup;
            Assert.Contains("ملخص الأرباح والخسائر", markup);
            Assert.Contains("صافي المبيعات", markup);
            Assert.Contains("400.00", markup);
            Assert.Contains("40.00", markup);
            Assert.Contains("10.00", markup);
            Assert.Contains("350.00", markup);
            Assert.Contains("أرز تقارير", markup);
        });
    }

    private static async Task SeedAsync(UiTestHost host)
    {
        var store = await host.SeedStoreAsync(inventoryEnabled: true);
        var product = await host.SeedProductAsync(
            name: "أرز تقارير",
            retailPrice: 100m,
            stockQuantity: 100m,
            barcode: "REPORT-PL-001");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        await host.WithDbAsync(async db =>
        {
            var unitId = product.Units[0].Id;
            db.StockDocuments.Add(new StockDocument(
                store.Id,
                StockDocumentType.Purchase,
                "SHR-PL-UI-001",
                today.AddDays(-1),
                null,
                null,
                new[] { new StockDocumentLine(product.Id, unitId, 10m, 10m, 0m, 10m, unitCost: 10m) },
                supplierName: "مورد تقارير"));

            var item = new SaleItem(product.Id, unitId, 4m, 100m, false);
            db.Sales.Add(new Sale(
                store.Id,
                null,
                new[] { item },
                0m,
                400m,
                PaymentMethod.Cash,
                operationId: Guid.NewGuid()));

            db.StockDocuments.Add(new StockDocument(
                store.Id,
                StockDocumentType.Waste,
                "ITL-PL-UI-001",
                today,
                null,
                "تلف تقارير",
                new[] { new StockDocumentLine(product.Id, unitId, 1m, -1m, 10m, 9m) }));

            await db.SaveChangesAsync();
            return 0;
        });
    }
}
