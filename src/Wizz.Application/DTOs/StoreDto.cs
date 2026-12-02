namespace Wizz.Application.DTOs;

/// <summary>إعدادات المتجر.</summary>
public sealed record StoreDto(
    Guid Id,
    string Name,
    string? Address,
    string? Phone,
    string? TaxNumber,
    string? CommercialRegister,
    bool AllowCreditSales,
    string Currency,
    string TimeZone,
    bool InventoryEnabled = true,
    bool CashDrawerEnabled = true,
    decimal CashDifferenceTolerance = 0m,
    string PrinterName = "",
    string PrintProtocol = "Utf8",
    int PaperWidthMm = 80,
    int CutLengthMm = 30,
    decimal SmallCashSettlementTolerance = 10m
);

/// <summary>إدخال إعدادات المتجر.</summary>
public sealed record StoreInputDto(
    string Name,
    string? Address,
    string? Phone,
    string? TaxNumber,
    string? CommercialRegister,
    bool AllowCreditSales,
    bool InventoryEnabled = true,
    bool CashDrawerEnabled = true,
    decimal CashDifferenceTolerance = 0m,
    string? PrinterName = null,
    string? PrintProtocol = null,
    int? PaperWidthMm = null,
    int? CutLengthMm = null,
    decimal? SmallCashSettlementTolerance = null
);