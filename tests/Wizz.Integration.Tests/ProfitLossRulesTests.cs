using Wizz.Application.Reports;
using Wizz.Domain;

namespace Wizz.Integration.Tests;

/// <summary>
/// اختبارات اصطناعية لقواعد تقرير الأرباح والخسائر التقديري:
/// متوسط تكلفة الشراء المرجّح، خصم المرتجعات من الكمية، الإتلاف، غياب التكلفة، الخدمات، وحجب الصلاحية.
/// </summary>
public sealed class ProfitLossRulesTests
{
    private static readonly DateOnly To = new(2026, 12, 10);
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly WindowStart = To.AddDays(-90);
    private static readonly Guid StoreId = Guid.NewGuid();

    [Fact]
    public void Build_ComputesEstimatedProfitLoss_FromWeightedPurchasesSalesReturnsAndWaste()
    {
        var p = Product("أرز اصطناعي");
        var purchases = new[]
        {
            Purchase(p, From, 10m, 10m),
            Purchase(p, From.AddDays(2), 5m, 20m),
            VoidedPurchase(p, From.AddDays(3), 100m, 100m),
            Purchase(p, WindowStart.AddDays(-1), 50m, 99m)
        };
        var sale = Sale(p, 5m, 30m);
        var cancelled = Sale(p, 9m, 30m);
        cancelled.Cancel("إلغاء اصطناعي", Guid.NewGuid());
        var waste = new[]
        {
            Waste(p, From.AddDays(4), 2m),
            VoidedWaste(p, From.AddDays(4), 50m)
        };
        var returns = new[]
        {
            SalesReturn(p, From.AddDays(5), 1m, sale.Id),
            VoidedSalesReturn(p, From.AddDays(5), 4m, sale.Id),
            SalesReturn(p, From.AddDays(-2), 3m, sale.Id)
        };

        var result = ProfitLossRules.Build(
            new[] { sale, cancelled }, returns, waste, purchases, Products(p), From, To, WindowStart);

        Assert.True(result.IncludeProfitLoss);
        Assert.Equal(1, result.SalesCount);
        Assert.Equal(1, result.CancelledSalesCount);
        Assert.Equal(1, result.SalesReturnDocumentCount);
        Assert.Equal(1, result.WasteDocumentCount);
        Assert.Equal(150m, result.SalesBeforeDiscount);
        Assert.Equal(0m, result.Discounts);
        Assert.Equal(150m, result.NetSales);
        Assert.Equal(53.33m, result.EstimatedCostOfGoodsSold);
        Assert.Equal(96.67m, result.EstimatedGrossProfit);
        Assert.Equal(26.67m, result.EstimatedWasteLoss);
        Assert.Equal(70.00m, result.EstimatedNetResult);
        Assert.Equal(0, result.MissingCostSoldProductCount);
        Assert.Equal(0, result.MissingCostWasteProductCount);

        var productRow = Assert.Single(result.Products);
        Assert.Equal("أرز اصطناعي", productRow.ProductName);
        Assert.Equal(5m, productRow.QuantitySold);
        Assert.Equal(1m, productRow.ReturnedQuantity);
        Assert.Equal(4m, productRow.NetQuantity);
        Assert.Equal(13.3333m, productRow.AveragePurchaseCost);
        Assert.Equal(53.33m, productRow.EstimatedCostOfGoodsSold);

        var wasteRow = Assert.Single(result.WasteItems);
        Assert.Equal(2m, wasteRow.WasteQuantity);
        Assert.Equal(13.3333m, wasteRow.AveragePurchaseCost);
        Assert.Equal(26.67m, wasteRow.EstimatedLoss);
    }

