using Wizz.Application.DTOs;

namespace Wizz.Application.Devices;

/// <summary>حالة مطابقة الرمز المقروء مقابل منتجات المتجر.</summary>
public enum BarcodeScanMatchStatus
{
    /// <summary>تطابق تام للباركود — تُضاف المادة بلا سؤال.</summary>
    Matched,

    /// <summary>لا يوجد أي تطابق — استثناء يحتاج قرار الكاشير.</summary>
    Unknown,

    /// <summary>تطابق جزئي وحيد — استثناء يحتاج اختيار الكاشير ولا يُضاف تلقائيًا.</summary>
    Partial,

    /// <summary>أكثر من تطابق جزئي — استثناء يحتاج اختيار الكاشير.</summary>
    Ambiguous
}

/// <summary>نتيجة المطابقة؛ الاستثناءات لا تُضاف إلى السلة قبل تدخّل الإنسان.</summary>
public sealed record BarcodeScanMatchResult(
    BarcodeScanMatchStatus Status,
    string Code,
    ProductDto? Product,
    IReadOnlyList<ProductDto> Candidates)
{
    /// <summary>هل النتيجة استثناء يُعرض في شاشة البيع؟</summary>
    public bool IsException => Status != BarcodeScanMatchStatus.Matched;
}

/// <summary>
/// تصنيف حتمي لقراءة الباركود: مطابق، غير معروف، أو تطابق جزئي يحتاج اختيار الكاشير.
/// الإضافة التلقائية تكون بالرمز الكامل فقط؛ التطابق الجزئي لا يُضاف تلقائيًا.
/// بلا قاعدة بيانات جديدة وبلا كتابة؛ يستقبل قائمة المنتجات الحالية فقط.
/// </summary>
public static class BarcodeScanMatcher
{
    /// <summary>يطابق الرمز حرفيًا أولًا؛ أي تطابق جزئي (وحيد أو متعدد) يُعدّ استثناءً لا يُضاف تلقائيًا.</summary>
    public static BarcodeScanMatchResult Match(string? code, IEnumerable<ProductDto>? products)
    {
        var normalized = (code ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return new(BarcodeScanMatchStatus.Unknown, normalized, null, Array.Empty<ProductDto>());
        }

        var source = products?.ToList() ?? new List<ProductDto>();

        var exact = source
            .Where(p => string.Equals(p.Barcode, normalized, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (exact.Count > 0)
        {
            return new(BarcodeScanMatchStatus.Matched, normalized, exact[0], Array.Empty<ProductDto>());
        }

        var partial = source
            .Where(p => p.Barcode?.Contains(normalized, StringComparison.OrdinalIgnoreCase) == true)
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .ThenBy(p => p.Barcode, StringComparer.Ordinal)
            .ToList();

        return partial.Count switch
        {
            0 => new(BarcodeScanMatchStatus.Unknown, normalized, null, Array.Empty<ProductDto>()),
            1 => new(BarcodeScanMatchStatus.Partial, normalized, null, partial),
            _ => new(BarcodeScanMatchStatus.Ambiguous, normalized, null, partial)
        };
    }
}
