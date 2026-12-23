namespace Wizz.Presentation.Services;

using System.Diagnostics;
using System.Text;

/// <summary>
/// يولّد ملف PDF محليًا من صفحة تقرير HTML عربية عبر متصفح Chromium المثبت على Windows
/// (Microsoft Edge أو Google Chrome) في وضع headless. لا يتصل بأي خدمة خارجية.
/// </summary>
public sealed class ReportPdfService
{
    private static readonly TimeSpan RenderTimeout = TimeSpan.FromSeconds(45);

    /// <summary>يحوّل صفحة HTML إلى بايتات PDF ويرمي استثناءً واضحًا إن تعذّر التوليد.</summary>
    public async Task<byte[]> RenderAsync(string html, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(html))
            throw new ArgumentException("صفحة HTML المطلوب طباعتها فارغة.", nameof(html));

        var browser = FindBrowser()
            ?? throw new InvalidOperationException("لم يُعثر على Microsoft Edge أو Google Chrome لتوليد ملف PDF محليًا.");

        var workDir = Path.Combine(Path.GetTempPath(), "wizz-pdf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        try
        {
            var htmlPath = Path.Combine(workDir, "report.html");
            var pdfPath = Path.Combine(workDir, "report.pdf");
            var profileDir = Path.Combine(workDir, "profile");

            await File.WriteAllTextAsync(htmlPath, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), ct);

            var startInfo = new ProcessStartInfo(browser)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add("--headless=new");
            startInfo.ArgumentList.Add("--disable-gpu");
            startInfo.ArgumentList.Add("--disable-extensions");
            startInfo.ArgumentList.Add("--no-first-run");
            startInfo.ArgumentList.Add("--no-default-browser-check");
            startInfo.ArgumentList.Add("--disable-background-networking");
            startInfo.ArgumentList.Add("--no-pdf-header-footer");
            startInfo.ArgumentList.Add("--user-data-dir=" + profileDir);
            startInfo.ArgumentList.Add("--print-to-pdf=" + pdfPath);
            startInfo.ArgumentList.Add(new Uri(htmlPath).AbsoluteUri);

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("تعذّر تشغيل المتصفح لتوليد ملف PDF.");
            var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = process.StandardError.ReadToEndAsync(ct);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(RenderTimeout);
            try
            {
                await process.WaitForExitAsync(timeoutCts.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                TryKill(process);
                throw new TimeoutException("انتهت مهلة توليد ملف PDF.");
            }
            catch
            {
                TryKill(process);
                throw;
            }

            await Task.WhenAll(stdoutTask, stderrTask);

            if (process.ExitCode != 0 || !File.Exists(pdfPath))
                throw new InvalidOperationException($"تعذّر توليد ملف PDF (رمز الخروج {process.ExitCode}).");

            var bytes = await File.ReadAllBytesAsync(pdfPath, ct);
            if (bytes.Length < 5 || !StartsWithPdf(bytes))
                throw new InvalidOperationException("ملف PDF الناتج غير صالح.");

            return bytes;
        }
        finally
        {
            try
            {
                if (Directory.Exists(workDir))
                    Directory.Delete(workDir, recursive: true);
            }
            catch
            {
                // تنظيف مؤقت فقط؛ لا يفشل التوليد بسببه.
            }
        }
    }

    /// <summary>يبحث عن متصفح Chromium متاح محليًا؛ يمكن تجاوزه عبر متغير البيئة WIZZ_PDF_BROWSER.</summary>
    public static string? FindBrowser()
    {
        var configured = Environment.GetEnvironmentVariable("WIZZ_PDF_BROWSER");
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
            return configured;

        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var candidates = new[]
        {
            Path.Combine(programFilesX86, "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(programFiles, "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(programFiles, "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(programFilesX86, "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(localAppData, "Google", "Chrome", "Application", "chrome.exe"),
        };

        return candidates.FirstOrDefault(File.Exists);
    }

    private static bool StartsWithPdf(byte[] bytes)
        => bytes[0] == (byte)'%' && bytes[1] == (byte)'P' && bytes[2] == (byte)'D' && bytes[3] == (byte)'F' && bytes[4] == (byte)'-';

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch
        {
            // العملية قد تكون انتهت بالفعل.
        }
    }
}
