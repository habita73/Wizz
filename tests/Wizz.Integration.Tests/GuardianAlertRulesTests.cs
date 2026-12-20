using Wizz.Application.AI;
using Wizz.Application.DTOs;

namespace Wizz.Integration.Tests;

/// <summary>
/// اختبارات آلية ببيانات اصطناعية لقواعد المرافق الحارس: تنبيه بم سبب واضح،
/// ولا تنبيه داخل الحد المضبوط، ولا مقارنة بمتوسط المتجر بدل متوسط الزبون. الأرقام تُصيغ حسب ثقافة التشغيل،
/// لذلك تتحقق الاختبارات من المعنى لا من شكل الأرقام.
/// </summary>
public sealed class GuardianAlertRulesTests
{
    private static readonly DateOnly Today = new(2026, 11, 23);

    [Fact]
    public void CashDifference_AboveTolerance_ProducesAlert()
    {
        var report = Report(Row(12m));

        var alerts = GuardianAlertRules.CashDifferences(report, 5m);

        var alert = Assert.Single(alerts);
        Assert.Equal(GuardianAlertKind.CashDifference, alert.Kind);
        Assert.Contains("كاشير تجريبي", alert.Detail);
        Assert.Contains("الحد المضبوط", alert.Reason);
    }

    [Fact]
    public void CashDifference_WithinTolerance_ProducesNoAlert()
    {
        Assert.Empty(GuardianAlertRules.CashDifferences(Report(Row(3m)), 5m));
    }

    [Fact]
    public void OpenShift_AndShiftWithoutCashCount_ProduceNoAlert()
    {
        var report = Report(Row(20m, isOpen: true), Row(20m, hasCount: false));

        Assert.Empty(GuardianAlertRules.CashDifferences(report, 5m));
    }

    [Fact]
    public void QuantitySpike_TwiceCustomersOwnAverage_ProducesAlert()
    {
        var samples = new[]
        {
            Sample("زبون", Today.AddDays(-3), 2m),
            Sample("زبون", Today.AddDays(-2), 2m),
            Sample("زبون", Today.AddDays(-1), 2m),
            Sample("زبون", Today, 5m)
        };

        var alerts = GuardianAlertRules.QuantitySpikes(samples, Today);

        var alert = Assert.Single(alerts);
        Assert.Equal(GuardianAlertKind.CustomerQuantitySpike, alert.Kind);
        Assert.Contains("زبون", alert.Detail);
        Assert.Contains("متوسطه", alert.Detail);
    }

    [Fact]
    public void QuantitySpike_WithLessThanThreePastPurchases_ProducesNoAlert()
    {
        var samples = new[]
        {
            Sample("زبون", Today.AddDays(-2), 2m),
            Sample("زبون", Today.AddDays(-1), 2m),
            Sample("زبون", Today, 9m)
        };

        Assert.Empty(GuardianAlertRules.QuantitySpikes(samples, Today));
    }

    [Fact]
    public void QuantitySpike_ComparesEachCustomerToOwnHistoryOnly()
    {
        var samples = new[]
        {
            Sample("معتاد", Today.AddDays(-3), 2m),
            Sample("معتاد", Today.AddDays(-2), 2m),
            Sample("معتاد", Today.AddDays(-1), 2m),
            Sample("معتاد", Today, 2m),
            Sample("شاذ", Today.AddDays(-3), 1.2m),
            Sample("شاذ", Today.AddDays(-2), 1.2m),
            Sample("شاذ", Today.AddDays(-1), 1.2m),
            Sample("شاذ", Today, 3m)
        };

        var alerts = GuardianAlertRules.QuantitySpikes(samples, Today);

        var alert = Assert.Single(alerts);
        Assert.Contains("شاذ", alert.Detail);
        Assert.DoesNotContain("معتاد", alert.Detail);
    }

    [Fact]
    public void EmptyData_ProducesNoAlerts()
    {
        Assert.Empty(GuardianAlertRules.CashDifferences(null, 5m));
        Assert.Empty(GuardianAlertRules.QuantitySpikes(Array.Empty<CustomerPurchaseSample>(), Today));
        Assert.Empty(GuardianAlertRules.LowStock(Array.Empty<ProductStockSample>(), Today.ToDateTime(TimeOnly.MinValue)));
        Assert.Empty(GuardianAlertRules.OverdueDebts(Array.Empty<OverdueDebtSample>(), Today));
        Assert.Empty(GuardianAlertRules.UpcomingDebts(Array.Empty<UpcomingDebtSample>(), Today));
    }

    [Fact]
    public void LowStock_BelowOrAtReorderLevel_ProducesAlert()
    {
        var products = new[]
        {
            new ProductStockSample("زيت", 2m, 5m),
            new ProductStockSample("سكر", 5m, 5m),
            new ProductStockSample("أرز", 6m, 5m)
        };

        var alerts = GuardianAlertRules.LowStock(products, Today.ToDateTime(TimeOnly.MinValue));

        Assert.Equal(2, alerts.Count);
        Assert.All(alerts, a => Assert.Equal(GuardianAlertKind.LowStock, a.Kind));
        Assert.Contains(alerts, a => a.Detail.Contains("زيت"));
        Assert.Contains(alerts, a => a.Detail.Contains("سكر"));
        Assert.DoesNotContain(alerts, a => a.Detail.Contains("أرز"));
    }

