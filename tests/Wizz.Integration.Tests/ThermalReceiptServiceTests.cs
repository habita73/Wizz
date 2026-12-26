using Wizz.Application.DTOs;
using Wizz.Application.Receipts;

namespace Wizz.Integration.Tests;

/// <summary>اختبارات ببيانات اصطناعية لمخرج الإيصال الحراري بلا طابعة ولا قاعدة بيانات.</summary>
public sealed class ThermalReceiptServiceTests
{
    private readonly ThermalReceiptService _sut = new();

    private static ReceiptDto Receipt(
        decimal remaining = 0m,
        string productName = "أرز بسمتي",
        bool isCredit = false,
        decimal? cashTenderedAmount = null,
        decimal? cashChangeAmount = null,
        decimal? cashSettlementDifference = null) => new(
        Guid.NewGuid(),
        "SALE-0042",
        new DateTime(2026, 11, 21, 10, 30, 0, DateTimeKind.Local),
        new StoreDto(
            Guid.NewGuid(), "متجر النور", "شارع الاستقلال ١٤", "0550 12 34 56",
            "123456789012", "CR-2024-7781", true, "د.ج", "Africa/Algiers"),
        new[]
        {
            new ReceiptLineDto(productName, 2m, "كيس", 250.50m, 501m),
            new ReceiptLineDto("زيت زيتون", 1m, "عبوة", 400m, 400m)
        },
        901m, 1m, 900m, 900m - remaining, remaining,
        isCredit ? PaymentMethodDto.Credit : PaymentMethodDto.Cash,
        "أحمد كاشير", isCredit, isCredit ? new DateTime(2026, 12, 21) : null, null,
        cashTenderedAmount, cashChangeAmount, cashSettlementDifference);

    [Fact]
    public void BuildHtml_Uses80mmRtlAndStoreLetterhead()
    {
        var html = _sut.BuildHtml(Receipt());

        Assert.Contains("<html lang=\"ar\" dir=\"rtl\" data-page-width-px=\"302\">", html);
        Assert.Contains("@page{size:80mm auto;margin:0;}", html);
        Assert.Contains("متجر النور", html);
        Assert.Contains("شارع الاستقلال ١٤", html);
        Assert.Contains("هاتف: 0550 12 34 56", html);
        Assert.Contains("الرقم الجبائي: 123456789012", html);
        Assert.Contains("السجل التجاري: CR-2024-7781", html);
        Assert.Contains("وصل بيع — احتفظ به للمراجعة", html);
    }

    [Fact]
    public void BuildHtml_IncludesSaleLinesAndTotals()
    {
        var html = _sut.BuildHtml(Receipt(remaining: 150m));

        Assert.Contains("SALE-0042", html);
        Assert.Contains("أحمد كاشير", html);
        Assert.Contains("نقدي", html);
        Assert.Contains("أرز بسمتي", html);
        Assert.Contains("501.00 د.ج", html);
        Assert.Contains("2 كيس × 250.50 د.ج", html);
        Assert.Contains("901.00 د.ج", html);
        Assert.Contains("1.00 د.ج", html);
        Assert.Contains("900.00 د.ج", html);
        Assert.Contains("750.00 د.ج", html);
        Assert.Contains("المتبقي", html);
        Assert.Contains("150.00 د.ج", html);
        Assert.Contains("class=\"num\"", html);
    }

    [Fact]
    public void BuildHtml_OmitsRemainingWhenZero()
    {
        var html = _sut.BuildHtml(Receipt());

        Assert.DoesNotContain("المتبقي", html);
        Assert.Contains("900.00 د.ج", html);
    }

    [Fact]
    public void BuildHtml_ShowsCreditDueDate()
    {
        var html = _sut.BuildHtml(Receipt(remaining: 300m, isCredit: true));

        Assert.Contains("آجل", html);
        Assert.Contains("تاريخ الاستحقاق", html);
        Assert.Contains("2026-12-21", html);
        Assert.Contains("المتبقي", html);
    }

