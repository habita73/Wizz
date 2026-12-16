namespace Wizz.Application.UseCases.Sales;

using Wizz.Application.Abstractions;
using Wizz.Application.Common;
using Wizz.Application.DTOs;
using Wizz.Application.UseCases.StockDocuments;
using Wizz.Domain;

/// <summary>إنشاء عملية بيع جديدة.</summary>
public sealed class CreateSaleUseCase
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IProductRepository _products;

    public CreateSaleUseCase(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
        _products = unitOfWork.Products;
    }

    public async Task<Result<SaleDto>> ExecuteAsync(SaleInputDto input, Guid cashierId, CancellationToken ct = default)
    {
        if (input.OperationId.HasValue)
        {
            if (input.OperationId.Value == Guid.Empty)
                return Result<SaleDto>.Failure("مفتاح العملية غير صالح");

            var existing = await _unitOfWork.Sales.GetByOperationIdAsync(input.OperationId.Value, ct);
            if (existing != null)
                return Result<SaleDto>.Success(MapToDto(existing));
        }

        var errors = new List<string>();

        if (input.Lines == null || input.Lines.Count == 0)
            return Result<SaleDto>.Failure("يجب أن يتضمن البيع سطراً واحداً على الأقل");

        if (input.Discount < 0)
            return Result<SaleDto>.Failure("الخصم لا يمكن أن يكون سالباً");

        if (input.Paid < 0)
            return Result<SaleDto>.Failure("المبلغ المدفوع لا يمكن أن يكون سالباً");

        // التحقق من المنتجات وبناء الأسطر
        var items = new List<SaleItem>();
        foreach (var lineInput in input.Lines)
        {
            var product = await _products.GetByIdAsync(lineInput.ProductId, ct);
            if (product == null)
            {
                errors.Add($"منتج غير موجود: {lineInput.ProductId}");
                continue;
            }

            if (!product.IsActive)
            {
                errors.Add($"منتج غير نشط: {product.Name}");
                continue;
            }

            var unit = product.GetUnitById(lineInput.UnitId);
            if (unit == null)
            {
                errors.Add($"وحدة غير موجودة للمنتج: {product.Name}");
                continue;
            }

            var price = product.GetPrice(lineInput.UseWholesalePrice);
            var item = new SaleItem(lineInput.ProductId, lineInput.UnitId, lineInput.Quantity, price, lineInput.UseWholesalePrice);
            item.SetCatalog(product, unit);
            items.Add(item);
        }

        if (errors.Count > 0)
            return Result<SaleDto>.Failure(errors);

        // الحصول على المتجر (MVP: متجر واحد)
        var store = await _unitOfWork.Store.GetAsync(ct);
        if (store == null)
            return Result<SaleDto>.Failure("لم يتم إعداد المتجر بعد");

        // التحقق من البيع الآجل
        if (input.IsCreditSale && !store.AllowCreditSales)
            return Result<SaleDto>.Failure("البيع الآجل غير مفعل في إعدادات المتجر");

        if (input.IsCreditSale && input.DueDate == null)
            return Result<SaleDto>.Failure("تاريخ الاستحقاق مطلوب للبيع الآجل");

        // إنشاء البيع — البيع نفسه هو مستند الحركة، ولا يُنسخ إلى جدول ثانٍ.
        // InventoryApplied يحفظ هل خُصم المخزون فعلًا حتى لا يعيد الإلغاء كمية غير مخصومة.
        var ownsTransaction = await StockWorkflow.BeginIfNeededAsync(_unitOfWork, ct);

        Sale sale;

        try
        {
            // الفتح التلقائي: أول بيع لكاشير بلا وردية مفتوحة يفتح وردية داخل معاملة البيع نفسها.
            Guid? shiftId = null;
            if (cashierId != Guid.Empty)
            {
                var shift = await ShiftWorkflow.GetOrOpenAsync(_unitOfWork, store, cashierId, cashierId, ct);
                shiftId = shift.Id;
            }

            sale = new Sale(store.Id, cashierId, items, input.Discount, input.Paid,
                (PaymentMethod)input.PaymentMethod, input.IsCreditSale, input.DueDate,
                inventoryApplied: store.InventoryEnabled,
                customerName: input.IsCreditSale ? input.CustomerName : null,
                cashTenderedAmount: input.CashTenderedAmount,
                smallCashSettlementTolerance: store.SmallCashSettlementTolerance,
                operationId: input.OperationId);

            if (shiftId.HasValue)
                sale.AttachToShift(shiftId.Value);

            await _unitOfWork.Sales.AddAsync(sale, ct);

            // خصم المخزون تلقائياً عند تفعيل تتبع المخزون في المتجر.
            // يُسمح بالنقص (رصيد سالب) وفق سياسة المخزون المعتمدة.
            if (sale.InventoryApplied)
            {
                foreach (var item in sale.Items)
                {
                    var product = item.Product;
                    var unit = item.Unit;
                    if (product == null || unit == null || product.IsService) continue;

                    var baseQuantity = StockQuantity.ToBase(unit, item.Quantity);
                    if (baseQuantity == 0) continue;

                    product.ApplyStockChange(-baseQuantity);
                }
            }

            await _unitOfWork.SaveChangesAsync(ct);
            await StockWorkflow.CommitIfOwnedAsync(_unitOfWork, ownsTransaction, ct);
        }
        catch
        {
            await StockWorkflow.RollbackIfOwnedAsync(_unitOfWork, ownsTransaction, ct);

            // حماية إضافية من تكرار العملية: إذا وصل نفس مفتاح العملية بالتوازي،
            // يعيد قراءة البيع الموجود بدل فشل الإعادة.
            if (input.OperationId.HasValue)
            {
                var existingAfterConflict = await _unitOfWork.Sales.GetByOperationIdAsync(input.OperationId.Value, ct);
                if (existingAfterConflict != null)
                    return Result<SaleDto>.Success(MapToDto(existingAfterConflict));
            }

            throw;
        }

        return Result<SaleDto>.Success(MapToDto(sale));
    }

    private static SaleDto MapToDto(Sale sale) => new(
        sale.Id,
        sale.SaleDate,
        (SaleStatusDto)sale.Status,
        sale.Items.Select(i => new SaleLineDto(
            i.Id, i.ProductId, i.Product?.Name ?? "", i.Product?.Barcode,
            i.UnitId, i.Unit?.Name ?? "", i.Unit?.Symbol ?? "",
            i.Quantity, i.UnitPrice, i.LineTotal, i.IsWholesalePrice)).ToList(),
        sale.Subtotal, sale.Discount, sale.Total, sale.Paid, sale.Remaining,
        (PaymentMethodDto)sale.PaymentMethod, sale.IsCreditSale, sale.DueDate,
        sale.CashierId, null, sale.CustomerName,
        sale.CashTenderedAmount, sale.CashChangeAmount, sale.CashSettlementDifference);
}