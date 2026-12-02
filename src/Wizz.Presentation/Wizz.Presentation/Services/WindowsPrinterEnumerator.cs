namespace Wizz.Presentation.Services;

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

/// <summary>
/// يعدّد طابعات Windows المثبتة ويقرأ الطابعة الافتراضية عبر واجهات النظام المباشرة،
/// دون إضافة أي حزمة NuGet. على غير Windows يعيد قائمة فارغة.
/// </summary>
public sealed class WindowsPrinterEnumerator
{
    public IReadOnlyList<string> ListPrinters()
        => OperatingSystem.IsWindows() ? EnumerateWindowsPrinters() : Array.Empty<string>();

    public string? GetDefaultPrinterName()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var capacity = 0;
        GetDefaultPrinter(null, ref capacity);
        if (capacity <= 0) return null;
        var buffer = new StringBuilder(capacity);
        return GetDefaultPrinter(buffer, ref capacity) ? buffer.ToString() : null;
    }

    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<string> EnumerateWindowsPrinters()
    {
        const int printerEnumLocal = 0x00000002;
        const int printerEnumConnections = 0x00000004;
        var flags = printerEnumLocal | printerEnumConnections;

        var needed = 0;
        var returned = 0;
        EnumPrinters(flags, null, 4, IntPtr.Zero, 0, out needed, out returned);
        if (needed <= 0) return Array.Empty<string>();

        var buffer = Marshal.AllocHGlobal(needed);
        try
        {
            if (!EnumPrinters(flags, null, 4, buffer, needed, out _, out returned) || returned <= 0)
                return Array.Empty<string>();

            var size = Marshal.SizeOf<PrinterInfo4>();
            var names = new List<string>();
            for (var i = 0; i < returned; i++)
            {
                var info = Marshal.PtrToStructure<PrinterInfo4>(IntPtr.Add(buffer, i * size));
                if (!string.IsNullOrWhiteSpace(info.PrinterName))
                    names.Add(info.PrinterName.Trim());
            }
            return names.Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                        .ToList();
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PrinterInfo4
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string? PrinterName;
        [MarshalAs(UnmanagedType.LPWStr)] public string? ServerName;
        public int Attributes;
    }

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "EnumPrintersW")]
    [SupportedOSPlatform("windows")]
    private static extern bool EnumPrinters(
        int flags, string? name, int level, IntPtr buffer, int bufferSize, out int needed, out int returned);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetDefaultPrinterW")]
    [SupportedOSPlatform("windows")]
    private static extern bool GetDefaultPrinter(StringBuilder? buffer, ref int bufferSize);
}
