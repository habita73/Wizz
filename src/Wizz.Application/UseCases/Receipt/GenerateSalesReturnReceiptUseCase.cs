namespace Wizz.Application.UseCases.Receipt;

using Wizz.Application.Abstractions;
using Wizz.Application.Common;
using Wizz.Application.DTOs;
using Wizz.Domain;

/// <summary>
/// يعيد بناء سند مرتجع للطباعة من مستند مخزون موجود — يُستخدم عند مسح رمز QR لسند المرتجع
/// لاستدعاء العملية وإتاحة إعادة طباعة السند. بلا مبالغ لأن المرتجع مخزوني فقط.
/// </summary>
public sealed class GenerateSalesReturnReceiptUseCase
{
    private readonly IStockDocumentRepository _stockDocuments;
    private readonly IProductRepository _products;
    private readonly IStoreRepository _store;
    private readonly IUserRepository _users;
    private readonly ISaleRepository _sales;

    public GenerateSalesReturnReceiptUseCase(
        IStockDocumentRepository stockDocuments,
        IProductRepository products,
        IStoreRepository store,
        IUserRepository users,
        ISaleRepository sales)
    {
        _stockDocuments = stockDocuments;
        _products = products;
        _store = store;
        _users = users;
        _sales = sales;
    }

    public async Task<Result<SalesReturnReceiptDto>> ExecuteAsync(Guid returnDocumentId, CancellationToken ct = default)
    {
        var document = await _stockDocuments.GetByIdAsync(returnDocumentId, ct);
        if (document is null || document.Type != StockDocumentType.SalesReturn)
            return Result<SalesReturnReceiptDto>.Failure("مستند المرتجع غير موجود");

        var store = await _store.GetAsync(ct);
        if (store is null)
            return Result<SalesReturnReceiptDto>.Failure("لم يتم إعداد المتجر");

        var saleNumber = "—";
        if (document.ReferenceSaleId is Guid saleId)
        {
            var sale = await _sales.GetByIdAsync(saleId, ct);
            if (sale is not null)
                saleNumber = sale.Id.ToString("N")[..8].ToUpperInvariant();
        }

        var productCache = new Dictionary<Guid, Product?>();
        var lines = new List<SalesReturnReceiptLineDto>();
        foreach (var line in document.Lines)
        {
            if (!productCache.TryGetValue(line.ProductId, out var product))
            {
                product = await _products.GetByIdAsync(line.ProductId, ct);
                productCache[line.ProductId] = product;
            }

            var unitSymbol = product?.GetUnitById(line.UnitId)?.Symbol ?? "وحدة";
            lines.Add(new SalesReturnReceiptLineDto(
                product?.Name ?? "منتج غير معروف",
                line.Quantity,
                unitSymbol));
        }

        string? cashierName = null;
        if (document.CreatedByUserId is Guid userId)
        {
            var user = await _users.GetByIdAsync(userId, ct);
            cashierName = user?.Username;
        }

        var receipt = new SalesReturnReceiptDto(
            document.Id,
            document.Number,
            saleNumber,
            document.CreatedAt,
            new StoreDto(store.Id, store.Name, store.Address, store.Phone, store.TaxNumber, store.CommercialRegister,
                store.AllowCreditSales, store.Currency, store.TimeZone, store.InventoryEnabled,
                store.CashDrawerEnabled, store.CashDifferenceTolerance,
                store.PrinterName, store.PrintProtocol, store.PaperWidthMm, store.CutLengthMm,
                store.SmallCashSettlementTolerance),
            lines,
            document.Reason,
            cashierName);

        return Result<SalesReturnReceiptDto>.Success(receipt);
    }
}
