namespace Wizz.Application.Receipts;

using System.Globalization;

/// <summary>نوع الرمز التعريفي المطبوع على المستند.</summary>
public enum PrintCodeKind
{
    /// <summary>باركود CODE128 — للمستندات الصغيرة مثل إيصال البيع.</summary>
    Barcode,
    /// <summary>رمز QR — للمستندات الأكبر.</summary>
    Qr
}

/// <summary>أنواع المستندات القابلة للطباعة، ويُستخدم لتحديد شكل الرمز.</summary>
public enum PrintableDocumentKind
{
    /// <summary>إيصال بيع حراري صغير.</summary>
    SaleReceipt,
    /// <summary>سند مرتجع بيع.</summary>
    SalesReturn,
    /// <summary>مستند أكبر (يُضاف لاحقًا).</summary>
    LargeDocument
}

/// <summary>
/// قاعدة العمل الثابتة: كل مستند مطبوع يحمل رمزًا تعريفيًا قابلًا للمسح يسمح باستدعاء العملية الأصلية.
/// يُحدَّد نوع الرمز بحسب نوع المستند، ويولّد الرمز محليًا دون مكتبات خارجية.
/// </summary>
public static class DocumentCode
{
    /// <summary>بادئة ثابتة تميّز رموز العمليات عن باركودات المنتجات.</summary>
    public const string Prefix = "WIZZ|";

    private const string SaleType = "SALE";
    private const string ReturnType = "RET";

    /// <summary>
    /// قاعدة اختيار شكل الرمز بحسب نوع المستند.
    /// رمز إيصال البيع ورمز سند المرتجع طويلان فلا يتسعان في CODE128 على ورق حراري 55/80 ملم؛
    /// لذا يُستخدم QR في كلا النوعين، ويبقى CODE128 متاحًا للرموز القصيرة.
    /// </summary>
    public static PrintCodeKind KindFor(PrintableDocumentKind document) => document switch
    {
        PrintableDocumentKind.SaleReceipt => PrintCodeKind.Qr,
        PrintableDocumentKind.SalesReturn => PrintCodeKind.Qr,
        PrintableDocumentKind.LargeDocument => PrintCodeKind.Qr,
        _ => PrintCodeKind.Qr
    };

    /// <summary>النص الكامل للرمز الذي يحمله مستند البيع.</summary>
    public static string BuildSaleCode(string saleNumber, Guid saleId)
        => $"WIZZ|{SaleType}|{saleNumber}|{saleId:N}";

    /// <summary>النص الكامل للرمز الذي يحمله سند المرتجع.</summary>
    public static string BuildReturnCode(string returnNumber, Guid returnId)
        => $"WIZZ|{ReturnType}|{returnNumber}|{returnId:N}";

    /// <summary>حمولة الباركود المختصرة: تكفي لمعرّف البيع وتُقرأ بسهولة على ورق 80 ملم.</summary>
    public static string BuildBarcodePayload(Guid saleId) => $"WIZZ|{SaleType}|{saleId:N}";

    /// <summary>
    /// يستخرج معرّف العملية من أي نص ممسوح. يقبل النص الكامل أو الحمولة المختصرة،
    /// ويرفض باركود المنتج العادي حتى لا تُضاف منتجات بالخطأ.
    /// </summary>
    public static bool TryParseSaleId(string? scanned, out Guid saleId)
        => TryParseOperationId(scanned, SaleType, out saleId);

    /// <summary>
    /// يستخرج معرّف مستند المرتجع من الرمز الممسوح (سند المرتجع).
    /// يرفض رموز البيع وباركودات المنتجات.
    /// </summary>
    public static bool TryParseReturnId(string? scanned, out Guid returnId)
        => TryParseOperationId(scanned, ReturnType, out returnId);

    private static bool TryParseOperationId(string? scanned, string expectedType, out Guid id)
    {
        id = Guid.Empty;
        if (string.IsNullOrWhiteSpace(scanned))
            return false;

        var parts = scanned.Trim().Split('|');
        if (parts.Length < 3 || !string.Equals(parts[0], "WIZZ", StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.Equals(parts[1], expectedType, StringComparison.OrdinalIgnoreCase))
            return false;

        var candidate = parts[^1];
        return Guid.TryParseExact(candidate, "N", out id) || Guid.TryParse(candidate, out id);
    }

    /// <summary>يبني رسم الرمز المناسب للمعاينة في المتصفح.</summary>
    public static string BuildSvg(Guid saleId, string saleNumber, PrintCodeKind kind)
    {
        if (kind == PrintCodeKind.Qr)
            return QrCodeSvg.Build(BuildSaleCode(saleNumber, saleId));
        return Code128Svg.Build(BuildBarcodePayload(saleId));
    }

    /// <summary>يبني رسم QR لسند المرتجع في المتصفح.</summary>
    public static string BuildReturnSvg(Guid returnId, string returnNumber)
        => QrCodeSvg.Build(BuildReturnCode(returnNumber, returnId));

    /// <summary>يبني أمر BARCODE الأصلي في TSPL-EZ.</summary>
    public static string BuildTsplBarcode(int x, int y, Guid saleId, int height = 50)
    {
        var payload = BuildBarcodePayload(saleId);
        return $"BARCODE {x},{y},\"128\",{height.ToString(CultureInfo.InvariantCulture)},0,0,2,2,\"{payload}\"\r\n";
    }

    /// <summary>يبني أمر QRCODE الأصلي في TSPL-EZ للمستندات الأكبر.</summary>
    public static string BuildTsplQr(int x, int y, string saleNumber, Guid saleId, int cell = 5)
        => $"QRCODE {x},{y},\"M\",{cell.ToString(CultureInfo.InvariantCulture)},0,\"{BuildSaleCode(saleNumber, saleId)}\"\r\n";
}
