namespace Wizz.Application.AI;

using Wizz.Domain;

/// <summary>ملخص حتمي لمورد، محسوب من مستندات الشراء غير الملغاة فقط.</summary>
public sealed record SupplierMemoryInsightDto(
    string SupplierName,
    int PurchaseCount,
    decimal TotalCost,
    DateOnly LastPurchaseDate);

/// <summary>ملخص حتمي لمادة متلفة/تالفة، محسوب من مستندات الإتلاف غير الملغاة فقط.</summary>
public sealed record WasteMemoryInsightDto(
    string ProductName,
    decimal TotalQuantity,
    int DocumentCount,
    DateOnly LastWasteDate);

/// <summary>ملخص الذاكرة المؤسسية المحلية للموردين والإتلاف.</summary>
public sealed record SupplierWasteMemoryDto(
    IReadOnlyList<SupplierMemoryInsightDto> Suppliers,
    IReadOnlyList<WasteMemoryInsightDto> Waste);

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
        int maxWaste = 5)
    {
        var suppliers = BuildSuppliers(purchases, windowStart, windowEnd, maxSuppliers);
        var waste = BuildWaste(wasteDocuments, productNames, windowStart, windowEnd, maxWaste);
        return new SupplierWasteMemoryDto(suppliers, waste);
    }

    private static IReadOnlyList<SupplierMemoryInsightDto> BuildSuppliers(
        IEnumerable<StockDocument>? purchases,
        DateOnly windowStart,
        DateOnly windowEnd,
        int max)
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
                g.SelectMany(d => d.Lines).Sum(l => l.LineCost ?? 0m),
                g.Max(d => d.DocumentDate)))
            .OrderByDescending(x => x.PurchaseCount)
            .ThenByDescending(x => x.LastPurchaseDate)
            .ThenBy(x => x.SupplierName, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();
    }

    private static IReadOnlyList<WasteMemoryInsightDto> BuildWaste(
        IEnumerable<StockDocument>? wasteDocuments,
        IReadOnlyDictionary<Guid, string>? productNames,
        DateOnly windowStart,
        DateOnly windowEnd,
        int max)
    {
        if (wasteDocuments is null || max <= 0)
        {
            return Array.Empty<WasteMemoryInsightDto>();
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

        return items
            .Select(kv =>
            {
                var name = names.TryGetValue(kv.Key, out var n) && !string.IsNullOrWhiteSpace(n)
                    ? n
                    : "منتج غير معروف";
                return new WasteMemoryInsightDto(name, kv.Value.Qty, kv.Value.Docs, kv.Value.Last);
            })
            .OrderByDescending(x => x.TotalQuantity)
            .ThenByDescending(x => x.LastWasteDate)
            .ThenBy(x => x.ProductName, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();
    }
}