    [Fact]
    public void LowStock_WithoutReorderLevel_ProducesNoAlert()
    {
        var products = new[]
        {
            new ProductStockSample("ماء", 0m, 0m),
            new ProductStockSample("عصير", -1m, 0m)
        };

        Assert.Empty(GuardianAlertRules.LowStock(products, Today.ToDateTime(TimeOnly.MinValue)));
    }

    [Fact]
    public void OverdueDebt_PastDueWithRemaining_ProducesAlert()
    {
        var debts = new[]
        {
            new OverdueDebtSample(Guid.NewGuid(), Today.AddDays(-20), Today.AddDays(-2), 1500m, "أحمد"),
            new OverdueDebtSample(Guid.NewGuid(), Today.AddDays(-10), Today.AddDays(2), 500m, "سليم")
        };

        var alerts = GuardianAlertRules.OverdueDebts(debts, Today);

        var alert = Assert.Single(alerts);
        Assert.Equal(GuardianAlertKind.OverdueDebt, alert.Kind);
        Assert.Contains("أحمد", alert.Detail);
        Assert.Contains("1,500", alert.Detail.Replace("\u0660", "0").Replace("\u0661", "1").Replace("\u0662", "2").Replace("\u0663", "3").Replace("\u0664", "4").Replace("\u0665", "5").Replace("\u0666", "6").Replace("\u0667", "7").Replace("\u0668", "8").Replace("\u0669", "9").Replace("٬", ","));
        Assert.DoesNotContain("سليم", alert.Detail);
    }

    [Fact]
    public void OverdueDebt_DueTodayOrNoRemaining_ProducesNoAlert()
    {
        var debts = new[]
        {
            new OverdueDebtSample(Guid.NewGuid(), Today.AddDays(-5), Today, 300m, "اليوم"),
            new OverdueDebtSample(Guid.NewGuid(), Today.AddDays(-5), Today.AddDays(-1), 0m, "مسدد")
        };

        Assert.Empty(GuardianAlertRules.OverdueDebts(debts, Today));
    }

    [Fact]
    public void UpcomingDebt_DueTodayOrWithinWindow_ProducesAlert()
    {
        var debts = new[]
        {
            new UpcomingDebtSample(Guid.NewGuid(), Today.AddDays(-10), Today.AddDays(1), 500m, "قريب"),
            new UpcomingDebtSample(Guid.NewGuid(), Today.AddDays(-12), Today, 700m, "اليوم"),
            new UpcomingDebtSample(Guid.NewGuid(), Today.AddDays(-20), Today.AddDays(4), 900m, "بعيد"),
            new UpcomingDebtSample(Guid.NewGuid(), Today.AddDays(-20), Today.AddDays(-1), 900m, "متأخر")
        };

        var alerts = GuardianAlertRules.UpcomingDebts(debts, Today, withinDays: 3);

        Assert.Equal(2, alerts.Count);
        Assert.All(alerts, a => Assert.Equal(GuardianAlertKind.UpcomingDebt, a.Kind));
        Assert.Contains(alerts, a => a.Detail.Contains("اليوم"));
        Assert.Contains(alerts, a => a.Detail.Contains("قريب"));
        Assert.DoesNotContain(alerts, a => a.Detail.Contains("بعيد"));
        Assert.DoesNotContain(alerts, a => a.Detail.Contains("متأخر"));
        Assert.Contains(alerts, a => a.Reason.Contains("تاريخ الاستحقاق اليوم"));
        Assert.Contains(alerts, a => a.Reason.Contains("تابع التحصيل قبل أن يتأخر"));
    }

    [Fact]
    public void UpcomingDebt_SettledOrInvalidWindow_ProducesNoAlert()
    {
        var debts = new[]
        {
            new UpcomingDebtSample(Guid.NewGuid(), Today.AddDays(-5), Today.AddDays(1), 0m, "مسدد")
        };

        Assert.Empty(GuardianAlertRules.UpcomingDebts(debts, Today));
        Assert.Empty(GuardianAlertRules.UpcomingDebts(null, Today));
        Assert.Empty(GuardianAlertRules.UpcomingDebts(debts, Today, withinDays: -1));
    }

    private static CashReportRowDto Row(decimal? difference, bool hasCount = true, bool isOpen = false) => new(
        Guid.NewGuid(),
        DateTime.Today,
        isOpen ? null : DateTime.Today,
        Guid.NewGuid(),
        "كاشير تجريبي",
        isOpen,
        hasCount,
        isOpen,
        500m,
        0m,
        0m,
        0m,
        1000m,
        hasCount ? 1000m + difference : null,
        difference,
        null,
        isOpen ? "مباشر" : "مغلق",
        0m);

    private static CashReportDto Report(params CashReportRowDto[] rows) =>
        new(Today.AddDays(-7), Today, rows, 0, rows.Length, 0);

    private static CustomerPurchaseSample Sample(string name, DateOnly date, decimal quantity) =>
        new(name, date, quantity);
}
