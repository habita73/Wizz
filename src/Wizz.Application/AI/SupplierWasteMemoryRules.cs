namespace Wizz.Application.AI;

using Wizz.Domain;

/// <summary>ملخص حتمي لمورد، محسوب من مستندات الشراء غير الملغاة فقط.</summary>
public sealed record SupplierMemoryInsightDto(
    string SupplierName,
    int PurchaseCount,
    decimal? TotalCost,
    DateOnly LastPurchaseDate);

/// <summary>
/// ملخص حتمي لمادة متلفة/تالفة، محسوب من مستندات الإتلاف والشراء غير الملغاة فقط.
/// EstimatedLossValue تقديري: الكمية المتلفة × متوسط تكلفة الشراء المرجّح داخل النافذة، ولا يُخزَّن.
/// </summary>
public sealed record WasteMemoryInsightDto(
    string ProductName,
    decimal TotalQuantity,
    decimal PurchasedQuantity,
    decimal? WasteRatioPercent,
    decimal? EstimatedLossValue,
    int DocumentCount,
    DateOnly LastWasteDate);

/// <summary>
/// ملخص الذاكرة المؤسسية المحلية للموردين والإتلاف.
/// TotalEstimatedLossValue يجمع تقدير الخسارة لكل الأصناف المتلفة في النافذة (لا المعروض منها فقط)،
/// ويكون null عند غياب الصلاحية أو غياب أي صنف متلف له مشتريات مسجلة.
/// </summary>
public sealed record SupplierWasteMemoryDto(
    IReadOnlyList<SupplierMemoryInsightDto> Suppliers,
    IReadOnlyList<WasteMemoryInsightDto> Waste,
    decimal? TotalEstimatedLossValue = null,
    int UnestimatedWasteProductCount = 0);

/// <summary>
/// قواعد حتمية للعرض فقط: أرقام قابلة للتحقق من مستندات الشراء والإتلاف القائمة، بلا تعلم وبلا كتابة.
/// </summary>
public static class SupplierWasteMemoryRules
{
    public static SupplierWasteMemoryDto Build(
        IEnumerable<StockDocument>? purchases,
        IEnumerable<StockDocument>? wasteDocuments,
        IReadOnlyDictionary<Guid, string>? productNames,
        DateOnly windowStart,
        DateOnly windowEnd,
        int maxSuppliers = 5,
        int maxWaste = 5,
        bool includeCosts = true,
        bool includeProfitLoss = true)
    {
        var purchaseList = purchases?.ToList();
        var wasteList = wasteDocuments?.ToList();
        var suppliers = BuildSuppliers(purchaseList, windowStart, windowEnd, maxSuppliers, includeCosts);
        var purchaseTotals = BuildPurchaseTotals(purchaseList, windowStart, windowEnd);
        var wasteResult = BuildWaste(
            wasteList,
            productNames,
            purchaseTotals,
            windowStart,
            windowEnd,
            maxWaste,
            includeCosts && includeProfitLoss);
        return new SupplierWasteMemoryDto(
            suppliers,
            wasteResult.Items,
            wasteResult.TotalEstimatedLossValue,
            wasteResult.UnestimatedWasteProductCount);
    }

