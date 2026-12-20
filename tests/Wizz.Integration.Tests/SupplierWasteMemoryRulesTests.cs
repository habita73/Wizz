using Wizz.Application.AI;
using Wizz.Domain;

namespace Wizz.Integration.Tests;

/// <summary>
/// اختبارات ببيانات اصطناعية لملخص ذاكرة الموردين والإتلاف: من المستندات غير الملغاة فقط.
/// </summary>
public sealed class SupplierWasteMemoryRulesTests
{
    private static readonly DateOnly Today = new(2026, 11, 24);
    private static readonly DateOnly Start = Today.AddDays(-90);

    [Fact]
    public void BuildSuppliers_GroupsBySupplierAndIgnoresVoidedOrUnnamed()
    {
        var storeId = Guid.NewGuid();
        var p = Product();
        var docs = new[]
        {
            Purchase(storeId, "مورد ألف", Today.AddDays(-2), (p, 2m, 10m)),
            Purchase(storeId, " مورد ألف ", Today.AddDays(-1), (p, 1m, 20m)),
            Purchase(storeId, null, Today.AddDays(-1), (p, 1m, 5m)),
            VoidedPurchase(storeId, "ملغى", Today.AddDays(-1), (p, 1m, 99m))
        };

        var result = SupplierWasteMemoryRules.Build(docs, Array.Empty<StockDocument>(), Names(p), Start, Today);

        var item = Assert.Single(result.Suppliers);
        Assert.Equal("مورد ألف", item.SupplierName);
        Assert.Equal(2, item.PurchaseCount);
        Assert.Equal(40m, item.TotalCost);
        Assert.Equal(Today.AddDays(-1), item.LastPurchaseDate);
    }

    [Fact]
    public void BuildWaste_SumsQuantityByProductAndIgnoresVoided()
    {
        var storeId = Guid.NewGuid();
        var p1 = Product("لبن");
        var p2 = Product("خبز");
        var docs = new[]
        {
            Waste(storeId, Today.AddDays(-3), (p1, 2m)),
            Waste(storeId, Today.AddDays(-1), (p1, 1m), (p2, 4m)),
            VoidedWaste(storeId, Today.AddDays(-1), (p1, 99m))
        };

        var result = SupplierWasteMemoryRules.Build(Array.Empty<StockDocument>(), docs, Names(p1, p2), Start, Today);

        Assert.Equal(2, result.Waste.Count);
        Assert.Equal("خبز", result.Waste[0].ProductName); // أعلى كمية
        Assert.Equal(4m, result.Waste[0].TotalQuantity);
        Assert.Equal("لبن", result.Waste[1].ProductName);
        Assert.Equal(3m, result.Waste[1].TotalQuantity);
        Assert.Equal(2, result.Waste[1].DocumentCount);
        Assert.Equal(0m, result.Waste[1].PurchasedQuantity);
        Assert.Null(result.Waste[1].WasteRatioPercent);
        Assert.Null(result.TotalEstimatedLossValue);
        Assert.Equal(2, result.UnestimatedWasteProductCount);
    }

    [Fact]
    public void BuildWaste_ComputesRatioFromNonVoidedPurchasesInWindow()
    {
        var storeId = Guid.NewGuid();
        var p1 = Product("لبن");
        var p2 = Product("خبز");
        var purchases = new[]
        {
            Purchase(storeId, "مورد", Today.AddDays(-3), (p1, 10m, 10m)),
            Purchase(storeId, "مورد", Today.AddDays(-1), (p1, 5m, 10m)),
            Purchase(storeId, "مورد", Today.AddDays(-2), (p2, 3m, 5m)),
            VoidedPurchase(storeId, "ملغى", Today.AddDays(-2), (p1, 100m, 10m)),
            Purchase(storeId, "قديم", Today.AddDays(-120), (p1, 50m, 10m))
        };
        var waste = new[]
        {
            Waste(storeId, Today.AddDays(-2), (p1, 2m)),
            Waste(storeId, Today.AddDays(-1), (p1, 1m)),
            Waste(storeId, Today.AddDays(-1), (p2, 1m))
        };

        var result = SupplierWasteMemoryRules.Build(purchases, waste, Names(p1, p2), Start, Today);

        Assert.Equal(2, result.Waste.Count);
        var milk = Assert.Single(result.Waste, w => w.ProductName == "لبن");
        Assert.Equal(3m, milk.TotalQuantity);
        Assert.Equal(15m, milk.PurchasedQuantity);
        Assert.Equal(20m, milk.WasteRatioPercent);

        var bread = Assert.Single(result.Waste, w => w.ProductName == "خبز");
        Assert.Equal(1m, bread.TotalQuantity);
        Assert.Equal(3m, bread.PurchasedQuantity);
        Assert.Equal(33.3m, bread.WasteRatioPercent);
    }

