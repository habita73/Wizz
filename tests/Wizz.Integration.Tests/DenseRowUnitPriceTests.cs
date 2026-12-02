using Wizz.Application.AI.Perception;

namespace Wizz.Integration.Tests;

/// <summary>اختبارات ببيانات اصطناعية: سعر الوحدة هو القراءة الأساسية في صف الوصل المكتظ.</summary>
public sealed class DenseRowUnitPriceTests
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<decimal>> NoKnownProducts =
        new Dictionary<string, IReadOnlyList<decimal>>(StringComparer.Ordinal);

    [Fact]
    public void QuantityBeforeUnit_UnitPriceBecomesPrimary()
    {
        var primary = Primary("تفاح أحمر 240.00 كغ 450.00 450.00");

        Assert.Equal("تفاح احمر", primary.ProductName);
        Assert.Equal(450m, primary.Price);
    }

    [Fact]
    public void RowNumberAndQuantity_UnitPriceBecomesPrimary()
    {
        var primary = Primary("5 قهوة مطحونة 1 كغ 950.00 950.00");

        Assert.Equal("قهوه مطحونه", primary.ProductName);
        Assert.Equal(950m, primary.Price);
    }

    [Fact]
    public void UnitWordAfterPrices_ExistingUnitPriceStaysAvailable()
    {
        var candidates = PerceptionCandidateExtractor.Extract("240.00 120.00 حبة 2.000 حليب معقم");

        Assert.Contains(candidates, c => c.ProductName == "حليب معقم" && c.Price == 120m);
        Assert.DoesNotContain(candidates, c => c.Price == 2m);
    }

    [Fact]
    public void NoUnitWord_KeepsFirstPriceBehavior()
    {
        var primary = Primary("خبز 5.00 7.50");

        Assert.Equal(5m, primary.Price);
    }

    private static PerceptionCandidate Primary(string text)
    {
        var groups = PerceptionCandidateExtractor.ExtractGroups(text);
        var (primaries, _) = PerceptionCandidateExtractor.SelectPrimaryReadings(groups, NoKnownProducts);
        return Assert.Single(primaries);
    }
}