    [Fact]
    public void Build_MissingPurchaseCost_MarksTotalsUnavailableAndCountsProducts()
    {
        var p1 = Product("له مشتريات");
        var p2 = Product("بلا مشتريات");
        var sale1 = Sale(p1, 4m, 50m);
        var sale2 = Sale(p2, 3m, 40m);

        var result = ProfitLossRules.Build(
            new[] { sale1, sale2 },
            Array.Empty<StockDocument>(),
            new[] { Waste(p1, From.AddDays(1), 1m), Waste(p2, From.AddDays(1), 2m) },
            new[] { Purchase(p1, From, 10m, 10m) },
            Products(p1, p2),
            From,
            To,
            WindowStart);

        Assert.Equal(320m, result.NetSales);
        Assert.Null(result.EstimatedCostOfGoodsSold);
        Assert.Null(result.EstimatedGrossProfit);
        Assert.Equal(10m, result.EstimatedWasteLoss);
        Assert.Null(result.EstimatedNetResult);
        Assert.Equal(1, result.MissingCostSoldProductCount);
        Assert.Equal(1, result.MissingCostWasteProductCount);

        var missingRow = Assert.Single(result.Products, r => r.ProductName == "بلا مشتريات");
        Assert.Equal(3m, missingRow.NetQuantity);
        Assert.Null(missingRow.AveragePurchaseCost);
        Assert.Null(missingRow.EstimatedCostOfGoodsSold);

        var missingWaste = Assert.Single(result.WasteItems, r => r.ProductName == "بلا مشتريات");
        Assert.Equal(2m, missingWaste.WasteQuantity);
        Assert.Null(missingWaste.AveragePurchaseCost);
        Assert.Null(missingWaste.EstimatedLoss);
    }

    [Fact]
    public void Build_Services_AreExcludedFromCostOfGoodsSold_AndDoNotCountAsMissingCost()
    {
        var product = Product("سلعة");
        var service = new Product("خدمة توصيل", 100m, 0m, isService: true);
        service.AddUnit("وحدة", "u", 1m);
        var productSale = Sale(product, 2m, 100m);
        var serviceSale = Sale(service, 1m, 100m);

        var result = ProfitLossRules.Build(
            new[] { productSale, serviceSale },
            Array.Empty<StockDocument>(),
            Array.Empty<StockDocument>(),
            new[] { Purchase(product, From, 10m, 60m) },
            Products(product, service),
            From,
            To,
            WindowStart);

        Assert.Equal(300m, result.NetSales);
        Assert.Equal(120m, result.EstimatedCostOfGoodsSold);
        Assert.Equal(180m, result.EstimatedGrossProfit);
        Assert.Equal(0m, result.EstimatedWasteLoss);
        Assert.Equal(180m, result.EstimatedNetResult);
        Assert.Equal(0, result.MissingCostSoldProductCount);
        Assert.Equal("سلعة", Assert.Single(result.Products).ProductName);
    }

    [Fact]
    public void Build_IncludeProfitLossFalse_MasksAllMonetaryValues()
    {
        var p = Product("محجوب");
        var sale = Sale(p, 2m, 50m);

        var result = ProfitLossRules.Build(
            new[] { sale },
            Array.Empty<StockDocument>(),
            new[] { Waste(p, From, 1m) },
            new[] { Purchase(p, From, 10m, 10m) },
            Products(p),
            From,
            To,
            WindowStart,
            includeProfitLoss: false);

        Assert.False(result.IncludeProfitLoss);
        Assert.Equal(1, result.SalesCount);
        Assert.Null(result.SalesBeforeDiscount);
        Assert.Null(result.Discounts);
        Assert.Null(result.NetSales);
        Assert.Null(result.EstimatedCostOfGoodsSold);
        Assert.Null(result.EstimatedGrossProfit);
        Assert.Null(result.EstimatedWasteLoss);
        Assert.Null(result.EstimatedNetResult);
        Assert.All(result.Products, r =>
        {
            Assert.Null(r.AveragePurchaseCost);
            Assert.Null(r.EstimatedCostOfGoodsSold);
        });
        Assert.All(result.WasteItems, r =>
        {
            Assert.Null(r.AveragePurchaseCost);
            Assert.Null(r.EstimatedLoss);
        });
    }

    [Fact]
    public void Build_ReturnsExceedingSales_DoNotProduceNegativeCost()
    {
        var p = Product("مرتجع زائد");
        var sale = Sale(p, 2m, 50m);

        var result = ProfitLossRules.Build(
            new[] { sale },
            new[] { SalesReturn(p, From.AddDays(1), 5m, sale.Id) },
            Array.Empty<StockDocument>(),
            new[] { Purchase(p, From, 10m, 10m) },
            Products(p),
            From,
            To,
            WindowStart);

        var row = Assert.Single(result.Products);
        Assert.Equal(0m, row.NetQuantity);
        Assert.Equal(0m, row.EstimatedCostOfGoodsSold);
        Assert.Equal(0m, result.EstimatedCostOfGoodsSold);
        Assert.Equal(100m, result.EstimatedGrossProfit);
    }