    [Fact]
    public void BuildWaste_ComputesEstimatedLossAtWeightedAveragePurchaseCost()
    {
        var storeId = Guid.NewGuid();
        var p = Product("لبن");
        var purchases = new[]
        {
            Purchase(storeId, "مورد", Today.AddDays(-3), (p, 10m, 10m)),
            Purchase(storeId, "مورد", Today.AddDays(-1), (p, 5m, 20m)),
            VoidedPurchase(storeId, "ملغى", Today.AddDays(-2), (p, 100m, 99m)),
            Purchase(storeId, "قديم", Today.AddDays(-120), (p, 50m, 99m))
        };
        var waste = new[]
        {
            Waste(storeId, Today.AddDays(-2), (p, 2m)),
            Waste(storeId, Today.AddDays(-1), (p, 1m))
        };

        var result = SupplierWasteMemoryRules.Build(purchases, waste, Names(p), Start, Today);

        var item = Assert.Single(result.Waste);
        Assert.Equal(3m, item.TotalQuantity);
        Assert.Equal(15m, item.PurchasedQuantity);
        // المتوسط المرجح = (10×10 + 5×20) ÷ 15 = 13.3333؛ الخسارة = 3 × 13.3333 = 40.00
        Assert.Equal(40m, item.EstimatedLossValue);
        Assert.Equal(40m, result.TotalEstimatedLossValue);
        Assert.Equal(0, result.UnestimatedWasteProductCount);
    }

    [Fact]
    public void BuildWaste_EstimatedLossIsNullWhenNoPurchasesInWindow()
    {
        var storeId = Guid.NewGuid();
        var p = Product("خبز");
        var waste = new[] { Waste(storeId, Today.AddDays(-1), (p, 2m)) };

        var result = SupplierWasteMemoryRules.Build(Array.Empty<StockDocument>(), waste, Names(p), Start, Today);

        var item = Assert.Single(result.Waste);
        Assert.Equal(2m, item.TotalQuantity);
        Assert.Equal(0m, item.PurchasedQuantity);
        Assert.Null(item.EstimatedLossValue);
        Assert.Null(result.TotalEstimatedLossValue);
        Assert.Equal(1, result.UnestimatedWasteProductCount);
    }

    [Fact]
    public void Build_RedactsCostsWhenNotPermitted()
    {
        var storeId = Guid.NewGuid();
        var p = Product("لبن");
        var purchases = new[] { Purchase(storeId, "مورد", Today.AddDays(-1), (p, 10m, 10m)) };
        var waste = new[] { Waste(storeId, Today.AddDays(-1), (p, 2m)) };

        var result = SupplierWasteMemoryRules.Build(
            purchases, waste, Names(p), Start, Today, includeCosts: false);

        var supplier = Assert.Single(result.Suppliers);
        Assert.Equal(1, supplier.PurchaseCount);
        Assert.Null(supplier.TotalCost);

        var item = Assert.Single(result.Waste);
        Assert.Equal(2m, item.TotalQuantity);
        Assert.Equal(10m, item.PurchasedQuantity);
        Assert.Equal(20m, item.WasteRatioPercent);
        Assert.Null(item.EstimatedLossValue);
        Assert.Null(result.TotalEstimatedLossValue);
        Assert.Equal(0, result.UnestimatedWasteProductCount);
    }

    [Fact]
    public void BuildWaste_TotalEstimatedLossCoversAllWastedProductsBeyondDisplayLimit()
    {
        var storeId = Guid.NewGuid();
        var products = Enumerable.Range(1, 6).Select(i => Product($"صنف {i}")).ToArray();
        var purchases = products.Select(p =>
            Purchase(storeId, "مورد", Today.AddDays(-2), (p, 10m, 10m))).ToArray();
        var waste = products.Select(p =>
            Waste(storeId, Today.AddDays(-1), (p, 1m))).ToArray();

        var result = SupplierWasteMemoryRules.Build(
            purchases, waste, Names(products), Start, Today, maxSuppliers: 5, maxWaste: 1);

        Assert.Single(result.Waste);
        Assert.Equal(10m, result.Waste[0].EstimatedLossValue);
        // الإجمالي يشمل كل الأصناف المتلفة (6 × 10) لا المعروض منها فقط
        Assert.Equal(60m, result.TotalEstimatedLossValue);
        Assert.Equal(0, result.UnestimatedWasteProductCount);
    }