    private static IReadOnlyDictionary<Guid, (decimal Quantity, decimal Cost)> BuildPurchaseTotals(
        IEnumerable<StockDocument>? purchases,
        DateOnly windowStart,
        DateOnly windowEnd)
    {
        var totals = new Dictionary<Guid, (decimal Quantity, decimal Cost)>();
        if (purchases is null)
        {
            return totals;
        }

        foreach (var doc in purchases.Where(d => d.Type == StockDocumentType.Purchase
                                                 && !d.IsVoided
                                                 && d.DocumentDate >= windowStart
                                                 && d.DocumentDate <= windowEnd))
        {
            foreach (var line in doc.Lines)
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

        return totals;
    }

    private static IReadOnlyList<SupplierMemoryInsightDto> BuildSuppliers(
        IEnumerable<StockDocument>? purchases,
        DateOnly windowStart,
        DateOnly windowEnd,
        int max,
        bool includeCosts)
    {
        if (purchases is null || max <= 0)
        {
            return Array.Empty<SupplierMemoryInsightDto>();
        }

        return purchases
            .Where(d => d.Type == StockDocumentType.Purchase
                        && !d.IsVoided
                        && !string.IsNullOrWhiteSpace(d.SupplierName)
                        && d.DocumentDate >= windowStart
                        && d.DocumentDate <= windowEnd)
            .GroupBy(d => d.SupplierName!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new SupplierMemoryInsightDto(
                g.Key,
                g.Count(),
                includeCosts ? g.SelectMany(d => d.Lines).Sum(l => l.LineCost ?? 0m) : (decimal?)null,
                g.Max(d => d.DocumentDate)))
            .OrderByDescending(x => x.PurchaseCount)
            .ThenByDescending(x => x.LastPurchaseDate)
            .ThenBy(x => x.SupplierName, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();
    }

    private static (IReadOnlyList<WasteMemoryInsightDto> Items, decimal? TotalEstimatedLossValue, int UnestimatedWasteProductCount) BuildWaste(
        IEnumerable<StockDocument>? wasteDocuments,
        IReadOnlyDictionary<Guid, string>? productNames,
        IReadOnlyDictionary<Guid, (decimal Quantity, decimal Cost)> purchaseTotals,
        DateOnly windowStart,
        DateOnly windowEnd,
        int max,
        bool includeCosts)
    {
        if (wasteDocuments is null || max <= 0)
        {
            return (Array.Empty<WasteMemoryInsightDto>(), null, 0);
        }

        var names = productNames ?? new Dictionary<Guid, string>();
        var items = new Dictionary<Guid, (decimal Qty, int Docs, DateOnly Last)>();

        foreach (var doc in wasteDocuments
                     .Where(d => d.Type == StockDocumentType.Waste
                                 && !d.IsVoided
                                 && d.DocumentDate >= windowStart
                                 && d.DocumentDate <= windowEnd))
        {
            foreach (var line in doc.Lines)
            {
                var qty = Math.Abs(line.BaseQuantityDelta);
                if (items.TryGetValue(line.ProductId, out var current))
                {
                    items[line.ProductId] = (
                        current.Qty + qty,
                        current.Docs + 1,
                        doc.DocumentDate > current.Last ? doc.DocumentDate : current.Last);
                }
                else
                {
                    items[line.ProductId] = (qty, 1, doc.DocumentDate);
                }
            }
        }

        var totalEstimatedLoss = 0m;
        var hasEstimatedLoss = false;
        var unestimatedCount = 0;

        var allItems = items
            .Select(kv =>
            {
                var name = names.TryGetValue(kv.Key, out var n) && !string.IsNullOrWhiteSpace(n)
                    ? n
                    : "منتج غير معروف";
                var purchased = 0m;
                var purchasedCost = 0m;
                if (purchaseTotals.TryGetValue(kv.Key, out var totals))
                {
                    purchased = totals.Quantity;
                    purchasedCost = totals.Cost;
                }

                decimal? ratio = purchased > 0m
                    ? Math.Round(kv.Value.Qty / purchased * 100m, 1, MidpointRounding.AwayFromZero)
                    : null;

                decimal? estimatedLoss = null;
                if (includeCosts && purchased > 0m)
                {
                    var weightedAverageCost = purchasedCost / purchased;
                    estimatedLoss = Math.Round(kv.Value.Qty * weightedAverageCost, 2, MidpointRounding.AwayFromZero);
                }

                if (includeCosts)
                {
                    if (estimatedLoss.HasValue)
                    {
                        totalEstimatedLoss += estimatedLoss.Value;
                        hasEstimatedLoss = true;
                    }
                    else
                    {
                        unestimatedCount++;
                    }
                }

                return new WasteMemoryInsightDto(
                    name,
                    kv.Value.Qty,
                    purchased,
                    ratio,
                    estimatedLoss,
                    kv.Value.Docs,
                    kv.Value.Last);
            })
            .ToList();

        var topItems = allItems
            .OrderByDescending(x => x.TotalQuantity)
            .ThenByDescending(x => x.LastWasteDate)
            .ThenBy(x => x.ProductName, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();

        return (
            topItems,
            includeCosts && hasEstimatedLoss
                ? Math.Round(totalEstimatedLoss, 2, MidpointRounding.AwayFromZero)
                : null,
            unestimatedCount);
    }
}
