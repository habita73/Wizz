using System.Text.RegularExpressions;
using Wizz.Application.Receipts;

namespace Wizz.Integration.Tests;

/// <summary>اختبارات قاعدة الرمز التعريفي للمستندات المطبوعة ببيانات اصطناعية.</summary>
public sealed class DocumentCodeTests
{
    private static readonly Guid SaleId = Guid.Parse("9f8e7d6c-5b4a-3928-8776-655443322110");

    [Fact]
    public void KindFor_UsesQrForSaleReceiptReturnVoucherAndLargeDocument()
    {
        Assert.Equal(PrintCodeKind.Qr, DocumentCode.KindFor(PrintableDocumentKind.SaleReceipt));
        Assert.Equal(PrintCodeKind.Qr, DocumentCode.KindFor(PrintableDocumentKind.SalesReturn));
        Assert.Equal(PrintCodeKind.Qr, DocumentCode.KindFor(PrintableDocumentKind.LargeDocument));
    }

    [Fact]
    public void BuildReturnCode_HasStablePrefixAndIdentifier()
    {
        var code = DocumentCode.BuildReturnCode("MRB-2026-0003", SaleId);

        Assert.Equal("WIZZ|RET|MRB-2026-0003|9f8e7d6c5b4a39288776655443322110", code);
        Assert.True(DocumentCode.TryParseReturnId(code, out var parsed));
        Assert.Equal(SaleId, parsed);
        Assert.False(DocumentCode.TryParseSaleId(code, out _));
    }

    [Theory]
    [InlineData("WIZZ|RET|MRB-2026-0003|9f8e7d6c5b4a39288776655443322110")]
    [InlineData("WIZZ|RET|9f8e7d6c5b4a39288776655443322110")]
    [InlineData("wizz|ret|MRB-2026-0003|9f8e7d6c-5b4a-3928-8776-655443322110")]
    [InlineData("  WIZZ|RET|MRB-2026-0003|9f8e7d6c5b4a39288776655443322110  ")]
    public void TryParseReturnId_AcceptsReturnCodes(string scanned)
    {
        Assert.True(DocumentCode.TryParseReturnId(scanned, out var parsed));
        Assert.Equal(SaleId, parsed);
    }

    [Theory]
    [InlineData("123456789012")]
    [InlineData("WIZZ|SALE|2026/0042|9f8e7d6c5b4a39288776655443322110")]
    [InlineData("WIZZ|PRODUCT|9f8e7d6c5b4a39288776655443322110")]
    [InlineData("WIZZ|RET|MRB-2026-0003|not-a-guid")]
    [InlineData("")]
    [InlineData(null)]
    public void TryParseReturnId_RejectsSaleProductAndMalformedCodes(string? scanned)
    {
        Assert.False(DocumentCode.TryParseReturnId(scanned, out var parsed));
        Assert.Equal(Guid.Empty, parsed);
    }

    [Fact]
    public void BuildReturnSvg_ProducesQrSvg()
    {
        var svg = DocumentCode.BuildReturnSvg(SaleId, "MRB-2026-0003");

        Assert.StartsWith("<svg xmlns=\"http://www.w3.org/2000/svg\"", svg);
        Assert.Contains("<path", svg);
        Assert.Contains("fill=\"#000\"", svg);
    }

    [Fact]
    public void BuildSaleCode_HasStablePrefixAndIdentifier()
    {
        var code = DocumentCode.BuildSaleCode("2026/0042", SaleId);

        Assert.Equal("WIZZ|SALE|2026/0042|9f8e7d6c5b4a39288776655443322110", code);
    }

    [Fact]
    public void BuildBarcodePayload_IsShortEnoughFor80mmPaper()
    {
        var payload = DocumentCode.BuildBarcodePayload(SaleId);

        Assert.Equal("WIZZ|SALE|9f8e7d6c5b4a39288776655443322110", payload);
        Assert.True(payload.Length <= 48);
    }

