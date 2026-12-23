namespace Wizz.Application.Receipts;

using System.Globalization;
using System.Text;

/// <summary>
/// توليد باركود CODE128-B كرسم SVG داخل التطبيق، دون أي حزمة خارجية.
/// يُستخدم للرموز التعريفية على المستندات الصغيرة (إيصالات البيع).
/// </summary>
public static class Code128Svg
{
    // أنماط العرض لقيم CODE128 من 0 إلى 106 (كل رقم عرضٌ لوحدة واحدة).
    private static readonly string[] Patterns =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232", "2331112"
    ];

    private const int StartCodeB = 104;
    private const int StopCode = 106;
    private const int QuietZoneModules = 10;

    /// <summary>هل يمكن تمثيل النص بـ CODE128-B؟ (محارف ASCII القابلة للطباعة فقط).</summary>
    public static bool CanEncode(string? text)
        => !string.IsNullOrEmpty(text) && text.All(c => c is >= ' ' and <= '~');

    /// <summary>يبني SVG للباركود. يعيد سلسلة فارغة إذا تعذر تمثيل النص.</summary>
    public static string Build(string text, int widthMm = 55, int heightMm = 12)
    {
        if (!CanEncode(text))
            return string.Empty;

        var values = new List<int> { StartCodeB };
        foreach (var c in text)
            values.Add(c - 32);
        var checksum = values[0];
        for (var i = 1; i < values.Count; i++)
            checksum += values[i] * i;
        values.Add(checksum % 103);
        values.Add(StopCode);

        var modules = new StringBuilder();
        foreach (var value in values)
            modules.Append(Patterns[value]);

        var pattern = modules.ToString();
        var moduleCount = (QuietZoneModules * 2) + pattern.Sum(digit => digit - '0');
        var svg = new StringBuilder();
        svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"")
           .Append(widthMm.ToString(CultureInfo.InvariantCulture)).Append("mm\" height=\"")
           .Append(heightMm.ToString(CultureInfo.InvariantCulture)).Append("mm\" viewBox=\"0 0 ")
           .Append(moduleCount.ToString(CultureInfo.InvariantCulture)).Append(" 40\" ")
           .Append("preserveAspectRatio=\"none\" shape-rendering=\"crispEdges\" role=\"img\" aria-label=\"")
           .Append(System.Net.WebUtility.HtmlEncode(text)).Append("\">");
        svg.Append("<rect width=\"100%\" height=\"100%\" fill=\"#fff\"/>");

        var x = QuietZoneModules;
        var isBar = true;
        foreach (var digit in pattern)
        {
            var units = digit - '0';
            if (isBar)
                svg.Append("<rect x=\"").Append(x.ToString(CultureInfo.InvariantCulture))
                   .Append("\" y=\"0\" width=\"").Append(units.ToString(CultureInfo.InvariantCulture))
                   .Append("\" height=\"40\" fill=\"#000\"/>");
            x += units;
            isBar = !isBar;
        }
        svg.Append("</svg>");
        return svg.ToString();
    }
}
