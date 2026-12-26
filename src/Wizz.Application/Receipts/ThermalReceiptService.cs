namespace Wizz.Application.Receipts;

using System.Globalization;
using System.Net;
using System.Text;
using Wizz.Application.DTOs;

/// <summary>
/// يحوّل إيصال بيع محسوبًا إلى صفحة طباعة حرارية بعرض 80 ملم واتجاه عربي RTL.
/// لا يعيد حساب أي مبلغ؛ كل القيم مأخوذة من <see cref="ReceiptDto"/> كما وصلت.
/// لا يقرأ قاعدة بيانات ولا يتصل بأي جهاز؛ الطباعة تتم في المتصفح عبر wizzPrint.
/// </summary>
public sealed class ThermalReceiptService
{
    /// <summary>عرض الورقة الحرارية بالمليمتر.</summary>
    public const int PaperWidthMm = 80;

    /// <summary>تنبيه صريح بأن الإيصال ليس وثيقة قانونية قبل المراجعة المختصة.</summary>
    public const string LegalDisclaimer = "مستند غير قانوني — غير معتمد كفاتورة";

    /// <summary>عرض الإطار المطلوب لقياس الطباعة في المتصفح (96 بكسل/بوصة).</summary>
    public int PreviewWidthPx => (int)Math.Round(PaperWidthMm * 96.0 / 25.4);

    /// <summary>يبني صفحة إيصال جاهزة للطباعة في iframe المتصفح.</summary>
    public string BuildHtml(ReceiptDto receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);

        var currency = string.IsNullOrWhiteSpace(receipt.Store.Currency) ? "د.ج" : receipt.Store.Currency.Trim();
        var sb = new StringBuilder();

        sb.Append("<!doctype html><html lang=\"ar\" dir=\"rtl\" data-page-width-px=\"");
        sb.Append(PreviewWidthPx.ToString(CultureInfo.InvariantCulture));
        sb.Append("\"><head><meta charset=\"utf-8\">");
        sb.Append("<title>إيصال بيع ").Append(Encode(receipt.SaleNumber)).Append("</title>");
        sb.Append("<style>");
        AppendBaseStyles(sb);
        sb.Append("</style></head><body><div class=\"receipt\">");

        AppendStoreHeaderHtml(sb, receipt.Store);

