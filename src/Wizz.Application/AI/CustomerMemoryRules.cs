namespace Wizz.Application.AI;

using Wizz.Domain;

/// <summary>ملخص حتمي لعادات زبون، محسوب من مستندات البيع المكتملة فقط.</summary>
public sealed record CustomerMemoryInsightDto(
    string CustomerName,
    int PurchaseCount,
    decimal TotalQuantity,
    DateOnly LastPurchaseDate,
    string TopProductName,
    decimal TopProductQuantity);

/// <summary>
/// قواعد الذاكرة المؤسسية المحلية: أرقام قابلة للتحقق من المستندات القائمة، بلا تعلم وبلا كتابة.
/// </summary>
public static class CustomerMemoryRules
{
    /// <summary>
    /// يبني ملخصًا لكل زبون له اسم في مبيعات مكتملة ضمن النافذة. أكثر مادة = أعلى كمية.
    /// </summary>
    public static IReadOnlyList<CustomerMemoryInsightDto> Build(
        IEnumerable<Sale>? sales,
        DateOnly windowStart,
        DateOnly windowEnd,
        int max = 5)
    {
        if (sales is null || max <= 0)
        {
            return Array.Empty<CustomerMemoryInsightDto>();
        }

        var insights = new List<CustomerMemoryInsightDto>();

        foreach (var group in sales
                     .Where(s => s.Status == SaleStatus.Completed
                                 && !string.IsNullOrWhiteSpace(s.CustomerName))
                     .GroupBy(s => s.CustomerName!.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var inWindow = group
                .Where(s => DateOnly.FromDateTime(s.SaleDate) >= windowStart
                            && DateOnly.FromDateTime(s.SaleDate) <= windowEnd)
                .ToList();
            if (inWindow.Count == 0)
            {
                continue;
            }

            var top = inWindow
                .SelectMany(s => s.Items)
                .Where(i => !string.IsNullOrWhiteSpace(i.Product?.Name))
                .GroupBy(i => i.Product!.Name.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new { Name = g.Key, Quantity = g.Sum(i => i.Quantity) })
                .OrderByDescending(x => x.Quantity)
                .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            if (top is null)
            {
                continue;
            }

            insights.Add(new CustomerMemoryInsightDto(
                group.Key,
                inWindow.Count,
                inWindow.Sum(s => s.Items.Sum(i => i.Quantity)),
                DateOnly.FromDateTime(inWindow.Max(s => s.SaleDate)),
                top.Name,
                top.Quantity));
        }

        return insights
            .OrderByDescending(i => i.PurchaseCount)
            .ThenByDescending(i => i.LastPurchaseDate)
            .ThenBy(i => i.CustomerName, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();
    }
}
