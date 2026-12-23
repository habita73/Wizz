using System.Text;
using Wizz.Application.Reports;
using Wizz.Presentation.Services;

namespace Wizz.Presentation.Tests;

/// <summary>
/// توليد PDF محلي للتقرير العربي عبر متصفح Chromium المثبت (Edge/Chrome) في وضع headless.
/// يُتحقق من ملف PDF فعلي حين يتوفر متصفح على الجهاز؛ وإلا يُتخطى الفحص العملي.
/// </summary>
public sealed class ReportPdfServiceTests
{
    [Fact]
    public async Task RenderAsync_WithArabicReportHtml_ProducesRealPdf()
    {
        if (ReportPdfService.FindBrowser() is null)
        {
            return;
        }

        var exporter = new ReportExportService();
        var table = new ReportTable(
            "ملخص المبيعات",
            new[] { "البند", "القيمة" },
            new IReadOnlyList<string>[]
            {
                new[] { "إجمالي المبيعات", "900.00 د.ج" },
                new[] { "المدفوع", "750.00 د.ج" },
            });
        var html = exporter.BuildPrintHtml(
            "متجر PDF اصطناعي",
            "ملخص المبيعات",
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 23),
            new[] { table },
            new ReportPrintInfo(PrintedBy: "مدير اختبار", Currency: "د.ج"));

        var pdf = await new ReportPdfService().RenderAsync(html);

        Assert.True(pdf.Length > 1000, "ملف PDF أصغر من المتوقع.");
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf, 0, 5));
        var tail = Encoding.ASCII.GetString(pdf, Math.Max(0, pdf.Length - 2048), Math.Min(2048, pdf.Length));
        Assert.Contains("%%EOF", tail);
    }

    [Fact]
    public async Task RenderAsync_RejectsEmptyHtml()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => new ReportPdfService().RenderAsync("   "));
    }
}
