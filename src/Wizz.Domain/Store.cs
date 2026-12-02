namespace Wizz.Domain;

/// <summary>المتجر — بيانات النشاط التجاري والإعدادات المحلية.</summary>
public sealed class Store
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = default!;
    public string? Address { get; private set; }
    public string? Phone { get; private set; }
    public string? TaxNumber { get; private set; }
    public string? CommercialRegister { get; private set; }
    public bool AllowCreditSales { get; private set; }
    public bool InventoryEnabled { get; private set; } = true;

    /// <summary>تفعيل وحدة الصندوق وعدّ النقدية. تعطيلها يعيد إغلاق الوردية إلى سلوكه السابق.</summary>
    public bool CashDrawerEnabled { get; private set; } = true;

    /// <summary>حدّ فرق الإغلاق الذي لا يتطلب ملاحظة (منزلتان عشريتان، افتراضي صفر).</summary>
    public decimal CashDifferenceTolerance { get; private set; }

    /// <summary>حدّ تسوية الفروق النقدية الصغيرة على مستوى البيع (منزلتان عشريتان، افتراضي 10 د.ج).</summary>
    public decimal SmallCashSettlementTolerance { get; private set; } = 10m;

    /// <summary>عدد أرقام السنة في رقم المستند: 2 أو 4 (الافتراضي 4).</summary>
    public int DocumentYearDigits { get; private set; } = 4;

    /// <summary>اسم طابور Windows للطباعة المباشرة؛ القيمة الفارغة تعني طابعة النظام الافتراضية.</summary>
    public string PrinterName { get; private set; } = "";

    /// <summary>بروتوكول الطباعة المباشرة: Utf8 (نص) أو Tspl (أوامر TSPL-EZ).</summary>
    public string PrintProtocol { get; private set; } = "Utf8";

    /// <summary>عرض الورقة الحرارية بالمليمتر.</summary>
    public int PaperWidthMm { get; private set; } = 80;

    /// <summary>طول القص بعد كل طباعة TSPL بالمليمتر.</summary>
    public int CutLengthMm { get; private set; } = 30;

    public string Currency { get; private set; } = "DZD";
    public string TimeZone { get; private set; } = "Africa/Algiers";
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }

    private Store() { } // EF Core

    public Store(
        string name,
        string? address = null,
        string? phone = null,
        string? taxNumber = null,
        string? commercialRegister = null,
        bool allowCreditSales = false,
        string currency = "DZD",
        bool inventoryEnabled = true,
        int documentYearDigits = 4,
        bool cashDrawerEnabled = true,
        decimal cashDifferenceTolerance = 0,
        string? printerName = null,
        string? printProtocol = null,
        int paperWidthMm = 80,
        int cutLengthMm = 30,
        decimal smallCashSettlementTolerance = 10m)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("اسم المتجر مطلوب", nameof(name));
        if (string.IsNullOrWhiteSpace(currency)) throw new ArgumentException("العملة مطلوبة", nameof(currency));
        if (cashDifferenceTolerance < 0)
            throw new ArgumentOutOfRangeException(nameof(cashDifferenceTolerance), "حدّ فرق الصندوق لا يمكن أن يكون سالبًا");
        Money.RequireAtMostTwoDecimalPlaces(cashDifferenceTolerance, nameof(cashDifferenceTolerance));
        if (smallCashSettlementTolerance < 0)
            throw new ArgumentOutOfRangeException(nameof(smallCashSettlementTolerance), "حدّ تسوية الفروق الصغيرة لا يمكن أن يكون سالبًا");
        Money.RequireAtMostTwoDecimalPlaces(smallCashSettlementTolerance, nameof(smallCashSettlementTolerance));
        RequireValidYearDigits(documentYearDigits, nameof(documentYearDigits));
        RequireValidPrintSettings(printProtocol, paperWidthMm, cutLengthMm);

        Id = Guid.NewGuid();
        Name = name.Trim();
        Address = Normalize(address);
        Phone = Normalize(phone);
        TaxNumber = Normalize(taxNumber);
        CommercialRegister = Normalize(commercialRegister);
        AllowCreditSales = allowCreditSales;
        InventoryEnabled = inventoryEnabled;
        DocumentYearDigits = documentYearDigits;
        CashDrawerEnabled = cashDrawerEnabled;
        CashDifferenceTolerance = Money.Round(cashDifferenceTolerance);
        SmallCashSettlementTolerance = Money.Round(smallCashSettlementTolerance);
        PrinterName = string.IsNullOrWhiteSpace(printerName) ? "" : printerName.Trim();
        PrintProtocol = NormalizeProtocol(printProtocol);
        PaperWidthMm = paperWidthMm;
        CutLengthMm = cutLengthMm;
        Currency = currency.Trim().ToUpperInvariant();
        CreatedAt = DateTime.UtcNow;
    }

    /// <summary>تحديث إعدادات المتجر القابلة للتغيير.</summary>
    public void UpdateSettings(
        string name,
        string? address,
        string? phone,
        string? taxNumber,
        string? commercialRegister,
        bool allowCreditSales,
        string? currency = null,
        string? timeZone = null,
        bool inventoryEnabled = true,
        int? documentYearDigits = null,
        bool? cashDrawerEnabled = null,
        decimal? cashDifferenceTolerance = null,
        string? printerName = null,
        string? printProtocol = null,
        int? paperWidthMm = null,
        int? cutLengthMm = null,
        decimal? smallCashSettlementTolerance = null)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("اسم المتجر مطلوب", nameof(name));
        if (documentYearDigits.HasValue)
            RequireValidYearDigits(documentYearDigits.Value, nameof(documentYearDigits));
        if (cashDifferenceTolerance.HasValue)
        {
            if (cashDifferenceTolerance.Value < 0)
                throw new ArgumentOutOfRangeException(nameof(cashDifferenceTolerance), "حدّ فرق الصندوق لا يمكن أن يكون سالبًا");
            Money.RequireAtMostTwoDecimalPlaces(cashDifferenceTolerance.Value, nameof(cashDifferenceTolerance));
        }
        if (smallCashSettlementTolerance.HasValue)
        {
            if (smallCashSettlementTolerance.Value < 0)
                throw new ArgumentOutOfRangeException(nameof(smallCashSettlementTolerance), "حدّ تسوية الفروق الصغيرة لا يمكن أن يكون سالبًا");
            Money.RequireAtMostTwoDecimalPlaces(smallCashSettlementTolerance.Value, nameof(smallCashSettlementTolerance));
        }
        if (printerName is not null || printProtocol is not null || paperWidthMm.HasValue || cutLengthMm.HasValue)
            RequireValidPrintSettings(printProtocol, paperWidthMm ?? PaperWidthMm, cutLengthMm ?? CutLengthMm);

        Name = name.Trim();
        Address = Normalize(address);
        Phone = Normalize(phone);
        TaxNumber = Normalize(taxNumber);
        CommercialRegister = Normalize(commercialRegister);
        AllowCreditSales = allowCreditSales;
        InventoryEnabled = inventoryEnabled;
        if (documentYearDigits.HasValue)
            DocumentYearDigits = documentYearDigits.Value;
        if (cashDrawerEnabled.HasValue)
            CashDrawerEnabled = cashDrawerEnabled.Value;
        if (cashDifferenceTolerance.HasValue)
            CashDifferenceTolerance = Money.Round(cashDifferenceTolerance.Value);
        if (smallCashSettlementTolerance.HasValue)
            SmallCashSettlementTolerance = Money.Round(smallCashSettlementTolerance.Value);

        if (printerName is not null)
            PrinterName = string.IsNullOrWhiteSpace(printerName) ? "" : printerName.Trim();
        if (printProtocol is not null)
            PrintProtocol = NormalizeProtocol(printProtocol);
        if (paperWidthMm.HasValue)
            PaperWidthMm = paperWidthMm.Value;
        if (cutLengthMm.HasValue)
            CutLengthMm = cutLengthMm.Value;

        if (!string.IsNullOrWhiteSpace(currency))
        {
            Currency = currency.Trim().ToUpperInvariant();
        }

        if (!string.IsNullOrWhiteSpace(timeZone))
        {
            TimeZone = timeZone.Trim();
        }

        UpdatedAt = DateTime.UtcNow;
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string NormalizeProtocol(string? protocol)
        => string.Equals(protocol, "Tspl", StringComparison.OrdinalIgnoreCase) ? "Tspl" : "Utf8";

    private static void RequireValidPrintSettings(string? protocol, int paperWidthMm, int cutLengthMm)
    {
        if (protocol is not null &&
            !string.Equals(protocol, "Utf8", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(protocol, "Tspl", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentOutOfRangeException(nameof(protocol), "بروتوكول الطباعة غير معروف");
        if (paperWidthMm is < 40 or > 120)
            throw new ArgumentOutOfRangeException(nameof(paperWidthMm), "عرض الورقة يجب أن يكون بين 40 و120 ملم");
        if (cutLengthMm is < 10 or > 200)
            throw new ArgumentOutOfRangeException(nameof(cutLengthMm), "طول القص يجب أن يكون بين 10 و200 ملم");
    }

    private static void RequireValidYearDigits(int value, string paramName)
    {
        if (value is not (2 or 4))
            throw new ArgumentOutOfRangeException(paramName, "عدد أرقام السنة يجب أن يكون 2 أو 4");
    }
}