    [Fact]
    public void BuildHtml_EscapesHtmlInProductName()
    {
        var html = _sut.BuildHtml(Receipt(productName: "<script>alert('x')</script>"));

        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Fact]
    public void BuildText_KeepsArabicAndAllAmountsForDirectPrinting()
    {
        var text = _sut.BuildText(Receipt(remaining: 150m, isCredit: true));

        Assert.Contains("متجر النور", text);
        Assert.Contains("رقم البيع: SALE-0042", text);
        Assert.Contains("أرز بسمتي", text);
        Assert.Contains("2 كيس × 250.50 د.ج", text);
        Assert.Contains("501.00 د.ج", text);
        Assert.Contains("الإجمالي: 900.00 د.ج", text);
        Assert.Contains("المتبقي: 150.00 د.ج", text);
        Assert.Contains("آجل", text);
        Assert.Contains("2026-12-21", text);
        Assert.Contains("شكرًا لتعاملكم معنا", text);
    }

    [Fact]
    public void BuildText_IsPlainTextWithCrlfAndNoHtmlMarkup()
    {
        var text = _sut.BuildText(Receipt());

        Assert.DoesNotContain("<", text);
        Assert.Contains("\r\n", text);
        Assert.False(text.Contains('\n') && text.Replace("\r\n", string.Empty).Contains('\n'));
    }

    [Fact]
    public void ReceiptOutputs_IncludeExplicitNonLegalDisclaimer()
    {
        var receipt = Receipt();

        Assert.Contains(ThermalReceiptService.LegalDisclaimer, _sut.BuildHtml(receipt));
        Assert.Contains(ThermalReceiptService.LegalDisclaimer, _sut.BuildText(receipt));
        Assert.Contains(ThermalReceiptService.LegalDisclaimer, _sut.BuildTspl(receipt));
    }

    [Fact]
    public void BuildHtml_IncludesScannableQrAndOperationCode()
    {
        var receipt = Receipt();
        var html = _sut.BuildHtml(receipt);

        Assert.Contains("class=\"code\"", html);
        Assert.Contains("<svg", html);
        Assert.Contains("<path", html); // QR يُرسم بمسار واحد وليس أعمدة CODE128
        Assert.Contains(DocumentCode.BuildSaleCode(receipt.SaleNumber, receipt.SaleId), html);
    }

    [Fact]
    public void BuildText_IncludesOperationCodeForManualRecall()
    {
        var receipt = Receipt();
        var text = _sut.BuildText(receipt);

        Assert.Contains("رمز العملية: " + DocumentCode.BuildSaleCode(receipt.SaleNumber, receipt.SaleId), text);
    }

    [Fact]
    public void BuildTspl_UsesConfiguredPaperAndNativeQrCommand()
    {
        var receipt = Receipt();
        var tspl = _sut.BuildTspl(receipt, paperWidthMm: 58, cutLengthMm: 25);

        Assert.Contains("SIZE 58 mm,25 mm\r\n", tspl);
        Assert.Contains("GAP 0 mm,0 mm\r\n", tspl);
        Assert.Contains("CLS\r\n", tspl);
        Assert.Contains("QRCODE ", tspl);
        Assert.Contains(DocumentCode.BuildSaleCode(receipt.SaleNumber, receipt.SaleId), tspl);
        Assert.DoesNotContain("BARCODE ", tspl);
        Assert.Contains("PRINT 1\r\n", tspl);
    }

    [Fact]
    public void BuildTspl_ClampsOutOfRangePaperAndCutValues()
    {
        var tspl = _sut.BuildTspl(Receipt(), paperWidthMm: 500, cutLengthMm: 1);

        Assert.Contains("SIZE 120 mm,10 mm\r\n", tspl);
    }

    [Fact]
    public void BuildTspl_EscapesQuotesAndNewlinesInText()
    {
        var tspl = _sut.BuildTspl(Receipt(productName: "منتج \"خاص\"\nسطر ثانٍ"));

        Assert.DoesNotContain("\"منتج \"خاص\"", tspl);
        Assert.DoesNotContain("\nسطر ثانٍ", tspl);
        Assert.Contains("منتج 'خاص'", tspl);
    }

