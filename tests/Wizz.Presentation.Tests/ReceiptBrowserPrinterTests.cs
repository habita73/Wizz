using Wizz.Presentation.Services;

namespace Wizz.Presentation.Tests;

/// <summary>
/// فتح إيصال البيع في متصفح النظام للطباعة: يُحفظ ملف HTML مؤقت مع استدعاء طباعة تلقائي،
/// ويُستدعى المتصفح عبر المشغّل بدل تشغيل نافذة حقيقية أثناء الاختبار.
/// </summary>
public sealed class ReceiptBrowserPrinterTests
{
    [Fact]
    public void WithAutoPrint_InjectsScriptBeforeBodyEnd()
    {
        var html = "<!doctype html><html><body><div>إيصال</div></body></html>";

        var result = ReceiptBrowserPrinter.WithAutoPrint(html);

        Assert.Contains("window.print()", result);
        Assert.True(result.IndexOf("window.print()", StringComparison.Ordinal) < result.IndexOf("</body>", StringComparison.Ordinal));
        Assert.Contains("<div>إيصال</div>", result);
    }

    [Fact]
    public void WithAutoPrint_AppendsScriptWhenNoBodyTag()
    {
        var result = ReceiptBrowserPrinter.WithAutoPrint("<div>إيصال</div>");

        Assert.StartsWith("<div>إيصال</div>", result);
        Assert.Contains("window.print()", result);
    }

    [Fact]
    public void OpenInBrowser_WritesPrintableFileAndLaunchesIt()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Path.Combine(Path.GetTempPath(), "wizz-print-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string? launched = null;
            var printer = new ReceiptBrowserPrinter(directory, path => launched = path);

            var result = printer.OpenInBrowser("<html><body><p>إيصال اختبار</p></body></html>");

            Assert.True(result.Success);
            Assert.NotNull(result.FilePath);
            Assert.Equal(result.FilePath, launched);
            Assert.True(File.Exists(result.FilePath));
            var content = File.ReadAllText(result.FilePath!);
            Assert.Contains("إيصال اختبار", content);
            Assert.Contains("window.print()", content);
            Assert.Contains("نافذة الطباعة", result.Message);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void OpenInBrowser_RejectsEmptyHtml()
    {
        var launched = false;
        var printer = new ReceiptBrowserPrinter(
            Path.Combine(Path.GetTempPath(), "wizz-print-test-" + Guid.NewGuid().ToString("N")),
            _ => launched = true);

        var result = printer.OpenInBrowser("   ");

        Assert.False(result.Success);
        Assert.False(launched);
        Assert.Null(result.FilePath);
    }

    [Fact]
    public void OpenInBrowser_RemovesOldReceiptFiles()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Path.Combine(Path.GetTempPath(), "wizz-print-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(directory);
            var oldFile = Path.Combine(directory, "receipt-old.html");
            var recentFile = Path.Combine(directory, "receipt-recent.html");
            File.WriteAllText(oldFile, "old");
            File.WriteAllText(recentFile, "recent");
            File.SetLastWriteTime(oldFile, DateTime.Now.AddDays(-2));
            File.SetLastWriteTime(recentFile, DateTime.Now);

            var printer = new ReceiptBrowserPrinter(directory, _ => { });
            var result = printer.OpenInBrowser("<html><body>x</body></html>");

            Assert.True(result.Success);
            Assert.False(File.Exists(oldFile));
            Assert.True(File.Exists(recentFile));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
