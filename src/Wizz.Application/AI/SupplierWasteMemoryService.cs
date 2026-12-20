namespace Wizz.Application.AI;

using Wizz.Application.Abstractions;
using Wizz.Application.UseCases.StockDocuments;
using Wizz.Domain;

/// <summary>
/// يقرأ ملخص الموردين والإتلاف من مستندات المخزون القائمة عند الطلب. للعرض فقط، بلا تخزين موازٍ.
/// </summary>
public sealed class SupplierWasteMemoryService
{
    private readonly IStockDocumentRepository _documents;
    private readonly IProductRepository _products;
    private readonly IStoreRepository _stores;

    public SupplierWasteMemoryService(
        IStockDocumentRepository documents,
        IProductRepository products,
        IStoreRepository stores)
    {
        _documents = documents;
        _products = products;
        _stores = stores;
    }

    public async Task<SupplierWasteMemoryDto> GetAsync(
        bool includeCosts = true,
        bool includeProfitLoss = true,
        CancellationToken ct = default)
    {
        var store = await _stores.GetAsync(ct);
        if (store is null)
        {
            return new SupplierWasteMemoryDto(Array.Empty<SupplierMemoryInsightDto>(), Array.Empty<WasteMemoryInsightDto>());
        }

        var today = StockWorkflow.Today(store);
        var from = today.AddDays(-90);
        var purchases = await _documents.GetByTypeAsync(StockDocumentType.Purchase, store.Id, from, today, includeVoided: false, ct);
        var waste = await _documents.GetByTypeAsync(StockDocumentType.Waste, store.Id, from, today, includeVoided: false, ct);

        var products = await _products.GetAllAsync(ct);
        var names = products.ToDictionary(p => p.Id, p => p.Name);

        return SupplierWasteMemoryRules.Build(
            purchases,
            waste,
            names,
            from,
            today,
            includeCosts: includeCosts,
            includeProfitLoss: includeProfitLoss);
    }
}
