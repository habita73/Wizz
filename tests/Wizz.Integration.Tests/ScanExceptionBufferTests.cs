using Wizz.Application.Devices;
using Wizz.Application.DTOs;

namespace Wizz.Integration.Tests;

/// <summary>
/// اختبارات آلية ببيانات اصطناعية لذاكرة استثناءات المسح في شاشة البيع.
/// لا تلمس قاعدة بيانات ولا كاميرا ولا متصفحًا.
/// </summary>
public sealed class ScanExceptionBufferTests
{
    [Fact]
    public void Add_KeepsLatestExceptionsFirst()
    {
        var buffer = new ScanExceptionBuffer();

        buffer.Add(Unknown("AAA"));
        buffer.Add(Unknown("BBB"));

        Assert.Equal(2, buffer.Items.Count);
        Assert.Equal("BBB", buffer.Items[0].Code);
        Assert.Equal("AAA", buffer.Items[1].Code);
    }

    [Fact]
    public void Add_SameCodeTwice_DoesNotDuplicate()
    {
        var buffer = new ScanExceptionBuffer();

        buffer.Add(Unknown("AAA"));
        buffer.Add(Ambiguous("aaa"));

        Assert.Single(buffer.Items);
        Assert.Equal(BarcodeScanMatchStatus.Ambiguous, buffer.Items[0].Status);
    }

    [Fact]
    public void Add_RespectsCapacity()
    {
        var buffer = new ScanExceptionBuffer(2);

        buffer.Add(Unknown("A"));
        buffer.Add(Unknown("B"));
        buffer.Add(Unknown("C"));

        Assert.Equal(2, buffer.Items.Count);
        Assert.Equal("C", buffer.Items[0].Code);
        Assert.Equal("B", buffer.Items[1].Code);
        Assert.DoesNotContain(buffer.Items, x => x.Code == "A");
    }

    [Fact]
    public void Remove_IgnoresCase_AndClear_EmptiesBuffer()
    {
        var buffer = new ScanExceptionBuffer();

        buffer.Add(Unknown("ABC"));
        buffer.Remove("abc");

        Assert.Empty(buffer.Items);

        buffer.Add(Unknown("XYZ"));
        buffer.Clear();

        Assert.Empty(buffer.Items);
    }

    [Fact]
    public void Add_IgnoresMatchedResult()
    {
        var buffer = new ScanExceptionBuffer();
        var product = new ProductDto(
            Guid.NewGuid(), "حليب", "123", null, 10m, 9m, false, true,
            Array.Empty<UnitOfMeasureDto>(), null);
        var matched = new BarcodeScanMatchResult(
            BarcodeScanMatchStatus.Matched, "123", product, Array.Empty<ProductDto>());

        buffer.Add(matched);

        Assert.Empty(buffer.Items);
    }

    private static BarcodeScanMatchResult Unknown(string code) =>
        new(BarcodeScanMatchStatus.Unknown, code, null, Array.Empty<ProductDto>());

    private static BarcodeScanMatchResult Ambiguous(string code) =>
        new(BarcodeScanMatchStatus.Ambiguous, code, null, Array.Empty<ProductDto>());
}
