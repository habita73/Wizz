namespace Wizz.Presentation.Services;

using System.Diagnostics;
using System.Text;

/// <summary>
/// يفتح إيصال HTML في متصفح النظام الافتراضي (Edge عادةً) مع بدء نافذة الطباعة تلقائيًا.
/// يُستخدم لأن المتصفح المدمج في بعض التطبيقات يتجاهل أمر الطباعة بصمت، بينما متصفح النظام
/// يعرض نافذة الطباعة الفعلية (طابعة أو Microsoft Print to PDF). لا يتصل بأي سحابة.
/// </summary>
public sealed class ReceiptBrowserPrinter
{
    private const string AutoPrintScript =
        "<script>window.addEventListener('load',function(){setTimeout(function(){window.print();},350);});</script>";

    private readonly string _outputDirectory;
    private readonly Action<string> _launcher;

    public ReceiptBrowserPrinter()
        : this(Path.Combine(Path.GetTempPath(), "Wizz", "Print"), LaunchWithShell)
    {
    }

    public ReceiptBrowserPrinter(string outputDirectory, Action<string>? launcher = null)
    {
        _outputDirectory = outputDirectory;
        _launcher = launcher ?? LaunchWithShell;
    }

    /// <summary>يفتح الإيصال في نافذة متصفح مستقلة تبدأ الطباعة فورًا.</summary>
    public BrowserPrintResult OpenInBrowser(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return new BrowserPrintResult(false, "لا يوجد محتوى إيصال للطباعة.", null);
        }

        if (!OperatingSystem.IsWindows())
        {
            return new BrowserPrintResult(false, "فتح نافذة الطباعة في متصفح النظام متاح على Windows فقط.", null);
        }

        try
        {
            Directory.CreateDirectory(_outputDirectory);
            CleanupOldFiles();

            var fileName = $"receipt-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.html";
            var path = Path.Combine(_outputDirectory, fileName);
            File.WriteAllText(path, WithAutoPrint(html), new UTF8Encoding(false));
            _launcher(path);

            return new BrowserPrintResult(
                true,
                "تم فتح الإيصال في نافذة المتصفح وبدأت نافذة الطباعة تلقائيًا — اختر الطابعة (أو Microsoft Print to PDF) ثم أكّد.",
                path);
        }
        catch (Exception ex)
        {
            return new BrowserPrintResult(false, $"تعذّر فتح نافذة الطباعة: {ex.Message}", null);
        }
    }

    /// <summary>يضيف استدعاء الطباعة التلقائي بعد اكتمال تحميل الإيصال.</summary>
    public static string WithAutoPrint(string html)
    {
        if (html.Contains("</body>", StringComparison.OrdinalIgnoreCase))
        {
            return html.Replace("</body>", AutoPrintScript + "</body>", StringComparison.OrdinalIgnoreCase);
        }

        return html + AutoPrintScript;
    }

    private void CleanupOldFiles()
    {
        try
        {
            var cutoff = DateTime.Now.AddDays(-1);
            foreach (var file in Directory.EnumerateFiles(_outputDirectory, "receipt-*.html"))
            {
                try
                {
                    if (File.GetLastWriteTime(file) < cutoff)
                    {
                        File.Delete(file);
                    }
                }
                catch
                {
                    // ملف قد يكون مفتوحًا في المتصفح؛ يُترك حتى تنظيف لاحق.
                }
            }
        }
        catch
        {
            // التنظيف اختياري ولا يجب أن يمنع الطباعة.
        }
    }

    private static void LaunchWithShell(string path)
    {
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}

/// <summary>نتيجة فتح إيصال في متصفح النظام للطباعة.</summary>
public sealed record BrowserPrintResult(bool Success, string Message, string? FilePath);
