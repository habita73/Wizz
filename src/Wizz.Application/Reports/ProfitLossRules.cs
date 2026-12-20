namespace Wizz.Application.Reports;

using Wizz.Application.DTOs;
using Wizz.Domain;

/// <summary>بيانات المنتج اللازمة لحساب تكلفة المبيعات دون اختراع قيم غير مسجلة.</summary>
public sealed record ProfitLossProductInfo(Guid ProductId, string Name, bool IsService);

/// <summary>
/// قواعد حتمية لتقرير الأرباح والخسائر التقديري:
/// - صافي المبيعات من المبيعات غير الملغاة في الفترة.
/// - تكلفة المبيعات المقدرة = الكمية الصافية المباعة بالوحدة الأساسية × متوسط تكلفة الشراء المرجّح.
/// - المرتجعات (MRB) تخفض الكمية المبيعة لأغراض التكلفة فقط، لأنها مخزونية بلا أثر نقدي مسجل.
/// - خسارة الإتلاف المقدرة = الكمية المتلفة × متوسط تكلفة الشراء المرجّح.
/// - متوسط التكلفة من مستندات الشراء SHR غير الملغاة خلال 90 يومًا المنتهية بتاريخ نهاية الفترة.
/// - لا تُخترع تكلفة لصنف بلا مشتريات؛ تُصفَّر القيم النقدية إلى null عند غياب الصلاحية.
/// </summary>
public static class ProfitLossRules
{
    public const int CostWindowDays = 90;

