using Wizz.Application.AI;
using Wizz.Domain;

namespace Wizz.Integration.Tests;

/// <summary>
/// اختبارات ببيانات اصطناعية لملخص ذاكرة الزبائن: من مستندات البيع المكتملة فقط،
/// بلا تعلم ولا مقارنة بالمتجر. الأرقام تُصيغ حسب ثقافة التشغيل.
/// </summary>
public sealed class CustomerMemoryRulesTests
{
    private static readonly DateOnly Today = new(2026, 11, 23);
    private static readonly DateOnly Start = Today.AddDays(-90);

    [Fact]
    public void Build_ReturnsTopCustomerWithMostBoughtProduct()
    {
        var storeId = Guid.NewGuid();
        var p1 = Product(storeId, "تفاح");
        var p2 = Product(storeId, "موز");
        var sales = new[]
        {
            CompletedSale(storeId, "أحمد", Today.AddDays(-2), (p1, 2m), (p2, 1m)),
            CompletedSale(storeId, "أحمد", Today.AddDays(-1), (p1, 3m))
        };

        var insights = CustomerMemoryRules.Build(sales, Start, Today);

        var item = Assert.Single(insights);
        Assert.Equal("أحمد", item.CustomerName);
        Assert.Equal(2, item.PurchaseCount);
        Assert.Equal(Today.AddDays(-1), item.LastPurchaseDate);
        Assert.Equal("تفاح", item.TopProductName);
        Assert.Equal(5m, item.TopProductQuantity);
        Assert.Equal(6m, item.TotalQuantity);
    }

    [Fact]
    public void Build_IgnoresSalesWithoutCustomerName()
    {
        var storeId = Guid.NewGuid();
        var p = Product(storeId, "خبز");
        var sales = new[] { CompletedSale(storeId, null, Today, (p, 1m)) };

        Assert.Empty(CustomerMemoryRules.Build(sales, Start, Today));
    }

    [Fact]
    public void Build_IgnoresCancelledSales()
    {
        var storeId = Guid.NewGuid();
        var p = Product(storeId, "حليب");
        var sale = CompletedSale(storeId, "سارة", Today, (p, 1m));
        sale.Cancel("اختبار", Guid.NewGuid());

        Assert.Empty(CustomerMemoryRules.Build(sales: new[] { sale }, Start, Today));
    }

    [Fact]
    public void Build_GroupsSameCustomerCaseInsensitively()
    {
        var storeId = Guid.NewGuid();
        var p = Product(storeId, "ماء");
        var sales = new[]
        {
            CompletedSale(storeId, "Ali", Today.AddDays(-3), (p, 1m)),
            CompletedSale(storeId, " ali ", Today.AddDays(-1), (p, 2m))
        };

        var item = Assert.Single(CustomerMemoryRules.Build(sales, Start, Today));
        Assert.Equal(2, item.PurchaseCount);
        Assert.Equal(3m, item.TotalQuantity);
    }

    [Fact]
    public void Build_ExcludesSalesOutsideWindow()
    {
        var storeId = Guid.NewGuid();
        var p = Product(storeId, "سكر");
        var sales = new[]
        {
            CompletedSale(storeId, "قديم", Today.AddDays(-120), (p, 5m)),
            CompletedSale(storeId, "حالي", Today.AddDays(-10), (p, 1m))
        };

        var item = Assert.Single(CustomerMemoryRules.Build(sales, Start, Today));
        Assert.Equal("حالي", item.CustomerName);
    }

    [Fact]
    public void Build_OrdersByPurchaseCountThenRecency()
    {
        var storeId = Guid.NewGuid();
        var p = Product(storeId, "رز");
        var sales = new[]
        {
            CompletedSale(storeId, "كثير", Today.AddDays(-5), (p, 1m)),
            CompletedSale(storeId, "كثير", Today.AddDays(-2), (p, 1m)),
            CompletedSale(storeId, "حديث", Today.AddDays(-1), (p, 9m))
        };

        var insights = CustomerMemoryRules.Build(sales, Start, Today, max: 5);

        Assert.Equal("كثير", insights[0].CustomerName);
        Assert.Equal("حديث", insights[1].CustomerName);
    }

    [Fact]
    public void Build_ReturnsEmptyForNullOrNoData()
    {
        Assert.Empty(CustomerMemoryRules.Build(null, Start, Today));
        Assert.Empty(CustomerMemoryRules.Build(Array.Empty<Sale>(), Start, Today));
    }

    private static Product Product(Guid storeId, string name)
    {
        var product = new Product(name, 10m, 8m, false, stockQuantity: 10m);
        product.AddUnit("قطعة", "قطعة", 1m);
        return product;
    }

    private static Sale CompletedSale(Guid storeId, string? customerName, DateOnly date, params (Product product, decimal qty)[] lines)
    {
        var items = lines.Select(l =>
        {
            var unit = l.product.GetBaseUnit() ?? l.product.Units[0];
            var item = new SaleItem(l.product.Id, unit.Id, l.qty, 10m, false);
            item.SetCatalog(l.product, unit);
            return item;
        }).ToList();

        var sale = new Sale(storeId, Guid.NewGuid(), items, 0m, items.Sum(i => i.LineTotal), PaymentMethod.Cash, false, null, true, customerName);
        typeof(Sale).GetProperty(nameof(Sale.SaleDate))!.SetValue(sale, date.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc));
        return sale;
    }
}