        // بيانات العملية.
        sb.Append("<div class=\"row\"><span>رقم البيع</span><span class=\"num\">")
          .Append(Encode(receipt.SaleNumber)).Append("</span></div>");
        sb.Append("<div class=\"row\"><span>التاريخ</span><span class=\"num\">")
          .Append(Encode(Time(receipt.SaleDate))).Append("</span></div>");
        if (!string.IsNullOrWhiteSpace(receipt.CashierName))
            sb.Append("<div class=\"row\"><span>الكاشير</span><span>")
              .Append(Encode(receipt.CashierName)).Append("</span></div>");
        sb.Append("<div class=\"row\"><span>طريقة الدفع</span><span>")
          .Append(Encode(PaymentLabel(receipt.PaymentMethod))).Append("</span></div>");
        if (receipt.IsCreditSale && receipt.DueDate is { } due)
            sb.Append("<div class=\"row\"><span>تاريخ الاستحقاق</span><span class=\"num\">")
              .Append(Encode(due.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))).Append("</span></div>");
        sb.Append("<div class=\"rule\"></div>");

        // الأصناف.
        foreach (var line in receipt.Lines)
        {
            sb.Append("<div class=\"item row\"><span>").Append(Encode(line.ProductName)).Append("</span>");
            sb.Append("<span class=\"num\">").Append(Money(line.LineTotal, currency)).Append("</span></div>");
            sb.Append("<div class=\"item-detail row\"><span>")
              .Append(Encode(Quantity(line))).Append(" × ").Append(Money(line.UnitPrice, currency))
              .Append("</span></div>");
        }
        sb.Append("<div class=\"rule\"></div>");

        // الإجماليات — القيم كما وصلت في الإيصال.
        sb.Append(TotalRow("المجموع", receipt.Subtotal, currency));
        sb.Append(TotalRow("الخصم", receipt.Discount, currency));
        sb.Append("<div class=\"row grand\"><span>الإجمالي</span><span class=\"num\">")
          .Append(Money(receipt.Total, currency)).Append("</span></div>");
        sb.Append(TotalRow("المدفوع", receipt.Paid, currency));
        if (receipt.PaymentMethod == PaymentMethodDto.Cash && receipt.CashTenderedAmount.HasValue)
        {
            sb.Append(TotalRow("المبلغ المستلم", receipt.CashTenderedAmount.Value, currency));
            if (receipt.CashChangeAmount.HasValue)
                sb.Append(TotalRow("الباقي للزبون", receipt.CashChangeAmount.Value, currency));
            if (receipt.CashSettlementDifference.HasValue && receipt.CashSettlementDifference.Value != 0m)
                sb.Append(TotalRow("تسوية فروق صغيرة", receipt.CashSettlementDifference.Value, currency));
        }
        if (receipt.Remaining > 0)
            sb.Append(TotalRow("المتبقي", receipt.Remaining, currency));
        sb.Append("<div class=\"rule\"></div>");

        if (!string.IsNullOrWhiteSpace(receipt.Notes))
            sb.Append("<div class=\"note\">").Append(Encode(receipt.Notes)).Append("</div>");
        sb.Append("<div class=\"footer\">شكرًا لتعاملكم معنا</div>");
        sb.Append("<div class=\"footer note\">وصل بيع — احتفظ به للمراجعة</div>");
        sb.Append("<div class=\"footer note\">").Append(Encode(LegalDisclaimer)).Append("</div>");
        AppendOperationCodeHtml(sb, receipt);
        sb.Append("</div></body></html>");
        return sb.ToString();
    }

    /// <summary>
    /// يبني سند مرتجع جاهزًا للطباعة في نافذة المتصفح (80 ملم، عربي RTL).
    /// يعرض الكميات والسبب فقط؛ المرتجع مخزوني ولا يتضمن ردًا نقديًا.
    /// </summary>
    public string BuildSalesReturnHtml(SalesReturnReceiptDto voucher)
    {
        ArgumentNullException.ThrowIfNull(voucher);

        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"ar\" dir=\"rtl\" data-page-width-px=\"");
        sb.Append(PreviewWidthPx.ToString(CultureInfo.InvariantCulture));
        sb.Append("\"><head><meta charset=\"utf-8\">");
        sb.Append("<title>سند مرتجع ").Append(Encode(voucher.ReturnNumber)).Append("</title>");
        sb.Append("<style>");
        AppendBaseStyles(sb);
        sb.Append("</style></head><body><div class=\"receipt\">");

        AppendStoreHeaderHtml(sb, voucher.Store);

        sb.Append("<div class=\"row\"><span>رقم المرتجع</span><span class=\"num\">")
          .Append(Encode(voucher.ReturnNumber)).Append("</span></div>");
        sb.Append("<div class=\"row\"><span>البيع الأصلي</span><span class=\"num\">")
          .Append(Encode(voucher.SaleNumber)).Append("</span></div>");
        sb.Append("<div class=\"row\"><span>التاريخ</span><span class=\"num\">")
          .Append(Encode(Time(voucher.CreatedAt))).Append("</span></div>");
        if (!string.IsNullOrWhiteSpace(voucher.CashierName))
            sb.Append("<div class=\"row\"><span>المستخدم</span><span>")
              .Append(Encode(voucher.CashierName)).Append("</span></div>");
        sb.Append("<div class=\"rule\"></div>");

        foreach (var line in voucher.Lines)
        {
            sb.Append("<div class=\"item row\"><span>").Append(Encode(line.ProductName)).Append("</span>");
            sb.Append("<span class=\"num\">")
              .Append(line.Quantity.ToString("0.###", CultureInfo.InvariantCulture))
              .Append(" ").Append(Encode(line.UnitSymbol)).Append("</span></div>");
        }
        sb.Append("<div class=\"rule\"></div>");

        if (!string.IsNullOrWhiteSpace(voucher.Reason))
            sb.Append("<div class=\"note\"><strong>سبب المرتجع:</strong> ")
              .Append(Encode(voucher.Reason)).Append("</div>");

        sb.Append("<div class=\"footer note\">إرجاع مخزوني — لا يتضمن ردًا نقديًا</div>");
        sb.Append("<div class=\"footer note\">سند مرتجع — احتفظ به للمراجعة</div>");
        sb.Append("<div class=\"footer note\">").Append(Encode(LegalDisclaimer)).Append("</div>");
        AppendReturnOperationCodeHtml(sb, voucher);
        sb.Append("</div></body></html>");
        return sb.ToString();
    }

    /// <summary>
    /// يبني إيصالًا نصيًا بترميز UTF-8 للطباعة المباشرة على طابعة تجريبية.
    /// لا يعيد حساب أي مبلغ؛ كل القيم مأخوذة من <see cref="ReceiptDto"/> كما وصلت.
    /// يُرسل إلى الطابعة كما هو، فلا يُحوَّل إلى ANSI وبذلك لا تُفقد الحروف العربية.
    /// </summary>
    public string BuildText(ReceiptDto receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);

        const string nl = "\r\n";
        const int width = 32;
        var rule = new string('-', width);
        var currency = string.IsNullOrWhiteSpace(receipt.Store.Currency) ? "د.ج" : receipt.Store.Currency.Trim();
        var sb = new StringBuilder();

        sb.Append(Center(receipt.Store.Name, width)).Append(nl);
        if (!string.IsNullOrWhiteSpace(receipt.Store.Address))
            sb.Append(Center(receipt.Store.Address, width)).Append(nl);
        var contacts = new List<string>();
        if (!string.IsNullOrWhiteSpace(receipt.Store.Phone)) contacts.Add("هاتف: " + receipt.Store.Phone);
        if (!string.IsNullOrWhiteSpace(receipt.Store.TaxNumber)) contacts.Add("الرقم الجبائي: " + receipt.Store.TaxNumber);
        if (!string.IsNullOrWhiteSpace(receipt.Store.CommercialRegister)) contacts.Add("السجل التجاري: " + receipt.Store.CommercialRegister);
        if (contacts.Count > 0)
            sb.Append(string.Join(" · ", contacts)).Append(nl);
        sb.Append(rule).Append(nl);

        sb.Append("رقم البيع: ").Append(receipt.SaleNumber).Append(nl);
        sb.Append("التاريخ: ").Append(Time(receipt.SaleDate)).Append(nl);
        if (!string.IsNullOrWhiteSpace(receipt.CashierName))
            sb.Append("الكاشير: ").Append(receipt.CashierName).Append(nl);
        sb.Append("طريقة الدفع: ").Append(PaymentLabel(receipt.PaymentMethod)).Append(nl);
        if (receipt.IsCreditSale && receipt.DueDate is { } due)
            sb.Append("تاريخ الاستحقاق: ")
              .Append(due.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(nl);
        sb.Append(rule).Append(nl);

        foreach (var line in receipt.Lines)
        {
            sb.Append(line.ProductName).Append(nl);
            sb.Append("   ").Append(Quantity(line)).Append(" × ").Append(Money(line.UnitPrice, currency));
            sb.Append("   ").Append(Money(line.LineTotal, currency)).Append(nl);
        }
        sb.Append(rule).Append(nl);

        sb.Append("المجموع: ").Append(Money(receipt.Subtotal, currency)).Append(nl);
        sb.Append("الخصم: ").Append(Money(receipt.Discount, currency)).Append(nl);
        sb.Append("الإجمالي: ").Append(Money(receipt.Total, currency)).Append(nl);
        sb.Append("المدفوع: ").Append(Money(receipt.Paid, currency)).Append(nl);
        if (receipt.PaymentMethod == PaymentMethodDto.Cash && receipt.CashTenderedAmount.HasValue)
        {
            sb.Append("المبلغ المستلم: ").Append(Money(receipt.CashTenderedAmount.Value, currency)).Append(nl);
            if (receipt.CashChangeAmount.HasValue)
                sb.Append("الباقي للزبون: ").Append(Money(receipt.CashChangeAmount.Value, currency)).Append(nl);
            if (receipt.CashSettlementDifference.HasValue && receipt.CashSettlementDifference.Value != 0m)
                sb.Append("تسوية فروق صغيرة: ").Append(Money(receipt.CashSettlementDifference.Value, currency)).Append(nl);
        }
        if (receipt.Remaining > 0)
            sb.Append("المتبقي: ").Append(Money(receipt.Remaining, currency)).Append(nl);
        sb.Append(rule).Append(nl);

        if (!string.IsNullOrWhiteSpace(receipt.Notes))
            sb.Append(receipt.Notes).Append(nl);
        sb.Append("شكرًا لتعاملكم معنا").Append(nl);
        sb.Append("وصل بيع — احتفظ به للمراجعة").Append(nl);
        sb.Append(LegalDisclaimer).Append(nl);
        sb.Append("رمز العملية: ").Append(DocumentCode.BuildSaleCode(receipt.SaleNumber, receipt.SaleId)).Append(nl);
        return sb.ToString();
    }

    /// <summary>
    /// يبني إيصال TSPL-EZ للطباعة المباشرة على طابعات الباركود.
    /// رمز العملية يُطبع QR بأمر QRCODE الأصلي لأن طوله لا يتسع في CODE128 على الورق الحراري.
    /// عرض النص العربي في TSPL يعتمد على خط الطابعة ولم يُتحقق منه على جهاز حقيقي بعد.
    /// </summary>
    public string BuildTspl(ReceiptDto receipt, int paperWidthMm = 80, int cutLengthMm = 30)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        var currency = string.IsNullOrWhiteSpace(receipt.Store.Currency) ? "د.ج" : receipt.Store.Currency.Trim();
        var width = Math.Clamp(paperWidthMm, 40, 120);
        var cut = Math.Clamp(cutLengthMm, 10, 200);
        var sb = new StringBuilder();

        sb.Append("SIZE ").Append(width).Append(" mm,").Append(cut).Append(" mm\r\n");
        sb.Append("GAP 0 mm,0 mm\r\n");
        sb.Append("DIRECTION 1\r\n");
        sb.Append("CLS\r\n");

        var y = 8;
        sb.Append(Text(4, ref y, receipt.Store.Name, fontSize: 5));
        if (!string.IsNullOrWhiteSpace(receipt.Store.Address))
            sb.Append(Text(4, ref y, receipt.Store.Address));
        var contacts = new List<string>();
        if (!string.IsNullOrWhiteSpace(receipt.Store.Phone)) contacts.Add("هاتف: " + receipt.Store.Phone);
        if (!string.IsNullOrWhiteSpace(receipt.Store.TaxNumber)) contacts.Add("الرقم الجبائي: " + receipt.Store.TaxNumber);
        if (contacts.Count > 0) sb.Append(Text(4, ref y, string.Join(" · ", contacts)));
        sb.Append(Text(4, ref y, "رقم البيع: " + receipt.SaleNumber));
        sb.Append(Text(4, ref y, "التاريخ: " + Time(receipt.SaleDate)));
        if (!string.IsNullOrWhiteSpace(receipt.CashierName))
            sb.Append(Text(4, ref y, "الكاشير: " + receipt.CashierName));
        sb.Append(Text(4, ref y, "طريقة الدفع: " + PaymentLabel(receipt.PaymentMethod)));
        foreach (var line in receipt.Lines)
        {
            sb.Append(Text(4, ref y, line.ProductName));
            sb.Append(Text(4, ref y, Quantity(line) + " x " + Money(line.UnitPrice, currency) + " = " + Money(line.LineTotal, currency)));
        }
        sb.Append(Text(4, ref y, "المجموع: " + Money(receipt.Subtotal, currency)));
        sb.Append(Text(4, ref y, "الخصم: " + Money(receipt.Discount, currency)));
        sb.Append(Text(4, ref y, "الإجمالي: " + Money(receipt.Total, currency)));
        sb.Append(Text(4, ref y, "المدفوع: " + Money(receipt.Paid, currency)));
        if (receipt.Remaining > 0)
            sb.Append(Text(4, ref y, "المتبقي: " + Money(receipt.Remaining, currency)));
        if (receipt.PaymentMethod == PaymentMethodDto.Cash && receipt.CashTenderedAmount.HasValue)
        {
            sb.Append(Text(4, ref y, "المبلغ المستلم: " + Money(receipt.CashTenderedAmount.Value, currency)));
            if (receipt.CashChangeAmount.HasValue)
                sb.Append(Text(4, ref y, "الباقي للزبون: " + Money(receipt.CashChangeAmount.Value, currency)));
            if (receipt.CashSettlementDifference.HasValue && receipt.CashSettlementDifference.Value != 0m)
                sb.Append(Text(4, ref y, "تسوية فروق صغيرة: " + Money(receipt.CashSettlementDifference.Value, currency)));
        }

        y += 8;
        var codeKind = DocumentCode.KindFor(PrintableDocumentKind.SaleReceipt);
        if (codeKind == PrintCodeKind.Qr)
            sb.Append(DocumentCode.BuildTsplQr(4, y, receipt.SaleNumber, receipt.SaleId));
        else
            sb.Append(DocumentCode.BuildTsplBarcode(4, y, receipt.SaleId));
        sb.Append(Text(4, ref y, LegalDisclaimer, fontSize: 2));
        sb.Append("PRINT 1\r\n");
        return sb.ToString();
    }

    private static string Text(int x, ref int y, string value, int fontSize = 2)
    {
        var clean = SanitizeTspl(value);
        var line = $"TEXT {x},{y},\"1\",0,{fontSize},{fontSize},\"{clean}\"\r\n";
        y += fontSize * 12 + 8;
        return line;
    }

    private static string SanitizeTspl(string value)
        => value.Replace("\"", "'", StringComparison.Ordinal)
                .Replace("\r", " ", StringComparison.Ordinal)
                .Replace("\n", " ", StringComparison.Ordinal);

    private static void AppendOperationCodeHtml(StringBuilder sb, ReceiptDto receipt)
    {
        var svg = DocumentCode.BuildSvg(
            receipt.SaleId, receipt.SaleNumber,
            DocumentCode.KindFor(PrintableDocumentKind.SaleReceipt));
        if (string.IsNullOrEmpty(svg))
            return;
        sb.Append("<div class=\"code\">").Append(svg)
          .Append("<div class=\"code-text\">")
          .Append(Encode(DocumentCode.BuildSaleCode(receipt.SaleNumber, receipt.SaleId)))
          .Append("</div></div>");
    }

    private static void AppendReturnOperationCodeHtml(StringBuilder sb, SalesReturnReceiptDto voucher)
    {
        if (voucher.ReturnId == Guid.Empty)
            return;

        var svg = DocumentCode.BuildReturnSvg(voucher.ReturnId, voucher.ReturnNumber);
        if (string.IsNullOrEmpty(svg))
            return;
        sb.Append("<div class=\"code\">").Append(svg)
          .Append("<div class=\"code-text\">")
          .Append(Encode(DocumentCode.BuildReturnCode(voucher.ReturnNumber, voucher.ReturnId)))
          .Append("</div></div>");
    }

    private static void AppendBaseStyles(StringBuilder sb)
    {
        sb.Append("@page{size:80mm auto;margin:0;}");
        sb.Append("*{box-sizing:border-box;}html,body{margin:0;padding:0;background:#fff;}");
        sb.Append("body{font-family:Tahoma,'Segoe UI',Arial,sans-serif;font-size:11px;line-height:1.5;color:#000;direction:rtl;}");
        sb.Append(".receipt{width:80mm;padding:4mm 3mm;margin:0 auto;}");
        sb.Append(".center{text-align:center;}");
        sb.Append(".store{font-size:15px;font-weight:700;line-height:1.2;}");
        sb.Append(".line{font-size:10px;}");
        sb.Append(".rule{border-top:1px dashed #000;margin:6px 0;}");
        sb.Append(".row{display:flex;justify-content:space-between;gap:8px;}");
        sb.Append(".row>span:first-child{overflow-wrap:anywhere;}");
        sb.Append(".item{margin:3px 0;}");
        sb.Append(".item-detail{font-size:9.5px;color:#333;}");
        sb.Append(".num{direction:ltr;unicode-bidi:isolate;white-space:nowrap;font-variant-numeric:tabular-nums;}");
        sb.Append(".grand{font-weight:700;font-size:12px;}");
        sb.Append(".footer{text-align:center;margin-top:8px;font-size:10px;}");
        sb.Append(".note{font-size:9.5px;color:#333;}");
        sb.Append(".code{text-align:center;margin-top:10px;}");
        sb.Append(".code svg{display:block;margin:0 auto;max-width:100%;}");
        sb.Append(".code-text{direction:ltr;unicode-bidi:isolate;font-size:8px;overflow-wrap:anywhere;}");
    }

    private static void AppendStoreHeaderHtml(StringBuilder sb, StoreDto store)
    {
        sb.Append("<div class=\"center\"><div class=\"store\">").Append(Encode(store.Name)).Append("</div>");
        if (!string.IsNullOrWhiteSpace(store.Address))
            sb.Append("<div class=\"line\">").Append(Encode(store.Address)).Append("</div>");
        var contacts = new List<string>();
        if (!string.IsNullOrWhiteSpace(store.Phone)) contacts.Add("هاتف: " + store.Phone);
        if (!string.IsNullOrWhiteSpace(store.TaxNumber)) contacts.Add("الرقم الجبائي: " + store.TaxNumber);
        if (!string.IsNullOrWhiteSpace(store.CommercialRegister)) contacts.Add("السجل التجاري: " + store.CommercialRegister);
        if (contacts.Count > 0)
            sb.Append("<div class=\"line\">").Append(Encode(string.Join(" · ", contacts))).Append("</div>");
        sb.Append("</div><div class=\"rule\"></div>");
    }

    private static string Center(string value, int width)
    {
        var padding = Math.Max(0, width - value.Length) / 2;
        return new string(' ', padding) + value;
    }

    private static string TotalRow(string label, decimal value, string currency)
        => "<div class=\"row\"><span>" + Encode(label) + "</span><span class=\"num\">"
           + Money(value, currency) + "</span></div>";

    /// <summary>أرقام ثابتة بفاصلة عشرية ولاتينية كي تُقرأ بوضوح على الورقة الحرارية.</summary>
    private static string Money(decimal value, string currency)
        => value.ToString("0.00", CultureInfo.InvariantCulture) + " " + currency;

    private static string Quantity(ReceiptLineDto line)
        => line.Quantity.ToString("0.###", CultureInfo.InvariantCulture) + " " + line.UnitSymbol;

    private static string Time(DateTime value)
        => value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string PaymentLabel(PaymentMethodDto method) => method switch
    {
        PaymentMethodDto.Cash => "نقدي",
        PaymentMethodDto.Card => "بطاقة",
        PaymentMethodDto.Credit => "آجل",
        PaymentMethodDto.Mobile => "دفع عبر الهاتف",
        PaymentMethodDto.Mixed => "مختلط",
        _ => "غير محدد"
    };

    private static string Encode(string? value)
        => value is null ? string.Empty : WebUtility.HtmlEncode(value);
}
