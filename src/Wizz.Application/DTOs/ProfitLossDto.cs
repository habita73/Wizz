namespace Wizz.Application.DTOs;

/// <summary>
/// ملخص تقرير الأرباح والخسائر التقديري المحسوب لحظيًا من مستندات الفترة.
/// جميع الحقول النقدية nullable لأنها تُحجب (null) عند غياب صلاحية عرض الأرباح والخسائر،
/// أو تكون غير متاحة عند انعدام تكلفة شراء مرجّحة لبعض الأصناف.
/// </summary>
public sealed record ProfitLossReportDto(
    DateOnly From,
    DateOnly To,
    int SalesCount,
    int CancelledSalesCount,
    int SalesReturnDocumentCount,
    int WasteDocumentCount,
    decimal? SalesBeforeDiscount,
    decimal? Discounts,
    decimal? NetSales,
    decimal? EstimatedCostOfGoodsSold,
    decimal? EstimatedGrossProfit,
    decimal? EstimatedWasteLoss,
    decimal? EstimatedNetResult,
    int MissingCostSoldProductCount,
    int MissingCostWasteProductCount,
    bool IncludeProfitLoss,
    IReadOnlyList<ProfitLossProductRowDto> Products,
    IReadOnlyList<ProfitLossWasteRowDto> WasteItems);

/// <summary>سطر تكلفة المبيعات لصنف: الكميات بالوحدة الأساسية والتكلفة تقديرية بمتوسط الشراء.</summary>
public sealed record ProfitLossProductRowDto(
    string ProductName,
    decimal QuantitySold,
    decimal ReturnedQuantity,
    decimal NetQuantity,
    decimal? AveragePurchaseCost,
    decimal? EstimatedCostOfGoodsSold);

/// <summary>سطر خسارة الإتلاف لصنف: الكمية المتلفة وتقدير الخسارة بسعر الشراء.</summary>
public sealed record ProfitLossWasteRowDto(
    string ProductName,
    decimal WasteQuantity,
    decimal? AveragePurchaseCost,
    decimal? EstimatedLoss);
