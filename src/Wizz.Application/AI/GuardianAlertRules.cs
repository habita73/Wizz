namespace Wizz.Application.AI;

using Wizz.Application.DTOs;

/// <summary>نوع الاستثناء الذي يرصده المرافق الحارس.</summary>
public enum GuardianAlertKind
{
    /// <summary>فرق بين المعدود والمتوقع في وردية مغلقة.</summary>
    CashDifference,

    /// <summary>كمية شراء لزبون تجاوزت ضعف متوسطه الخاص.</summary>
    CustomerQuantitySpike,

    /// <summary>منتج فعّال وصل إلى حد إعادة الطلب أو أقل.</summary>
    LowStock,

    /// <summary>بيع آجل متبقٍ عليه مبلغ وتجاوز تاريخ الاستحقاق.</summary>
    OverdueDebt,

    /// <summary>بيع آجل متبقٍ عليه مبلغ ويستحق اليوم أو خلال الأيام القادمة القريبة.</summary>
    UpcomingDebt
}

/// <summary>تنبيه للعرض فقط: سبب واضح وأرقام قابلة للتحقق، بلا إجراء تلقائي.</summary>
public sealed record GuardianAlertDto(
    GuardianAlertKind Kind,
    string Title,
    string Detail,
    string Reason,
    DateTime? At);

/// <summary>عينة شراء زبون، مُجهّزة من مستندات البيع القائمة لا من جدول موازٍ.</summary>
public sealed record CustomerPurchaseSample(string CustomerName, DateOnly Date, decimal Quantity);

/// <summary>عينة مخزون منتج فعّال، للعرض التنبيهي فقط.</summary>
public sealed record ProductStockSample(string Name, decimal StockQuantity, decimal ReorderLevel);

/// <summary>عينة دين متأخر، للعرض التنبيهي فقط.</summary>
public sealed record OverdueDebtSample(
    Guid SaleId,
    DateOnly SaleDate,
    DateOnly DueDate,
    decimal Remaining,
    string? CustomerName);

/// <summary>عينة دين قريب الاستحقاق، للعرض التنبيهي فقط.</summary>
public sealed record UpcomingDebtSample(
    Guid SaleId,
    DateOnly SaleDate,
    DateOnly DueDate,
    decimal Remaining,
    string? CustomerName);

/// <summary>
/// قواعد حتمية للتنبيه: أرقام وحدود صريحة، بلا نموذج لغة وبلا SQL حر وبلا كتابة.
/// </summary>
public static class GuardianAlertRules
{
    /// <summary>ورديات مغلقة لها عدّ نقدي، وفارقها تجاوز حد التحمل المضبوط.</summary>
    public static IReadOnlyList<GuardianAlertDto> CashDifferences(CashReportDto? report, decimal tolerance, int max = 3)
    {
        if (report is null || max <= 0)
        {
            return Array.Empty<GuardianAlertDto>();
        }

        var limit = Math.Abs(tolerance);
        return report.Rows
            .Where(r => r.HasCashCount
                        && !r.IsOpen
                        && r.CashDifference.HasValue
                        && Math.Abs(r.CashDifference.Value) > limit)
            .OrderByDescending(r => Math.Abs(r.CashDifference!.Value))
            .Take(max)
            .Select(r => new GuardianAlertDto(
                GuardianAlertKind.CashDifference,
                "فارق في عدّ الصندوق",
                $"وردية {r.CashierName}: المعدود {r.CountedCash:N2} د.ج، المتوقع {r.ExpectedCash:N2} د.ج، الفارق {r.CashDifference:N2} د.ج.",
                $"الفارق تجاوز الحد المضبوط ({limit:N2} د.ج). راجع الوردية بنفسك قبل أي إجراء.",
                r.ClosedAt ?? r.OpenedAt))
            .ToList();
    }