    [Fact]
    public void BuildHtml_IncludesCashTenderedChangeAndSmallSettlement()
    {
        var html = _sut.BuildHtml(Receipt(cashTenderedAmount: 910m, cashChangeAmount: 5m, cashSettlementDifference: 5m));

        Assert.Contains("المبلغ المستلم", html);
        Assert.Contains("910.00 د.ج", html);
        Assert.Contains("الباقي للزبون", html);
        Assert.Contains("5.00 د.ج", html);
        Assert.Contains("تسوية فروق صغيرة", html);
    }

    [Fact]
    public void BuildText_IncludesCashTenderedChangeAndSmallSettlement()
    {
        var text = _sut.BuildText(Receipt(cashTenderedAmount: 910m, cashChangeAmount: 5m, cashSettlementDifference: 5m));

        Assert.Contains("المبلغ المستلم: 910.00 د.ج", text);
        Assert.Contains("الباقي للزبون: 5.00 د.ج", text);
        Assert.Contains("تسوية فروق صغيرة: 5.00 د.ج", text);
    }

    [Fact]
    public void BuildTspl_IncludesCashTenderedChangeAndSmallSettlement()
    {
        var tspl = _sut.BuildTspl(Receipt(cashTenderedAmount: 910m, cashChangeAmount: 5m, cashSettlementDifference: 5m));

        Assert.Contains("المبلغ المستلم: 910.00", tspl);
        Assert.Contains("الباقي للزبون: 5.00", tspl);
        Assert.Contains("تسوية فروق صغيرة: 5.00", tspl);
    }

    private static readonly Guid ReturnId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static SalesReturnReceiptDto ReturnVoucher(string productName = "أرز بسمتي") => new(
        ReturnId,
        "MRB-2026-0003",
        "SALE-0042",
        new DateTime(2026, 12, 26, 9, 15, 0, DateTimeKind.Local),
        new StoreDto(
            Guid.NewGuid(), "متجر النور", "شارع الاستقلال ١٤", "0550 12 34 56",
            "123456789012", "CR-2024-7781", true, "د.ج", "Africa/Algiers"),
        new[]
        {
            new SalesReturnReceiptLineDto(productName, 2m, "كيس"),
            new SalesReturnReceiptLineDto("زيت زيتون", 1m, "عبوة")
        },
        "الزبون أرجع المنتج",
        "أحمد كاشير");

    [Fact]
    public void BuildSalesReturnHtml_Uses80mmRtlAndShowsReturnDetails()
    {
        var html = _sut.BuildSalesReturnHtml(ReturnVoucher());

        Assert.Contains("<html lang=\"ar\" dir=\"rtl\" data-page-width-px=\"302\">", html);
        Assert.Contains("@page{size:80mm auto;margin:0;}", html);
        Assert.Contains("متجر النور", html);
        Assert.Contains("سند مرتجع", html);
        Assert.Contains("MRB-2026-0003", html);
        Assert.Contains("SALE-0042", html);
        Assert.Contains("البيع الأصلي", html);
        Assert.Contains("أرز بسمتي", html);
        Assert.Contains("2 كيس", html);
        Assert.Contains("سبب المرتجع", html);
        Assert.Contains("الزبون أرجع المنتج", html);
        Assert.Contains("إرجاع مخزوني — لا يتضمن ردًا نقديًا", html);
        Assert.Contains("<svg xmlns=\"http://www.w3.org/2000/svg\"", html);
        Assert.Contains("WIZZ|RET|MRB-2026-0003|11111111222233334444555555555555", html);
    }

    [Fact]
    public void BuildSalesReturnHtml_EscapesHtmlAndIncludesNonLegalDisclaimer()
    {
        var html = _sut.BuildSalesReturnHtml(ReturnVoucher("<script>alert('x')</script>"));

        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains(ThermalReceiptService.LegalDisclaimer, html);
    }
}
