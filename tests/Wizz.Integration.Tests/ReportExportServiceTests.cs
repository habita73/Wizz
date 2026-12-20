using System.Reflection;
using System.Text;
using Wizz.Application.DTOs;
using Wizz.Application.Reports;

namespace Wizz.Integration.Tests;

/// <summary>اختبارات ببيانات اصطناعية لتصدير التقارير بلا قاعدة بيانات ولا اتصال.</summary>
public sealed class ReportExportServiceTests
{
    private readonly ReportExportService _sut = new();
    private static readonly DateOnly From = new(2026, 11, 1);
    private static readonly DateOnly To = new(2026, 11, 21);

    [Fact]
    public void BuildCsv_StartsWithUtf8Bom_AndKeepsArabic()
    {
        var table = new ReportTable(
            "المنتجات",
            new[] { "المنتج", "القيمة" },
            new IReadOnlyList<string>[] { new[] { "أرز", "3.50" } });

        var bytes = _sut.BuildCsv("متجر التجربة", "تقرير", From, To, new[] { table });

        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3));
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Contains("متجر التجربة", text);
        Assert.Contains("المنتجات", text);
        Assert.Contains("أرز", text);
    }

    [Fact]
    public void BuildCsv_EscapesQuotesAndCommas_AndNeutralizesTextFormulas()
    {
        var table = new ReportTable(
            "ت",
            new[] { "أ", "ب" },
            new IReadOnlyList<string>[]
            {
                new[] { "سعر,كمية", "قال \"مرحبا\"" },
                new[] { "=SUM(1,2)", "@cmd" },
                new[] { "+cmd", "-cmd" }
            });

        var bytes = _sut.BuildCsv("س", "ت", From, To, new[] { table });
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        Assert.Contains("\"سعر,كمية\"", text);
        Assert.Contains("\"قال \"\"مرحبا\"\"\"", text);
        Assert.Contains("\"'=SUM(1,2)\"", text);
        Assert.Contains("\"'@cmd\"", text);
        Assert.Contains("\"'+cmd\"", text);
        Assert.Contains("\"'-cmd\"", text);
    }

    [Fact]
    public void BuildSummary_UsesInvariantNumbers_AndArabicPaymentLabels()
    {
        var table = _sut.BuildSummary(
            1000.5m, 10m, 900m, 100.5m, 2,
            new[] { new PaymentMethodBreakdownDto(PaymentMethodDto.Cash, 2, 1000.5m) });

        var label = Assert.Single(table.Rows.Where(r => r[0].StartsWith("طريقة الدفع", StringComparison.Ordinal)));
        Assert.Equal("طريقة الدفع: نقدي", label[0]);
        Assert.Equal("1000.50 د.ج — 2 عملية", label[1]);

        var average = Assert.Single(table.Rows.Where(r => r[0] == "متوسط البيع"));
        Assert.Equal("500.25 د.ج", average[1]);

        var beforeDiscount = Assert.Single(table.Rows.Where(r => r[0] == "الإجمالي قبل الخصم"));
        Assert.Equal("1010.50 د.ج", beforeDiscount[1]);
    }

    [Fact]
    public void BuildCsv_KeepsNegativeGeneratedNumbersAsNumbers()
    {
        var table = new ReportTable("الفرق", new[] { "القيمة" }, new IReadOnlyList<string>[] { new[] { "-5.25" } });
        var bytes = _sut.BuildCsv("س", "ت", From, To, new[] { table });
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        Assert.Contains("\"-5.25\"", text);
        Assert.DoesNotContain("'-5.25", text);
    }

    [Fact]
    public void BuildPurchases_WithoutCostPermission_ExportsCountsOnly()
    {
        var tables = _sut.BuildPurchases(PurchaseReportWithTotals(), includeCosts: false);

        var table = Assert.Single(tables);
        Assert.Equal("المستندات", table.Title);
        Assert.DoesNotContain(tables, t => t.Title.Contains("حسب", StringComparison.Ordinal));
        Assert.All(table.Rows, r => Assert.DoesNotContain("2500.00", string.Join("|", r)));
        Assert.Equal("3", table.Rows[0][1]);
        Assert.Equal("1", table.Rows[1][1]);
    }

    [Fact]
    public void BuildPurchases_WithCostPermission_IncludesAmountsAndBreakdowns()
    {
        var tables = _sut.BuildPurchases(PurchaseReportWithTotals(), includeCosts: true);

        Assert.Equal(3, tables.Count);
        Assert.Contains(tables, t => t.Title == "حسب المورد");
        Assert.Contains(tables, t => t.Title == "حسب المنتج");
        var totals = Assert.Single(tables.Where(t => t.Title == "الإجمالي"));
        Assert.Equal("2500.00 د.ج", totals.Rows[2][1]);
    }

    [Fact]
    public void BuildProfitLoss_WithPermission_IncludesSummaryAndDetails()
    {
        var tables = _sut.BuildProfitLoss(ProfitLossReport(), includeProfitLoss: true);

        Assert.Equal(4, tables.Count);
        var summary = tables[0];
        Assert.Equal("ملخص الأرباح والخسائر", summary.Title);
        Assert.Contains(summary.Rows, r => r[0] == "صافي المبيعات" && r[1] == "150.00 د.ج");
        Assert.Contains(summary.Rows, r => r[0] == "تكلفة المبيعات المقدرة" && r[1] == "53.33 د.ج");
        Assert.Contains(summary.Rows, r => r[0] == "النتيجة التقديرية بعد الإتلاف" && r[1] == "70.00 د.ج");
        Assert.Contains(tables, t => t.Title == "تفصيل تكلفة المبيعات");
        Assert.Contains(tables, t => t.Title == "تفصيل خسارة الإتلاف");
    }

    [Fact]
    public void BuildProfitLoss_WithoutPermission_ExportsCountsOnly()
    {
        var tables = _sut.BuildProfitLoss(ProfitLossReport(), includeProfitLoss: false);

        var table = Assert.Single(tables);
        Assert.Equal("المستندات", table.Title);
        Assert.All(table.Rows, r => Assert.DoesNotContain("150.00", string.Join("|", r)));
        Assert.All(table.Rows, r => Assert.DoesNotContain("53.33", string.Join("|", r)));
        Assert.Contains(table.Rows, r => r[0] == "الأرباح والخسائر" && r[1] == "مخفية لعدم الصلاحية");
    }

    [Fact]
    public void BuildProfitLoss_UnavailableCost_IsShownAsUnavailable()
    {
        var report = ProfitLossReport() with
        {
            EstimatedCostOfGoodsSold = null,
            EstimatedGrossProfit = null,
            EstimatedNetResult = null,
            MissingCostSoldProductCount = 1,
            Products = new[]
            {
                new ProfitLossProductRowDto("بلا مشتريات", 2m, 0m, 2m, null, null)
            }
        };

        var tables = _sut.BuildProfitLoss(report, includeProfitLoss: true);

        var summary = tables[0];
        Assert.Contains(summary.Rows, r => r[0] == "تكلفة المبيعات المقدرة" && r[1] == "غير متاح");
        Assert.Contains(summary.Rows, r => r[0] == "النتيجة التقديرية بعد الإتلاف" && r[1] == "غير متاح");
        var notes = tables[1];
        Assert.Contains(notes.Rows, r => r[1].Contains("تكلفة المبيعات والربح الإجمالي", StringComparison.Ordinal));
        var productTable = tables[2];
        Assert.Equal("غير متاح", productTable.Rows[0][4]);
        Assert.Equal("غير متاح", productTable.Rows[0][5]);
    }

    [Fact]
    public void BuildPrintHtml_IsRtlAndEscapesUserText()
    {
        var table = new ReportTable(
            "تقرير",
            new[] { "الاسم" },
            new IReadOnlyList<string>[] { new[] { "<b>خطر</b>" } });

        var html = _sut.BuildPrintHtml("متجر <س>", "تقرير", From, To, new[] { table });

        Assert.Contains("lang=\"ar\"", html);
        Assert.Contains("dir=\"rtl\"", html);
        Assert.DoesNotContain("<b>خطر</b>", html);
        Assert.Contains("&lt;b&gt;خطر&lt;/b&gt;", html);
        Assert.Contains("متجر &lt;س&gt;", html);
    }

    [Fact]
    public void BuildCash_CloseNoteSpansAllColumnsInPrint()
    {
        var table = _sut.BuildCash(CashReportWithNote());
        var html = _sut.BuildPrintHtml("س", "ت", From, To, new[] { table });

        Assert.Equal(12, table.Headers.Count);
        Assert.Contains("colspan=\"12\"", html);
        Assert.Contains("ملاحظة إغلاق مهمة", html);
    }

    [Fact]
    public void BuildPrintHtml_IncludesStoreLetterheadAndPrintMetadata()
    {
        var info = new ReportPrintInfo(
            Address: "شارع التجربة 12",
            Phone: "0550 12 34 56",
            TaxNumber: "123456789",
            CommercialRegister: "CR-77",
            PrintedBy: "كاشير الاختبار",
            PrintedAt: new DateTime(2026, 11, 21, 10, 30, 0, DateTimeKind.Utc));

        var html = _sut.BuildPrintHtml("متجر التجربة", "ملخص المبيعات", From, To, Array.Empty<ReportTable>(), info);

        Assert.Contains("متجر التجربة", html);
        Assert.Contains("شارع التجربة 12", html);
        Assert.Contains("هاتف: 0550 12 34 56", html);
        Assert.Contains("الرقم الجبائي: 123456789", html);
        Assert.Contains("السجل التجاري: CR-77", html);
        Assert.Contains("بواسطة: كاشير الاختبار", html);
        Assert.Contains("ليس فاتورة ولا إيصالًا", html);
    }

    [Fact]
    public void BuildPrintHtml_IncludesMetricsAndPageNumbers()
    {
        var info = new ReportPrintInfo(
            Currency: "د.ج",
            Metrics: new[]
            {
                new ReportMetric("إجمالي المبيعات", "1,250.00 د.ج"),
                new ReportMetric("عدد العمليات", "7")
            },
            PrintedAt: new DateTime(2026, 11, 21, 10, 30, 0, DateTimeKind.Utc));
        var table = new ReportTable("ت", new[] { "أ" }, new IReadOnlyList<string>[] { new[] { "ب" } });

        var html = _sut.BuildPrintHtml("س", "ت", From, To, new[] { table }, info);

        Assert.Contains("class=\"metrics\"", html);
        Assert.Contains("إجمالي المبيعات", html);
        Assert.Contains("1,250.00 د.ج", html);
        Assert.Contains("counter(page)", html);
        Assert.Contains("counter(pages)", html);
    }

    [Fact]
    public void BuildPrintHtml_UsesLandscapeForWideTables()
    {
        var narrow = new ReportTable("ت", new[] { "أ" }, new IReadOnlyList<string>[] { new[] { "ب" } });
        var wide = _sut.BuildCash(CashReportWithNote());

        Assert.Contains("size:A4 portrait", _sut.BuildPrintHtml("س", "ت", From, To, new[] { narrow }));
        Assert.Contains("size:A4 landscape", _sut.BuildPrintHtml("س", "ت", From, To, new[] { wide }));
    }

    [Fact]
    public void BuildPrintHtml_AlignsNumericCellsAndEmphasizesTotals()
    {
        var table = new ReportTable(
            "ت",
            new[] { "المنتج", "الكمية", "التاريخ" },
            new IReadOnlyList<string>[] { new[] { "أرز", "12.50", "2026-11-05 09:00" } });
        var html = _sut.BuildPrintHtml("س", "ت", From, To, new[] { table });

        Assert.Contains("<td>أرز</td>", html);
        Assert.Contains("<td class=\"num\">12.50</td>", html);
        Assert.Contains("<td class=\"num\">2026-11-05 09:00</td>", html);

        var purchases = _sut.BuildPurchases(PurchaseReportWithTotals(), includeCosts: true);
        var purchasesHtml = _sut.BuildPrintHtml("س", "ت", From, To, purchases);
        Assert.Contains("<tr class=\"total\">", purchasesHtml);
    }

    [Fact]
    public void BuildPrintHtml_MarksPageGeometryAndSeparatesPageNumberStyle()
    {
        var narrow = new ReportTable("ت", new[] { "أ" }, new IReadOnlyList<string>[] { new[] { "ب" } });
        var html = _sut.BuildPrintHtml("س", "ت", From, To, new[] { narrow });

        Assert.Contains("data-page-width-px=\"703\"", html);
        Assert.Contains("data-page-height-px=\"1009\"", html);
        Assert.Contains("<style id=\"wizz-page-number\">", html);
        Assert.Contains("<div id=\"wizz-content\">", html);
        var mainStyle = html[..html.IndexOf("</style>", StringComparison.Ordinal)];
        Assert.DoesNotContain("@bottom-center", mainStyle);

        var wide = _sut.BuildCash(CashReportWithNote());
        var wideHtml = _sut.BuildPrintHtml("س", "ت", From, To, new[] { wide });
        Assert.Contains("data-page-width-px=\"1032\"", wideHtml);
        Assert.Contains("data-page-height-px=\"680\"", wideHtml);
    }

    [Fact]
    public void BuildFileName_UsesLatinSlugAndPeriod()
    {
        Assert.Equal("wizz-daily-20261101-20261121.csv", _sut.BuildFileName("daily", From, To));
        Assert.Equal("wizz-report-20261101-20261121.csv", _sut.BuildFileName("تقرير!", From, To));
    }

    // MVP-AT-16: مخرجات CSV/HTML تُبنى من حقول التقارير المحددة فقط ولا تتضمن حقول اعتماد.
    [Fact]
    public void ReportExport_DoesNotLeakCredentialMarkers_InCsvOrHtml()
    {
        var tables = BuildAllReportTables();
        var info = new ReportPrintInfo(
            Address: "شارع الاختبار 1",
            Phone: "0550 00 00 00",
            TaxNumber: "000000000000000",
            CommercialRegister: "CR-SYNTHETIC",
            PrintedBy: "مستخدم اختبار",
            PrintedAt: new DateTime(2026, 11, 21, 10, 30, 0, DateTimeKind.Utc));

        var csvBytes = _sut.BuildCsv("متجر الاختبار", "تقرير الاختبار", From, To, tables);
        var csv = Encoding.UTF8.GetString(csvBytes, 3, csvBytes.Length - 3);
        var html = _sut.BuildPrintHtml("متجر الاختبار", "تقرير الاختبار", From, To, tables, info);

        // هذه العلامات الاصطناعية تمثل حقول اعتماد شائعة؛ يجب ألا تظهر في أي مخرج تصدير.
        var forbiddenMarkers = new[]
        {
            "PasswordHash", "Password", "ApiKey", "api_key", "Bearer",
            "synthetic-key", "Secret", "Token", "Authorization"
        };

        foreach (var marker in forbiddenMarkers)
        {
            Assert.DoesNotContain(marker, csv, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(marker, html, StringComparison.OrdinalIgnoreCase);
        }

        // تحقق أن التصدير يحتوي فعلًا بيانات التقرير المتوقعة ولم يكن فارغًا.
        Assert.Contains("متجر الاختبار", csv);
        Assert.Contains("متجر الاختبار", html);
        Assert.Contains("أرز", csv);
        Assert.Contains("أرز", html);
        Assert.Contains("كاشير التجربة", csv);
        Assert.Contains("كاشير التجربة", html);
    }

    // MVP-AT-16: إثبات بنيوي أن أنواع مدخلات خدمة التصدير لا تعرض أي حقل اعتماد/سر أصلًا.
    [Fact]
    public void ReportExportInputTypes_ExposeNoCredentialOrSecretFields()
    {
        var inputTypes = typeof(ReportExportService)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
            .SelectMany(method => method.GetParameters())
            .Select(parameter => parameter.ParameterType)
            .SelectMany(CollectReportTypes)
            .Distinct()
            .ToList();

        Assert.Contains(typeof(CashReportDto), inputTypes);
        Assert.Contains(typeof(PurchaseReportDto), inputTypes);
        Assert.Contains(typeof(ReportPrintInfo), inputTypes);

        var forbiddenNameParts = new[]
        {
            "password", "hash", "secret", "apikey", "api_key",
            "token", "bearer", "credential", "authorization", "privatekey"
        };

        var exposedSecretFields = inputTypes
            .SelectMany(type => type
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(property => $"{type.Name}.{property.Name}"))
            .Where(name => forbiddenNameParts.Any(part =>
                name.Contains(part, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.Empty(exposedSecretFields);
    }

    private List<ReportTable> BuildAllReportTables()
    {
        var payments = new[]
        {
            new PaymentMethodBreakdownDto(PaymentMethodDto.Cash, 2, 1000.50m),
            new PaymentMethodBreakdownDto(PaymentMethodDto.Credit, 1, 500m)
        };

        var tables = new List<ReportTable>
        {
            _sut.BuildSummary(1500.50m, 50m, 1200m, 300m, 3, payments),
            _sut.BuildDaily(new[]
            {
                new DailySalesDto(new DateTime(2026, 11, 5), 2, 1000.50m, 800m, 200.50m)
            }),
            _sut.BuildProducts(new[] { ("أرز", 5m, 750m) }),
            _sut.BuildPayment(payments, 1500.50m),
            _sut.BuildCash(CashReportWithNote())
        };
        tables.AddRange(_sut.BuildPurchases(PurchaseReportWithTotals(), includeCosts: true));
        tables.AddRange(_sut.BuildPurchases(PurchaseReportWithTotals(), includeCosts: false));
        return tables;
    }

    private static IEnumerable<Type> CollectReportTypes(Type type)
    {
        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments())
            {
                foreach (var nested in CollectReportTypes(argument))
                    yield return nested;
            }
            yield break;
        }

        if (type.IsArray)
        {
            foreach (var nested in CollectReportTypes(type.GetElementType()!))
                yield return nested;
            yield break;
        }

        if (type.Namespace is not ("Wizz.Application.DTOs" or "Wizz.Application.Reports"))
            yield break;

        yield return type;

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.PropertyType == type)
                continue;

            foreach (var nested in CollectReportTypes(property.PropertyType))
            {
                if (nested != type)
                    yield return nested;
            }
        }
    }

    private static ProfitLossReportDto ProfitLossReport() => new(
        From, To,
        SalesCount: 2, CancelledSalesCount: 1, SalesReturnDocumentCount: 1, WasteDocumentCount: 1,
        SalesBeforeDiscount: 150m, Discounts: 0m, NetSales: 150m,
        EstimatedCostOfGoodsSold: 53.33m, EstimatedGrossProfit: 96.67m,
        EstimatedWasteLoss: 26.67m, EstimatedNetResult: 70.00m,
        MissingCostSoldProductCount: 0, MissingCostWasteProductCount: 0,
        IncludeProfitLoss: true,
        Products: new[] { new ProfitLossProductRowDto("أرز", 5m, 1m, 4m, 13.3333m, 53.33m) },
        WasteItems: new[] { new ProfitLossWasteRowDto("أرز", 2m, 13.3333m, 26.67m) });

    private static PurchaseReportDto PurchaseReportWithTotals() => new(
        From, To, 3, 1, 2500.00m,
        new[] { new PurchaseSupplierRowDto("مورد التجربة", 3, 2500.00m) },
        new[] { new PurchaseProductRowDto("أرز", 10m, 2500.00m) });

    private static CashReportDto CashReportWithNote() => new(
        From, To,
        new[]
        {
            new CashReportRowDto(
                Guid.NewGuid(),
                new DateTime(2026, 11, 5, 9, 0, 0, DateTimeKind.Utc),
                null,
                Guid.NewGuid(),
                "كاشير التجربة",
                IsOpen: true,
                HasCashCount: false,
                IsLive: true,
                OpeningFloat: 100m,
                CashSalesTotal: 500m,
                DepositsTotal: 0m,
                WithdrawalsTotal: 0m,
                ExpectedCash: 600m,
                CountedCash: null,
                CashDifference: null,
                CloseNote: "ملاحظة إغلاق مهمة",
                StatusLabel: "مباشر",
                SmallSettlementTotal: 3m)
        },
        OpenShiftCount: 1, ClosedShiftCount: 0, LegacyShiftCount: 0);
}