    public static ProfitLossReportDto Build(
        IEnumerable<Sale>? sales,
        IEnumerable<StockDocument>? salesReturns,
        IEnumerable<StockDocument>? wasteDocuments,
        IEnumerable<StockDocument>? purchases,
        IReadOnlyDictionary<Guid, ProfitLossProductInfo>? products,
        DateOnly from,
        DateOnly to,
        DateOnly? costWindowStart = null,
        bool includeProfitLoss = true)
    {
        var saleList = sales?.ToList() ?? new List<Sale>();
        var activeSales = saleList.Where(s => s.Status != SaleStatus.Cancelled).ToList();
        var cancelledCount = saleList.Count - activeSales.Count;

        var returnDocuments = (salesReturns ?? Enumerable.Empty<StockDocument>())
            .Where(d => d.Type == StockDocumentType.SalesReturn
                        && !d.IsVoided
                        && d.DocumentDate >= from
                        && d.DocumentDate <= to)
            .ToList();

        var wasteList = (wasteDocuments ?? Enumerable.Empty<StockDocument>())
            .Where(d => d.Type == StockDocumentType.Waste
                        && !d.IsVoided
                        && d.DocumentDate >= from
                        && d.DocumentDate <= to)
            .ToList();

        var windowStart = costWindowStart ?? to.AddDays(-CostWindowDays);
        var purchaseAverages = BuildPurchaseAverages(purchases, windowStart, to);
        var productMap = products ?? new Dictionary<Guid, ProfitLossProductInfo>();

        var soldQuantities = new Dictionary<Guid, decimal>();
        foreach (var sale in activeSales)
        {
            foreach (var item in sale.Items)
            {
                AddQuantity(soldQuantities, item.ProductId, ToBaseQuantity(item));
            }
        }

        var returnedQuantities = new Dictionary<Guid, decimal>();
        foreach (var document in returnDocuments)
        {
            foreach (var line in document.Lines)
            {
                var quantity = Math.Abs(line.BaseQuantityDelta);
                if (quantity > 0m)
                {
                    AddQuantity(returnedQuantities, line.ProductId, quantity);
                }
            }
        }

        var productIds = soldQuantities.Keys
            .Union(returnedQuantities.Keys)
            .Where(id => !productMap.TryGetValue(id, out var info) || !info.IsService)
            .ToList();

        var missingSoldCostCount = 0;
        var productRows = new List<ProfitLossProductRowDto>();
        foreach (var productId in productIds)
        {
            var sold = StockQuantity.Normalize(soldQuantities.TryGetValue(productId, out var soldValue) ? soldValue : 0m);
            var returned = StockQuantity.Normalize(returnedQuantities.TryGetValue(productId, out var returnedValue) ? returnedValue : 0m);
            var net = StockQuantity.Normalize(Math.Max(0m, sold - returned));
            decimal? averageRaw = purchaseAverages.TryGetValue(productId, out var purchasedAverage)
                ? purchasedAverage
                : null;

            decimal? estimatedCost = null;
            if (includeProfitLoss)
            {
                if (net == 0m)
                {
                    estimatedCost = 0m;
                }
                else if (averageRaw.HasValue)
                {
                    estimatedCost = Round(net * averageRaw.Value);
                }
                else
                {
                    missingSoldCostCount++;
                }
            }

            productRows.Add(new ProfitLossProductRowDto(
                ResolveName(productMap, productId),
                sold,
                returned,
                net,
                includeProfitLoss && averageRaw.HasValue ? Math.Round(averageRaw.Value, 4, MidpointRounding.AwayFromZero) : null,
                estimatedCost));
        }

        productRows = productRows
            .OrderByDescending(r => r.EstimatedCostOfGoodsSold ?? -1m)
            .ThenBy(r => r.ProductName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var wasteQuantities = new Dictionary<Guid, decimal>();
        foreach (var document in wasteList)
        {
            foreach (var line in document.Lines)
            {
                var quantity = Math.Abs(line.BaseQuantityDelta);
                if (quantity > 0m)
                {
                    AddQuantity(wasteQuantities, line.ProductId, quantity);
                }
            }
        }

        var missingWasteCostCount = 0;
        var wasteRows = new List<ProfitLossWasteRowDto>();
        foreach (var pair in wasteQuantities.OrderByDescending(p => p.Value))
        {
            decimal? averageRaw = purchaseAverages.TryGetValue(pair.Key, out var purchasedAverage)
                ? purchasedAverage
                : null;
            decimal? estimatedLoss = null;
            if (includeProfitLoss)
            {
                if (averageRaw.HasValue)
                {
                    estimatedLoss = Round(pair.Value * averageRaw.Value);
                }
                else
                {
                    missingWasteCostCount++;
                }
            }

            wasteRows.Add(new ProfitLossWasteRowDto(
                ResolveName(productMap, pair.Key),
                StockQuantity.Normalize(pair.Value),
                includeProfitLoss && averageRaw.HasValue ? Math.Round(averageRaw.Value, 4, MidpointRounding.AwayFromZero) : null,
                estimatedLoss));
        }

        decimal? salesBeforeDiscount = null;
        decimal? discounts = null;
        decimal? netSales = null;
        decimal? costOfGoodsSold = null;
        decimal? grossProfit = null;
        decimal? wasteLoss = null;
        decimal? netResult = null;

        if (includeProfitLoss)
        {
            salesBeforeDiscount = Round(activeSales.Sum(s => s.Subtotal));
            discounts = Round(activeSales.Sum(s => s.Discount));
            netSales = Round(activeSales.Sum(s => s.Total));

            if (missingSoldCostCount == 0)
            {
                costOfGoodsSold = Round(productRows.Sum(r => r.EstimatedCostOfGoodsSold ?? 0m));
                grossProfit = Round(netSales.Value - costOfGoodsSold.Value);
            }

            if (wasteRows.Count == 0)
            {
                wasteLoss = 0m;
            }
            else if (wasteRows.Any(r => r.EstimatedLoss.HasValue))
            {
                wasteLoss = Round(wasteRows.Sum(r => r.EstimatedLoss ?? 0m));
            }

            if (grossProfit.HasValue && wasteLoss.HasValue && missingSoldCostCount == 0 && missingWasteCostCount == 0)
            {
                netResult = Round(grossProfit.Value - wasteLoss.Value);
            }
        }

        return new ProfitLossReportDto(
            from,
            to,
            activeSales.Count,
            cancelledCount,
            returnDocuments.Count,
            wasteList.Count,
            salesBeforeDiscount,
            discounts,
            netSales,
            costOfGoodsSold,
            grossProfit,
            wasteLoss,
            netResult,
            missingSoldCostCount,
            missingWasteCostCount,
            includeProfitLoss,
            productRows,
            wasteRows);
    }

    private static IReadOnlyDictionary<Guid, decimal> BuildPurchaseAverages(
        IEnumerable<StockDocument>? purchases,
        DateOnly windowStart,
        DateOnly windowEnd)
    {
        var totals = new Dictionary<Guid, (decimal Quantity, decimal Cost)>();
        if (purchases is null)
        {
            return new Dictionary<Guid, decimal>();
        }

        foreach (var document in purchases.Where(d => d.Type == StockDocumentType.Purchase
                                                     && !d.IsVoided
                                                     && d.DocumentDate >= windowStart
                                                     && d.DocumentDate <= windowEnd))
        {
            foreach (var line in document.Lines)
            {
                if (line.BaseQuantityDelta <= 0m)
                {
                    continue;
                }

                var current = totals.TryGetValue(line.ProductId, out var value)
                    ? value
                    : (Quantity: 0m, Cost: 0m);
                totals[line.ProductId] = (
                    current.Quantity + line.BaseQuantityDelta,
                    current.Cost + (line.LineCost ?? 0m));
            }
        }

        var averages = new Dictionary<Guid, decimal>();
        foreach (var pair in totals)
        {
            if (pair.Value.Quantity > 0m)
            {
                averages[pair.Key] = pair.Value.Cost / pair.Value.Quantity;
            }
        }

        return averages;
    }

    private static decimal ToBaseQuantity(SaleItem item)
    {
        var quantity = item.Unit is null
            ? item.Quantity
            : StockQuantity.ToBase(item.Unit, item.Quantity);
        return Math.Abs(StockQuantity.Normalize(quantity));
    }

    private static void AddQuantity(Dictionary<Guid, decimal> map, Guid productId, decimal quantity)
    {
        map[productId] = StockQuantity.Normalize((map.TryGetValue(productId, out var current) ? current : 0m) + quantity);
    }

    private static string ResolveName(IReadOnlyDictionary<Guid, ProfitLossProductInfo> products, Guid productId)
        => products.TryGetValue(productId, out var info) && !string.IsNullOrWhiteSpace(info.Name)
            ? info.Name
            : "منتج غير معروف";

    private static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}