    [Fact]
    public void Build_HidesEstimatedLossWhenProfitLossPermissionMissing()
    {
        var storeId = Guid.NewGuid();
        var p = Product("لبن");
        var purchases = new[] { Purchase(storeId, "مورد", Today.AddDays(-1), (p, 10m, 10m)) };
        var waste = new[] { Waste(storeId, Today.AddDays(-1), (p, 2m)) };

        var result = SupplierWasteMemoryRules.Build(
            purchases, waste, Names(p), Start, Today, includeCosts: true, includeProfitLoss: false);

        var supplier = Assert.Single(result.Suppliers);
        Assert.Equal(100m, supplier.TotalCost);

        var item = Assert.Single(result.Waste);
        Assert.Equal(2m, item.TotalQuantity);
        Assert.Equal(10m, item.PurchasedQuantity);
        Assert.Equal(20m, item.WasteRatioPercent);
        Assert.Null(item.EstimatedLossValue);
        Assert.Null(result.TotalEstimatedLossValue);
        Assert.Equal(0, result.UnestimatedWasteProductCount);
    }

    [Fact]
    public void Build_ExcludesOutsideWindowAndHandlesEmpty()
    {
        var storeId = Guid.NewGuid();
        var p = Product();
        var purchases = new[] { Purchase(storeId, "قديم", Today.AddDays(-120), (p, 1m, 10m)) };
        var waste = new[] { Waste(storeId, Today.AddDays(-120), (p, 1m)) };

        var result = SupplierWasteMemoryRules.Build(purchases, waste, Names(p), Start, Today);
        Assert.Empty(result.Suppliers);
        Assert.Empty(result.Waste);

        var empty = SupplierWasteMemoryRules.Build(null, null, null, Start, Today);
        Assert.Empty(empty.Suppliers);
        Assert.Empty(empty.Waste);
    }

    private static Dictionary<Guid, string> Names(params Product[] products)
        => products.ToDictionary(p => p.Id, p => p.Name);

    private static Product Product(string name = "منتج")
    {
        var p = new Product(name, 10m, 8m, false, stockQuantity: 100m);
        p.AddUnit("قطعة", "قطعة", 1m);
        return p;
    }

    private static StockDocument Purchase(Guid storeId, string? supplier, DateOnly date, params (Product p, decimal qty, decimal unitCost)[] lines)
    {
        var doc = new StockDocument(
            storeId,
            StockDocumentType.Purchase,
            $"SHR-{Guid.NewGuid():N}"[..12],
            date,
            Guid.NewGuid(),
            null,
            lines.Select(l => new StockDocumentLine(l.p.Id, l.p.Units[0].Id, l.qty, l.qty, 0m, l.qty, unitCost: l.unitCost)).ToList(),
            supplierName: supplier);
        return doc;
    }

    private static StockDocument VoidedPurchase(Guid storeId, string? supplier, DateOnly date, params (Product p, decimal qty, decimal unitCost)[] lines)
    {
        var doc = Purchase(storeId, supplier, date, lines);
        doc.Void("اختبار", Guid.NewGuid());
        return doc;
    }

    private static StockDocument Waste(Guid storeId, DateOnly date, params (Product p, decimal qty)[] lines)
    {
        return new StockDocument(
            storeId,
            StockDocumentType.Waste,
            $"ITL-{Guid.NewGuid():N}"[..12],
            date,
            Guid.NewGuid(),
            "تالف",
            lines.Select(l => new StockDocumentLine(l.p.Id, l.p.Units[0].Id, l.qty, -l.qty, 10m, 10m - l.qty)).ToList());
    }

    private static StockDocument VoidedWaste(Guid storeId, DateOnly date, params (Product p, decimal qty)[] lines)
    {
        var doc = Waste(storeId, date, lines);
        doc.Void("اختبار", Guid.NewGuid());
        return doc;
    }
}