    /// <summary>
    /// زبون له ثلاثة مشتريات سابقة على الأقل خلال 28 يومًا، وكمية مشتراه اليوم
    /// بلغت ضعف متوسطه الخاص على الأقل (وثلاث وحدات على الأقل لتجنّب الضجيج).
    /// </summary>
    public static IReadOnlyList<GuardianAlertDto> QuantitySpikes(
        IReadOnlyList<CustomerPurchaseSample>? samples,
        DateOnly today,
        int max = 3)
    {
        if (samples is null || samples.Count == 0 || max <= 0)
        {
            return Array.Empty<GuardianAlertDto>();
        }

        var windowStart = today.AddDays(-28);
        var found = new List<(GuardianAlertDto Alert, decimal Ratio)>();

        foreach (var group in samples
                     .Where(s => !string.IsNullOrWhiteSpace(s.CustomerName)
                                 && s.Date >= windowStart
                                 && s.Date <= today)
                     .GroupBy(s => s.CustomerName.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var history = group.Where(s => s.Date < today).ToList();
            if (history.Count < 3)
            {
                continue;
            }

            var average = history.Sum(s => s.Quantity) / history.Count;
            if (average <= 0)
            {
                continue;
            }

            foreach (var recent in group.Where(s => s.Date == today))
            {
                if (recent.Quantity < 3m)
                {
                    continue;
                }

                var ratio = recent.Quantity / average;
                if (ratio < 2m)
                {
                    continue;
                }

                found.Add((new GuardianAlertDto(
                    GuardianAlertKind.CustomerQuantitySpike,
                    "كمية شراء غير معتادة",
                    $"الزبون {group.Key}: اشترى {recent.Quantity:N2} اليوم، ومتوسطه {average:N2} خلال الفترة الماضية.",
                    "الكمية الحالية ضعف متوسط هذا الزبون نفسه؛ المقارنة ببيعاته هو لا بمتوسط المتجر.",
                    recent.Date.ToDateTime(TimeOnly.MinValue)), ratio));
            }
        }

        return found
            .OrderByDescending(x => x.Ratio)
            .Take(max)
            .Select(x => x.Alert)
            .ToList();
    }

    /// <summary>
    /// منتجات فعّالة لديها حد إعادة طلب، ورصيدها الحالي بلغ الحد أو أقل منه.
    /// لا تنبيه بلا حد مضبوط؛ الهدف تنبيه مبكر قبل نفاد الصنف.
    /// </summary>
    public static IReadOnlyList<GuardianAlertDto> LowStock(
        IReadOnlyList<ProductStockSample>? products,
        DateTime? at,
        int max = 5)
    {
        if (products is null || products.Count == 0 || max <= 0)
        {
            return Array.Empty<GuardianAlertDto>();
        }

        return products
            .Where(p => !string.IsNullOrWhiteSpace(p.Name)
                        && p.ReorderLevel > 0m
                        && p.StockQuantity <= p.ReorderLevel)
            .OrderBy(p => p.StockQuantity)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .Select(p => new GuardianAlertDto(
                GuardianAlertKind.LowStock,
                "مخزون منخفض",
                $"«{p.Name}»: الرصيد {p.StockQuantity:N2}، وحد إعادة الطلب {p.ReorderLevel:N2}.",
                "الرصيد الحالي بلغ حد إعادة الطلب أو أقل؛ راجع المخزون وقرّر إعادة الطلب بنفسك.",
                at))
            .ToList();
    }

    /// <summary>
    /// ديون آجلة متبقية تجاوزت تاريخ الاستحقاق. للعرض فقط: لا إرسال ولا تحصيل تلقائي.
    /// </summary>
    public static IReadOnlyList<GuardianAlertDto> OverdueDebts(
        IReadOnlyList<OverdueDebtSample>? debts,
        DateOnly today,
        int max = 5)
    {
        if (debts is null || debts.Count == 0 || max <= 0)
        {
            return Array.Empty<GuardianAlertDto>();
        }

        return debts
            .Where(d => d.Remaining > 0m && d.DueDate < today)
            .OrderBy(d => d.DueDate)
            .ThenByDescending(d => d.Remaining)
            .Take(max)
            .Select(d =>
            {
                var days = today.DayNumber - d.DueDate.DayNumber;
                var customer = string.IsNullOrWhiteSpace(d.CustomerName) ? "زبون غير مسمى" : d.CustomerName.Trim();
                var saleRef = d.SaleId.ToString("N")[..8].ToUpperInvariant();
                return new GuardianAlertDto(
                    GuardianAlertKind.OverdueDebt,
                    "دين متأخر عن الاستحقاق",
                    $"{customer}: متبقٍ {d.Remaining:N2} د.ج على بيع {d.SaleDate:yyyy-MM-dd} (مرجع {saleRef}).",
                    $"تاريخ الاستحقاق {d.DueDate:yyyy-MM-dd} وقد مضى {days} يومًا؛ راجع التحصيل بنفسك.",
                    d.DueDate.ToDateTime(TimeOnly.MinValue));
            })
            .ToList();
    }

    /// <summary>
    /// ديون آجلة متبقية لم تتأخر بعد لكن تاريخ استحقاقها اليوم أو خلال
    /// <paramref name="withinDays"/> أيام قادمة. للعرض فقط: تذكير مبكر قبل وقوع التأخر.
    /// </summary>
    public static IReadOnlyList<GuardianAlertDto> UpcomingDebts(
        IReadOnlyList<UpcomingDebtSample>? debts,
        DateOnly today,
        int withinDays = 3,
        int max = 5)
    {
        if (debts is null || debts.Count == 0 || withinDays < 0 || max <= 0)
        {
            return Array.Empty<GuardianAlertDto>();
        }

        var lastDay = today.AddDays(withinDays);
        return debts
            .Where(d => d.Remaining > 0m && d.DueDate >= today && d.DueDate <= lastDay)
            .OrderBy(d => d.DueDate)
            .ThenByDescending(d => d.Remaining)
            .Take(max)
            .Select(d =>
            {
                var days = d.DueDate.DayNumber - today.DayNumber;
                var customer = string.IsNullOrWhiteSpace(d.CustomerName) ? "زبون غير مسمى" : d.CustomerName.Trim();
                var saleRef = d.SaleId.ToString("N")[..8].ToUpperInvariant();
                var reason = days == 0
                    ? $"تاريخ الاستحقاق اليوم ({d.DueDate:yyyy-MM-dd})؛ تابعه قبل أن يتأخر."
                    : $"تاريخ الاستحقاق {d.DueDate:yyyy-MM-dd} بعد {days} يومًا؛ تابع التحصيل قبل أن يتأخر.";
                return new GuardianAlertDto(
                    GuardianAlertKind.UpcomingDebt,
                    "دين قريب الاستحقاق",
                    $"{customer}: متبقٍ {d.Remaining:N2} د.ج على بيع {d.SaleDate:yyyy-MM-dd} (مرجع {saleRef}).",
                    reason,
                    d.DueDate.ToDateTime(TimeOnly.MinValue));
            })
            .ToList();
    }
}
