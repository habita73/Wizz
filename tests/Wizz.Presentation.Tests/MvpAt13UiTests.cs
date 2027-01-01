using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using Wizz.Domain;
using Wizz.Presentation.Pages.Sales;

namespace Wizz.Presentation.Tests;

/// <summary>
/// MVP-AT-13: مسار البيع الكامل عبر مكوّن الواجهة الفعلي (شاشة بيع جديد) بينما
/// خدمات الذكاء الاصطناعي كلها ترمي استثناءً إذا لُمسِت، وقاعدة SQLite مؤقتة.
/// </summary>
public sealed class MvpAt13UiTests
{
    [Fact]
    public async Task NewSale_CompletesCashSale_WithAiServicesThrowing_MvpAt13()
    {
        await using var host = await UiTestHost.CreateAsync(throwOnAi: true);
        await host.SeedStoreAsync(inventoryEnabled: false);
        var product = await host.SeedProductAsync(
            name: "منتج واجهة اصطناعي",
            retailPrice: 150m,
            wholesalePrice: 120m,
            stockQuantity: 50m,
            barcode: "UI-TEST-001");
        var cashier = await host.SeedUserAsync(UserRole.Cashier, "cashier.sale");
        host.SignIn(cashier);

        var cut = host.Context.Render<NewSale>();

        // المنتج يظهر في شبكة الاختيار المستمدة من قاعدة البيانات الفعلية.
        var productButton = cut.FindAll("button")
            .Single(b => b.TextContent.Contains("منتج واجهة اصطناعي", StringComparison.Ordinal));
        await productButton.ClickAsync(new MouseEventArgs());

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("السلة (1)", cut.Markup);
            Assert.Contains("150.00", cut.Markup);
        });

        // في الدفع النقدي يُملأ المبلغ المدفوع تلقائياً بقيمة الإجمالي، فيكون زر الإتمام جاهزاً.
        var completeButton = cut.Find("button.btn-success.btn-lg");
        Assert.False(completeButton.HasAttribute("disabled"));

        await cut.Find("input.form-control-lg").InputAsync(new ChangeEventArgs { Value = "150" });

        cut.WaitForAssertion(() =>
        {
            var enabledButton = cut.Find("button.btn-success.btn-lg");
            Assert.False(enabledButton.HasAttribute("disabled"));
        });

        // الضغطة الأولى لا تحفظ شيئًا؛ تعرض فقط خطوة تأكيد المراجعة.
        await cut.Find("button.btn-success.btn-lg").ClickAsync(new MouseEventArgs());
        cut.WaitForAssertion(() => Assert.Contains("تأكيد وإتمام", cut.Markup));

        var salesBeforeConfirm = await host.WithDbAsync(db => db.Sales.CountAsync());
        Assert.Equal(0, salesBeforeConfirm);

        // الضغطة الثانية تؤكد وتحفظ البيع الفعلي في قاعدة البيانات.
        await cut.Find("button.btn-success.btn-lg").ClickAsync(new MouseEventArgs());

        var saved = await host.WithDbAsync(db => db.Sales.Include(s => s.Items).SingleOrDefaultAsync());
        Assert.NotNull(saved);
        Assert.Equal(150m, saved!.Total);
        Assert.Equal(150m, saved.Paid);
        Assert.Equal(0m, saved.Remaining);
        Assert.Equal(PaymentMethod.Cash, saved.PaymentMethod);
        Assert.Equal(SaleStatus.Completed, saved.Status);
        Assert.Equal(cashier.Id, saved.CashierId);
        Assert.False(saved.IsCreditSale);
        Assert.NotEqual(Guid.Empty, saved.OperationId ?? Guid.Empty);
        var line = Assert.Single(saved.Items);
        Assert.Equal(product.Id, line.ProductId);
        Assert.Equal(1m, line.Quantity);
        Assert.Equal(150m, line.UnitPrice);
        Assert.Equal(150m, line.LineTotal);

        var audit = await host.WithDbAsync(db => db.AuditLogs
            .Where(a => a.Action == AuditAction.SaleCreated && a.EntityId == saved.Id.ToString())
            .SingleAsync());
        Assert.Equal(AuditOutcome.Success, audit.Outcome);
        Assert.Equal(cashier.Id, audit.UserId);
        Assert.Equal("cashier.sale", audit.Username);

        // لم يُستدعَ موجه الذكاء الاصطناعي إطلاقًا أثناء مسار البيع.
        var router = Assert.IsType<UiTestHost.ThrowingModelRouter>(host.ModelRouter);
        Assert.Equal(0, router.CallCount);
    }
}
