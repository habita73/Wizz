using Wizz.Application.Devices;
using Wizz.Application.DTOs;

namespace Wizz.Integration.Tests;

/// <summary>
/// اختبارات آلية ببيانات اصطناعية لتصنيف قراءة الباركود قبل أي إضافة للسلة.
/// لا تلمس قاعدة بيانات ولا كاميرا ولا متصفحًا.
/// </summary>
public sealed class BarcodeScanMatcherTests
{
    private static readonly ProductDto Apple = Product("تفاح", "611100000001");
    private static readonly ProductDto Tomato = Product("طماطم", "611100000002");
    private static readonly ProductDto Bread = Product("خبز", "990000000001");

    [Fact]
    public void ExactBarcode_IsMatched_Once()
    {
        var result = BarcodeScanMatcher.Match("611100000002", new[] { Apple, Tomato, Bread });

        Assert.Equal(BarcodeScanMatchStatus.Matched, result.Status);
        Assert.False(result.IsException);
        Assert.Equal("طماطم", result.Product!.Name);
        Assert.Empty(result.Candidates);
    }

    [Fact]
    public void UniquePartialBarcode_IsMatched()
    {
        var result = BarcodeScanMatcher.Match("9900", new[] { Apple, Tomato, Bread });

        Assert.Equal(BarcodeScanMatchStatus.Matched, result.Status);
        Assert.Equal("خبز", result.Product!.Name);
        Assert.False(result.IsException);
    }

    [Fact]
    public void MultiplePartialBarcodes_AreAmbiguous_AndNeverAddedAutomatically()
    {
        var result = BarcodeScanMatcher.Match("6111", new[] { Apple, Tomato, Bread });

        Assert.Equal(BarcodeScanMatchStatus.Ambiguous, result.Status);
        Assert.True(result.IsException);
        Assert.Null(result.Product);
        Assert.Equal(2, result.Candidates.Count);
        Assert.Contains(result.Candidates, p => p.Name == "تفاح");
        Assert.Contains(result.Candidates, p => p.Name == "طماطم");
    }

    [Fact]
    public void UnknownBarcode_HasNoCandidates()
    {
        var result = BarcodeScanMatcher.Match("000-غير-موجود", new[] { Apple, Tomato });

        Assert.Equal(BarcodeScanMatchStatus.Unknown, result.Status);
        Assert.True(result.IsException);
        Assert.Null(result.Product);
        Assert.Empty(result.Candidates);
    }

    [Fact]
    public void ExactBarcode_IsCaseInsensitive()
    {
        var result = BarcodeScanMatcher.Match("abc123", new[] { Product("حليب", "ABC123") });

        Assert.Equal(BarcodeScanMatchStatus.Matched, result.Status);
        Assert.Equal("حليب", result.Product!.Name);
    }

    [Fact]
    public void EmptyBarcode_IsUnknown()
    {
        var result = BarcodeScanMatcher.Match("   ", new[] { Apple });

        Assert.Equal(BarcodeScanMatchStatus.Unknown, result.Status);
        Assert.Equal(string.Empty, result.Code);
        Assert.Null(result.Product);
    }

    [Fact]
    public void ScanAckMessage_CarriesExceptionStatusToSimulator()
    {
        var json = """
                   {"type":"scan-ack","code":"6111","ok":false,"status":"ambiguous","reason":"awaiting-human-choice"}
                   """;

        var message = VirtualScanMessage.Parse(json);

        Assert.NotNull(message);
        Assert.Equal("scan-ack", message.Type);
        Assert.Equal("ambiguous", message.Status);
        Assert.Equal("awaiting-human-choice", message.Reason);
        Assert.False(message.Ok);
    }

    private static ProductDto Product(string name, string? barcode) => new(
        Guid.NewGuid(), name, barcode, null, 100m, 90m, false, true,
        Array.Empty<UnitOfMeasureDto>(), null);
}