    [Theory]
    [InlineData("WIZZ|SALE|2026/0042|9f8e7d6c5b4a39288776655443322110")]
    [InlineData("WIZZ|SALE|9f8e7d6c5b4a39288776655443322110")]
    [InlineData("wizz|sale|2026/0042|9f8e7d6c-5b4a-3928-8776-655443322110")]
    [InlineData("  WIZZ|SALE|2026/0042|9f8e7d6c5b4a39288776655443322110  ")]
    public void TryParseSaleId_AcceptsOperationCodes(string scanned)
    {
        Assert.True(DocumentCode.TryParseSaleId(scanned, out var parsed));
        Assert.Equal(SaleId, parsed);
    }

    [Theory]
    [InlineData("123456789012")]
    [InlineData("WIZZ|PRODUCT|9f8e7d6c5b4a39288776655443322110")]
    [InlineData("OTHER|SALE|9f8e7d6c5b4a39288776655443322110")]
    [InlineData("WIZZ|SALE|not-a-guid")]
    [InlineData("")]
    [InlineData(null)]
    public void TryParseSaleId_RejectsProductBarcodesAndMalformedCodes(string? scanned)
    {
        Assert.False(DocumentCode.TryParseSaleId(scanned, out var parsed));
        Assert.Equal(Guid.Empty, parsed);
    }

    [Fact]
    public void BuildSvg_ProducesScannableSvgForBothKinds()
    {
        var barcode = DocumentCode.BuildSvg(SaleId, "2026/0042", PrintCodeKind.Barcode);
        var qr = DocumentCode.BuildSvg(SaleId, "2026/0042", PrintCodeKind.Qr);

        Assert.StartsWith("<svg xmlns=\"http://www.w3.org/2000/svg\"", barcode);
        Assert.StartsWith("<svg xmlns=\"http://www.w3.org/2000/svg\"", qr);
        Assert.Contains("<rect", barcode); // CODE128 يُرسم بمستطيلات
        Assert.Contains("<path", qr);      // QR يُرسم بمسار واحد
        Assert.Contains("fill=\"#000\"", barcode);
        Assert.Contains("fill=\"#000\"", qr);
        Assert.NotEqual(barcode, qr);
    }

    [Fact]
    public void BuildSvg_Code128ViewBoxCoversAllBarsAndQuietZones()
    {
        var barcode = Code128Svg.Build("WIZZ|SALE|9f8e7d6c5b4a39288776655443322110");

        var viewBox = Regex.Match(barcode, "viewBox=\"0 0 (\\d+) 40\"");
        Assert.True(viewBox.Success);
        var width = int.Parse(viewBox.Groups[1].Value);
        var rightEdges = Regex.Matches(barcode, "<rect x=\"(\\d+)\"[^>]*width=\"(\\d+)\"")
            .Select(m => int.Parse(m.Groups[1].Value) + int.Parse(m.Groups[2].Value))
            .ToArray();

        Assert.NotEmpty(rightEdges);
        // آخر شريط يجب أن يتوقف قبل منطقة الهدوء اليمنى بعشر وحدات، لا أن يُقطع عند حافة الـviewBox.
        Assert.Equal(width - 10, rightEdges.Max());
    }

    [Fact]
    public void TsplCommands_UseNativeBarcodeAndQrInstructions()
    {
        var barcode = DocumentCode.BuildTsplBarcode(4, 120, SaleId);
        var qr = DocumentCode.BuildTsplQr(4, 120, "2026/0042", SaleId);

        Assert.StartsWith("BARCODE 4,120,\"128\",50,0,0,2,2,", barcode);
        Assert.Contains("WIZZ|SALE|9f8e7d6c5b4a39288776655443322110", barcode);
        Assert.EndsWith("\r\n", barcode);

        Assert.StartsWith("QRCODE 4,120,\"M\",5,0,", qr);
        Assert.Contains("WIZZ|SALE|2026/0042|9f8e7d6c5b4a39288776655443322110", qr);
        Assert.EndsWith("\r\n", qr);
    }
}