    [Fact]
    public void Build_PurchaseExactlyAtWindowStart_IsIncluded_AndBeforeIsExcluded()
    {
        var p = Product("حد النافذة");
        var sale = Sale(p, 1m, 50m);

        var included = ProfitLossRules.Build(
            new[] { sale }, Array.Empty<StockDocument>(), Array.Empty<StockDocument>(),
            new[] { Purchase(p, WindowStart, 1m, 7m) }, Products(p), From, To, WindowStart);
        Assert.Equal(7m, included.EstimatedCostOfGoodsSold);

        var excluded = ProfitLossRules.Build(
            new[] { sale }, Array.Empty<StockDocument>(), Array.Empty<StockDocument>(),
            new[] { Purchase(p, WindowStart.AddDays(-1), 1m, 7m) }, Products(p), From, To, WindowStart);
        Assert.Null(excluded.EstimatedCostOfGoodsSold);
        Assert.Equal(1, excluded.MissingCostSoldProductCount);
    }

    private static Product Product(string name)
    {
        var product = new Product(name, 100m, 80m, isService: false, stockQuantity: 100m);
        product.AddUnit("قطعة", "قطعة", 1m);
        return product;
    }

    private static Dictionary<Guid, ProfitLossProductInfo> Products(params Product[] products)
        => products.ToDictionary(p => p.Id, p => new ProfitLossProductInfo(p.Id, p.Name, p.IsService));

    private static Sale Sale(Product product, decimal quantity, decimal unitPrice)
    {
        var item = new SaleItem(product.Id, product.GetBaseUnit()!.Id, quantity, unitPrice, false);
        item.SetCatalog(product, product.GetBaseUnit()!);
        var total = Math.Round(quantity * unitPrice, 2, MidpointRounding.AwayFromZero);
        return new Sale(StoreId, null, new[] { item }, 0m, total, PaymentMethod.Cash);
    }

    private static StockDocument Purchase(Product product, DateOnly date, decimal quantity, decimal unitCost)
        => new(
            StoreId,
            StockDocumentType.Purchase,
            "SHR-TEST",
            date,
            null,
            null,
            new[]
            {
                new StockDocumentLine(
                    product.Id, product.GetBaseUnit()!.Id, quantity, quantity, 0m, quantity, unitCost: unitCost)
            },
            supplierName: "مورد اصطناعي");

    private static StockDocument VoidedPurchase(Product product, DateOnly date, decimal quantity, decimal unitCost)
    {
        var document = Purchase(product, date, quantity, unitCost);
        document.Void("إلغاء اصطناعي", Guid.NewGuid());
        return document;
    }

    private static StockDocument Waste(Product product, DateOnly date, decimal quantity)
        => new(
            StoreId,
            StockDocumentType.Waste,
            "ITL-TEST",
            date,
            null,
            "إتلاف اصطناعي",
            new[]
            {
                new StockDocumentLine(
                    product.Id, product.GetBaseUnit()!.Id, quantity, -quantity, 10m, 10m - quantity)
            });

    private static StockDocument VoidedWaste(Product product, DateOnly date, decimal quantity)
    {
        var document = Waste(product, date, quantity);
        document.Void("إلغاء اصطناعي", Guid.NewGuid());
        return document;
    }

    private static StockDocument SalesReturn(Product product, DateOnly date, decimal quantity, Guid saleId)
        => new(
            StoreId,
            StockDocumentType.SalesReturn,
            "MRB-TEST",
            date,
            null,
            "مرتجع اصطناعي",
            new[]
            {
                new StockDocumentLine(
                    product.Id, product.GetBaseUnit()!.Id, quantity, quantity, 0m, quantity)
            },
            referenceSaleId: saleId);

    private static StockDocument VoidedSalesReturn(Product product, DateOnly date, decimal quantity, Guid saleId)
    {
        var document = SalesReturn(product, date, quantity, saleId);
        document.Void("إلغاء اصطناعي", Guid.NewGuid());
        return document;
    }
}
