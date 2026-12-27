using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Wizz.Application.DTOs;
using Wizz.Application.Receipts;
using Wizz.Application.UseCases.StockDocuments;
using Wizz.Domain;
using Wizz.Presentation.Components.Pages;
using Wizz.Presentation.Pages.Products;
using Wizz.Presentation.Pages.Sales;

namespace Wizz.Presentation.Tests;

/// <summary>
/// واجهة المرتجع المخزني (MRB) والإتلاف (ITL) وصفحة الخطأ العربية:
/// الأزرار تظهر لأصحاب الصلاحية فقط، والتنفيذ يحفظ مستندًا حقيقيًا ويعدّل الرصيد.
/// </summary>
public sealed class InventoryActionsUiTests
{
    [Fact]
    public void ErrorPage_IsArabicAndDoesNotExposeDevelopmentDetails()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = context.Render<Error>();

        Assert.Contains("حدث خطأ غير متوقع", cut.Markup);
        Assert.Contains("العودة إلى الرئيسية", cut.Markup);
        Assert.Contains("href=\"/\"", cut.Markup);
        Assert.DoesNotContain("Development Mode", cut.Markup);
        Assert.DoesNotContain("An error occurred", cut.Markup);
        Assert.DoesNotContain("Request ID", cut.Markup);
    }

    [Fact]
    public async Task SalesHistory_ManagerReturnsItems_CreatesMrbDocumentAndRestoresStock()
    {
        await using var host = await UiTestHost.CreateAsync();
        var store = await host.SeedStoreAsync(inventoryEnabled: true);
        var product = await host.SeedProductAsync(
            name: "منتج مرتجع اصطناعي",
            retailPrice: 150m,
            wholesalePrice: 120m,
            stockQuantity: 46m,
            barcode: "UI-RET-001");
        var manager = await host.SeedUserAsync(UserRole.Manager, "manager.returns");
        host.SignIn(manager);

        var saleId = await host.WithDbAsync(async db =>
        {
            var unitId = product.Units[0].Id;
            var item = new SaleItem(product.Id, unitId, 4m, 150m, false);
            var sale = new Sale(
                store.Id,
                manager.Id,
                new[] { item },
                0m,
                600m,
                PaymentMethod.Cash,
                operationId: Guid.NewGuid());
            db.Sales.Add(sale);
            await db.SaveChangesAsync();
            return sale.Id;
        });

        var cut = host.Context.Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button[title^='مرتجع']")));
        await cut.Find("button[title^='مرتجع']").ClickAsync(new MouseEventArgs());

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find("#return-qty-0"));
            Assert.Contains("منتج مرتجع اصطناعي", cut.Markup);
        });

        cut.Find("#return-qty-0").Change("2");
        cut.Find("#return-reason").Change("الزبون أرجع قطعتين");
        await cut.Find("#submit-return").ClickAsync(new MouseEventArgs());

        var document = await host.WithDbAsync(db => db.StockDocuments
            .AsNoTracking()
            .Include(d => d.Lines)
            .SingleAsync(d => d.Type == StockDocumentType.SalesReturn));
        Assert.StartsWith("MRB-", document.Number);
        Assert.Equal(saleId, document.ReferenceSaleId);
        Assert.Equal("الزبون أرجع قطعتين", document.Reason);
        Assert.Equal(manager.Id, document.CreatedByUserId);
        Assert.Equal(2m, document.Lines.Single().Quantity);

        var updated = await host.WithDbAsync(db => db.Products.AsNoTracking().SingleAsync(p => p.Id == product.Id));
        Assert.Equal(48m, updated.StockQuantity);

        var audit = await host.WithDbAsync(db => db.AuditLogs
            .SingleAsync(a => a.Action == AuditAction.SalesReturnCreated));
        Assert.Equal(AuditOutcome.Success, audit.Outcome);
        Assert.Equal(manager.Id, audit.UserId);
        Assert.Contains(document.Number, audit.Details ?? string.Empty);

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find("#print-return-voucher"));
            Assert.Contains(document.Number, cut.Markup);
            Assert.Contains("منتج مرتجع اصطناعي", cut.Markup);
            Assert.Contains("إرجاع مخزوني — لا يتضمن ردًا نقديًا", cut.Markup);
        });

        await cut.Find("#print-return-voucher").ClickAsync(new MouseEventArgs());
        cut.WaitForAssertion(() => Assert.Single(host.OpenedPrintFiles));
        var voucherHtml = await File.ReadAllTextAsync(host.OpenedPrintFiles[0]);
        Assert.Contains("سند مرتجع", voucherHtml);
        Assert.Contains($"WIZZ|RET|{document.Number}|{document.Id:N}", voucherHtml);
        Assert.Contains("<svg xmlns=\"http://www.w3.org/2000/svg\"", voucherHtml);
        Assert.Contains("منتج مرتجع اصطناعي", voucherHtml);
    }

    [Fact]
    public async Task NewSale_ScanReturnVoucherCode_RecallsVoucherAndPrintsIt()
    {
        await using var host = await UiTestHost.CreateAsync(throwOnAi: true);
        var store = await host.SeedStoreAsync(inventoryEnabled: true);
        var product = await host.SeedProductAsync(
            name: "منتج استدعاء مرتجع",
            retailPrice: 150m,
            wholesalePrice: 120m,
            stockQuantity: 46m,
            barcode: "UI-RET-RECALL-001");
        var manager = await host.SeedUserAsync(UserRole.Manager, "manager.return.recall");
        host.SignIn(manager);

        var saleId = await host.WithDbAsync(async db =>
        {
            var item = new SaleItem(product.Id, product.Units[0].Id, 4m, 150m, false);
            var sale = new Sale(
                store.Id,
                manager.Id,
                new[] { item },
                0m,
                600m,
                PaymentMethod.Cash,
                operationId: Guid.NewGuid());
            db.Sales.Add(sale);
            await db.SaveChangesAsync();
            return sale.Id;
        });

        StockDocumentDto returnDocument;
        using (var scope = host.Context.Services.CreateScope())
        {
            var createReturn = scope.ServiceProvider.GetRequiredService<CreateSalesReturnUseCase>();
            var result = await createReturn.ExecuteAsync(
                saleId,
                new[] { new SalesReturnLineInputDto(product.Id, product.Units[0].Id, 2m) },
                "سبب استدعاء المرتجع",
                manager.Id);
            Assert.True(result.IsSuccess);
            returnDocument = result.Value;
        }

        var cut = host.Context.Render<NewSale>();
        cut.WaitForAssertion(() => Assert.Contains("السلة (0)", cut.Markup));

        var scannedCode = DocumentCode.BuildReturnCode(returnDocument.Number, returnDocument.Id);
        await cut.InvokeAsync(() => cut.Instance.OnGlobalScan(scannedCode));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("رقم المرتجع", cut.Markup);
            Assert.Contains(returnDocument.Number, cut.Markup);
            Assert.Contains("سند مرتجع", cut.Markup);
            Assert.Contains("البيع الأصلي:", cut.Markup);
            Assert.Contains("التاريخ:", cut.Markup);
            Assert.Contains("المستخدم:", cut.Markup);
            Assert.DoesNotContain("— المستخدم:", cut.Markup);
            Assert.Contains("أصناف المرتجع", cut.Markup);
            Assert.Contains("منتج استدعاء مرتجع", cut.Markup);
            Assert.Contains("الكمية المرتجعة", cut.Markup);
            Assert.Contains("قطعة", cut.Markup);
            Assert.Contains("سبب المرتجع:", cut.Markup);
            Assert.Contains("سبب استدعاء المرتجع", cut.Markup);
            Assert.Contains(manager.Username, cut.Markup);
            Assert.Contains("طباعة سند المرتجع", cut.Markup);
            Assert.Contains("إرجاع مخزوني — لا يتضمن ردًا نقديًا", cut.Markup);
            Assert.Contains("السلة (0)", cut.Markup);
        });
        Assert.DoesNotContain("إعادة طباعة مباشرة", cut.Markup);

        var printButton = cut.FindAll("button")
            .First(b => b.TextContent.Contains("طباعة سند المرتجع", StringComparison.Ordinal));
        await cut.InvokeAsync(() => printButton.Click());

        cut.WaitForAssertion(() => Assert.Single(host.OpenedPrintFiles));
        var html = await File.ReadAllTextAsync(host.OpenedPrintFiles[0]);
        Assert.Contains("سند مرتجع", html);
        Assert.Contains(returnDocument.Number, html);
        Assert.Contains($"WIZZ|RET|{returnDocument.Number}|{returnDocument.Id:N}", html);
        Assert.Contains("منتج استدعاء مرتجع", html);
        Assert.Contains("سبب استدعاء المرتجع", html);
        Assert.Contains("إرجاع مخزوني — لا يتضمن ردًا نقديًا", html);
    }

    [Fact]
    public async Task SalesHistory_CashierDoesNotSeeReturnAction()
    {
        await using var host = await UiTestHost.CreateAsync();
        var store = await host.SeedStoreAsync(inventoryEnabled: true);
        var product = await host.SeedProductAsync(stockQuantity: 46m, barcode: "UI-RET-002");
        var cashier = await host.SeedUserAsync(UserRole.Cashier, "cashier.no.return");
        host.SignIn(cashier);

        await host.WithDbAsync(async db =>
        {
            var item = new SaleItem(product.Id, product.Units[0].Id, 4m, 150m, false);
            var sale = new Sale(
                store.Id,
                cashier.Id,
                new[] { item },
                0m,
                600m,
                PaymentMethod.Cash,
                operationId: Guid.NewGuid());
            db.Sales.Add(sale);
            await db.SaveChangesAsync();
            return 0;
        });

        var cut = host.Context.Render<SalesHistory>();
        cut.WaitForAssertion(() => Assert.Contains("600.00", cut.Markup)); // يضمن تحميل الجدول
        Assert.Empty(cut.FindAll("button[title^='مرتجع']"));
    }

    [Fact]
    public async Task ProductsList_ManagerRecordsWaste_CreatesItlDocumentAndDecreasesStock()
    {
        await using var host = await UiTestHost.CreateAsync();
        await host.SeedStoreAsync(inventoryEnabled: true);
        var product = await host.SeedProductAsync(
            name: "منتج إتلاف اصطناعي",
            retailPrice: 200m,
            wholesalePrice: 170m,
            stockQuantity: 10m,
            barcode: "UI-ITL-001");
        var manager = await host.SeedUserAsync(UserRole.Manager, "manager.waste");
        host.SignIn(manager);

        var cut = host.Context.Render<ProductsList>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button[title='تسجيل إتلاف']")));
        await cut.Find("button[title='تسجيل إتلاف']").ClickAsync(new MouseEventArgs());

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("#waste-qty")));
        cut.Find("#waste-qty").Change("3");
        cut.Find("#waste-reason").Change("كسر أثناء الترتيب");
        await cut.Find("#submit-waste").ClickAsync(new MouseEventArgs());

        var document = await host.WithDbAsync(db => db.StockDocuments
            .AsNoTracking()
            .Include(d => d.Lines)
            .SingleAsync(d => d.Type == StockDocumentType.Waste));
        Assert.StartsWith("ITL-", document.Number);
        Assert.Equal("كسر أثناء الترتيب", document.Reason);
        Assert.Equal(manager.Id, document.CreatedByUserId);
        var line = document.Lines.Single();
        Assert.Equal(3m, line.Quantity);
        Assert.Equal(-3m, line.BaseQuantityDelta);

        var updated = await host.WithDbAsync(db => db.Products.AsNoTracking().SingleAsync(p => p.Id == product.Id));
        Assert.Equal(7m, updated.StockQuantity);

        var audit = await host.WithDbAsync(db => db.AuditLogs
            .SingleAsync(a => a.Action == AuditAction.WasteRecorded));
        Assert.Equal(AuditOutcome.Success, audit.Outcome);
        Assert.Equal(manager.Id, audit.UserId);
        Assert.Contains(document.Number, audit.Details ?? string.Empty);

        Assert.Contains(host.Context.JSInterop.Invocations["alert"],
            call => call.Arguments.Count > 0 && (call.Arguments[0]?.ToString() ?? string.Empty).Contains(document.Number));
    }

    [Fact]
    public async Task ProductsList_CashierDoesNotSeeWasteOrAdjustActions()
    {
        await using var host = await UiTestHost.CreateAsync();
        await host.SeedStoreAsync(inventoryEnabled: true);
        await host.SeedProductAsync(name: "منتج بلا صلاحية إتلاف", barcode: "UI-ITL-002");
        var cashier = await host.SeedUserAsync(UserRole.Cashier, "cashier.no.waste");
        host.SignIn(cashier);

        var cut = host.Context.Render<ProductsList>();
        cut.WaitForAssertion(() => Assert.Contains("منتج بلا صلاحية إتلاف", cut.Markup));
        Assert.Empty(cut.FindAll("button[title='تسجيل إتلاف']"));
        Assert.Empty(cut.FindAll("button[title='جرد المخزون']"));
    }

    [Fact]
    public async Task Debts_PrintButton_OpensBrowserReceiptForRealPrinting()
    {
        await using var host = await UiTestHost.CreateAsync();
        var store = await host.SeedStoreAsync(inventoryEnabled: true);
        var product = await host.SeedProductAsync(
            name: "منتج دين اصطناعي",
            retailPrice: 150m,
            wholesalePrice: 120m,
            stockQuantity: 10m,
            barcode: "UI-DEBT-001");
        var manager = await host.SeedUserAsync(UserRole.Manager, "manager.debts");
        host.SignIn(manager);

        await host.WithDbAsync(async db =>
        {
            var unitId = product.Units[0].Id;
            var item = new SaleItem(product.Id, unitId, 2m, 150m, false);
            var sale = Sale.CreateCreditSale(
                store.Id,
                manager.Id,
                new[] { item },
                0m,
                DateTime.UtcNow.AddDays(7),
                inventoryApplied: true,
                customerName: "زبون دين اصطناعي");
            db.Sales.Add(sale);
            await db.SaveChangesAsync();
            return sale.Id;
        });

        var cut = host.Context.Render<Debts>();
        cut.WaitForAssertion(() => Assert.Contains("زبون دين اصطناعي", cut.Markup));

        await cut.Find("button[title='طباعة']").ClickAsync(new MouseEventArgs());

        cut.WaitForAssertion(() => Assert.Single(host.OpenedPrintFiles));
        var html = await File.ReadAllTextAsync(host.OpenedPrintFiles[0]);
        Assert.Contains("متجر اختبار اصطناعي", html);
        Assert.Contains("منتج دين اصطناعي", html);
        Assert.Contains("window.print", html);
        Assert.DoesNotContain("MockPrinter", html);
    }
}
