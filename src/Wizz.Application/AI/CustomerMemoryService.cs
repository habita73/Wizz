namespace Wizz.Application.AI;

using Wizz.Application.Abstractions;
using Wizz.Application.UseCases.StockDocuments;
using Wizz.Domain;

/// <summary>
/// يقرأ ملخصات عادات الزبائن من مستندات البيع القائمة عند الطلب. للعرض فقط، بلا تخزين موازٍ.
/// </summary>
public sealed class CustomerMemoryService
{
    private readonly ISaleRepository _sales;
    private readonly IStoreRepository _stores;

    public CustomerMemoryService(ISaleRepository sales, IStoreRepository stores)
    {
        _sales = sales;
        _stores = stores;
    }

    public async Task<IReadOnlyList<CustomerMemoryInsightDto>> GetAsync(CancellationToken ct = default)
    {
        var store = await _stores.GetAsync(ct);
        if (store is null)
        {
            return Array.Empty<CustomerMemoryInsightDto>();
        }

        var today = StockWorkflow.Today(store);
        var from = today.AddDays(-90).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var to = today.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var sales = await _sales.GetByDateRangeAsync(from, to, ct);

        return CustomerMemoryRules.Build(sales, today.AddDays(-90), today);
    }
}
