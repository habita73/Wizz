namespace Wizz.Presentation.Services;

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.Configuration;
using Wizz.Application.Abstractions;
using Wizz.Application.DTOs;
using Wizz.Application.Receipts;
using Wizz.Infrastructure.Printing;

/// <summary>
/// يرسل إيصال بيع إلى طابور Windows أو إلى الوجهة المضبوطة في إعدادات المتجر،
/// ويحفظ نسخة مؤرشفة لكل طباعة. يستخدم البروتوكول المضبوط (نص UTF-8 أو أوامر TSPL-EZ)،
/// ويضيف رمزًا تعريفيًا قابلًا للمسح في وضع TSPL. لا يغيّر بيانات البيع ولا يتصل بأي سحابة.
/// </summary>
public sealed class DirectReceiptPrinter
{
    private readonly ThermalReceiptService _receiptService;
    private readonly ThermalNetworkSender _network;
    private readonly IStoreRepository _stores;
    private readonly string _archiveDirectory;
    private readonly string _legacyMode;

    public DirectReceiptPrinter(
        IConfiguration configuration,
        ThermalReceiptService receiptService,
        ThermalNetworkSender network,
        IStoreRepository stores)
    {
        _receiptService = receiptService;
        _network = network;
        _stores = stores;

        var configuredDirectory = configuration["ReceiptPrinter:ArchiveDirectory"];
        _archiveDirectory = string.IsNullOrWhiteSpace(configuredDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wizz", "PrintedReceipts")
            : configuredDirectory.Trim();

        // وضع TCP وجهة قديمة للاختبار فقط، ولا يُعرَض في واجهة الإعدادات.
        _legacyMode = configuration["ReceiptPrinter:Mode"] ?? "Spooler";
    }

    /// <summary>وجهة الطباعة كما تظهر للمستخدم (القيمة الاحتياطية من الإعدادات).</summary>
    public string Destination { get; private set; } = "";

    /// <summary>يقرأ الوجهة الفعّالة من إعدادات المتجر المحفوظة.</summary>
    public async Task<string> GetDestinationAsync(CancellationToken ct = default)
    {
        var options = await GetOptionsAsync(ct);
        Destination = options.UseNetwork ? _network.Endpoint : PrinterLabel(options.PrinterName);
        return Destination;
    }

    /// <summary>مجلد النسخ المؤرشفة لكل إيصال مطبوع مباشرةً.</summary>
    public string ArchiveDirectory => _archiveDirectory;

    /// <summary>يطبع الإيصال مباشرةً ويعيد نتيجة العملية ومسار النسخة المحفوظة.</summary>
    public async Task<DirectPrintResult> PrintReceiptAsync(ReceiptDto receipt, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(receipt);

        var options = await GetOptionsAsync(ct);
        Destination = options.UseNetwork ? _network.Endpoint : PrinterLabel(options.PrinterName);

        var useTspl = string.Equals(options.Protocol, "Tspl", StringComparison.OrdinalIgnoreCase);
        var payload = useTspl
            ? _receiptService.BuildTspl(receipt, options.PaperWidthMm, options.CutLengthMm)
            : _receiptService.BuildText(receipt);
        var bytes = Encoding.UTF8.GetBytes(payload);

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var fileName = $"receipt-{stamp}-{receipt.SaleNumber}.prn";
        var archivePath = Path.Combine(_archiveDirectory, fileName);

        try
        {
            Directory.CreateDirectory(_archiveDirectory);
            await File.WriteAllBytesAsync(archivePath, bytes, ct);
        }
        catch (Exception ex)
        {
            return new DirectPrintResult(false, $"تعذّر حفظ نسخة الإيصال: {ex.Message}", null, payload);
        }

        bool sent;
        string target;
        string? error = null;

        if (options.UseNetwork)
        {
            target = _network.Endpoint;
            sent = await _network.SendAsync(bytes, ct);
        }
        else
        {
            if (!OperatingSystem.IsWindows())
                return new DirectPrintResult(false, "طباعة طابور Windows متاحة على Windows فقط.", archivePath, payload);

            target = PrinterLabel(options.PrinterName);
            sent = TrySendRaw(options.PrinterName, bytes, out error);
        }

        var detail = string.IsNullOrEmpty(error) ? string.Empty : $": {error}";
        var warning = useTspl
            ? string.Empty
            : " تنبيه: وضع النص لا يطبع رمزًا قابلًا للمسح؛ استخدم TSPL أو معاينة المتصفح.";
        return sent
            ? new DirectPrintResult(true, $"تمت الطباعة على {target}. النسخة المحفوظة: {archivePath}.{warning}", archivePath, payload)
            : new DirectPrintResult(false, $"تعذّر الإرسال إلى {target}{detail}. النسخة المحفوظة: {archivePath}.{warning}", archivePath, payload);
    }

    private async Task<PrintOptions> GetOptionsAsync(CancellationToken ct)
    {
        var store = await _stores.GetAsync(ct);
        var printer = store?.PrinterName ?? "";
        var protocol = store?.PrintProtocol ?? "Utf8";
        return new PrintOptions(
            printer,
            protocol,
            store?.PaperWidthMm ?? 80,
            store?.CutLengthMm ?? 30,
            string.Equals(_legacyMode, "Tcp", StringComparison.OrdinalIgnoreCase));
    }

    private static string PrinterLabel(string printerName)
        => string.IsNullOrWhiteSpace(printerName) ? "طابعة النظام الافتراضية" : printerName.Trim();

    [SupportedOSPlatform("windows")]
    private static bool TrySendRaw(string printerName, byte[] data, out string error)
    {
        error = string.Empty;
        var handle = IntPtr.Zero;
        try
        {
            // اسم فارغ = طابعة النظام الافتراضية.
            var target = string.IsNullOrWhiteSpace(printerName) ? null : printerName.Trim();
            if (!OpenPrinter(target, out handle, IntPtr.Zero))
            {
                error = $"تعذّر فتح الطابعة (خطأ {Marshal.GetLastWin32Error()}).";
                return false;
            }

            var info = new DocInfo
            {
                DocName = "Wizz - إيصال بيع",
                OutputFile = null,
                DataType = "RAW"
            };
            if (!StartDocPrinter(handle, 1, ref info))
            {
                error = $"تعذّر بدء مهمة الطباعة (خطأ {Marshal.GetLastWin32Error()}).";
                return false;
            }

            var pageStarted = StartPagePrinter(handle);
            var offset = 0;
            while (offset < data.Length)
            {
                var count = Math.Min(4096, data.Length - offset);
                var chunk = new byte[count];
                Array.Copy(data, offset, chunk, 0, count);
                if (!WritePrinter(handle, chunk, count, out var written) || written <= 0)
                {
                    error = $"تعذّر إرسال بيانات الإيصال (خطأ {Marshal.GetLastWin32Error()}).";
                    return false;
                }

                offset += written;
            }

            if (pageStarted)
                EndPagePrinter(handle);
            EndDocPrinter(handle);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            if (handle != IntPtr.Zero)
                ClosePrinter(handle);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DocInfo
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string? DocName;
        [MarshalAs(UnmanagedType.LPWStr)] public string? OutputFile;
        [MarshalAs(UnmanagedType.LPWStr)] public string? DataType;
    }

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool OpenPrinter(string? printerName, out IntPtr handle, IntPtr defaults);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool StartDocPrinter(IntPtr handle, int level, ref DocInfo info);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool StartPagePrinter(IntPtr handle);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool WritePrinter(IntPtr handle, byte[] buffer, int count, out int written);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndPagePrinter(IntPtr handle);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool EndDocPrinter(IntPtr handle);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool ClosePrinter(IntPtr handle);

    private sealed record PrintOptions(
        string PrinterName,
        string Protocol,
        int PaperWidthMm,
        int CutLengthMm,
        bool UseNetwork);
}

/// <summary>نتيجة طباعة إيصال مباشرةً.</summary>
public sealed record DirectPrintResult(bool Success, string Message, string? ArchivePath, string? Payload = null);
