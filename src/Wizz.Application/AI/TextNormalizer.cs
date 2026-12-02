namespace Wizz.Application.AI;

using System.Text;

/// <summary>
/// تطبيع النصوص العربية لمطابقة أسئلة المستخدم بالبيانات المحلية ولقراءة مستندات التعرّف:
/// توحيد الهمزات والياء والتاء المربوطة، تحويل الأرقام العربية/الفارسية، حذف التشكيل،
/// وإزالة المحارف غير المرئية وصيغ العرض التي تُخرجها قارئات الصور أحيانًا.
/// لا يغيّر هذا الأسلوب النص المخزَّن؛ يُستخدم للمطابقة والعرض التشخيصي فقط.
/// </summary>
public static class TextNormalizer
{
    /// <summary>يعيد النص مطبَّعاً (أو نصاً فارغاً إن كان الإدخال فارغاً).</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var prepared = text.Trim().ToLowerInvariant();
        string decomposed;
        try
        {
            // التفكيك التوافقي يردّ صيغ العرض ولام-الألف إلى حروفها الأصلية،
            // ثم تُطبَّق القواعد الصريحة أدناه للحفاظ على تطبيق المشروع الحالي.
            decomposed = prepared.Normalize(NormalizationForm.FormKC);
        }
        catch (ArgumentException)
        {
            decomposed = prepared;
        }

        var sb = new StringBuilder(decomposed.Length);
        foreach (var raw in decomposed)
        {
            // علامات اتجاه ومسافات غير مرئية يضيفها تخطيط العربية؛ لا معنى لها في المطابقة.
            if (raw is (>= '\u200B' and <= '\u200F')
                or (>= '\u202A' and <= '\u202E')
                or (>= '\u2066' and <= '\u2069')
                or '\uFEFF' or '\u00AD')
            {
                continue;
            }

            // توحيد الأرقام العربية والفارسية
            if (raw is >= '\u0660' and <= '\u0669')
            {
                sb.Append((char)('0' + (raw - '\u0660')));
                continue;
            }

            if (raw is >= '\u06F0' and <= '\u06F9')
            {
                sb.Append((char)('0' + (raw - '\u06F0')));
                continue;
            }

            sb.Append(raw switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ى' or 'ی' => 'ي',
                'ؤ' => 'و',
                'ئ' => 'ي',
                'ة' or 'ہ' or 'ۃ' or 'ە' => 'ه',
                'ک' => 'ك',
                // همزات ومقادير تُنتجها الأشكال التوافقية بعد التفكيك.
                '\u0653' or '\u0654' or '\u0655' => '\0',
                '\u064B' or '\u064C' or '\u064D' or '\u064E' or '\u064F' or
                '\u0650' or '\u0651' or '\u0652' or '\u0640' => '\0',
                _ => raw
            });
        }

        return sb.Replace("\0", string.Empty).ToString();
    }

    /// <summary>هل يحتوي النص على أي كلمة من الكلمات المعطاة؟</summary>
    public static bool HasAny(string? text, params string[] keywords)
        => !string.IsNullOrEmpty(text)
           && keywords.Any(k => !string.IsNullOrEmpty(k) && text.Contains(k, StringComparison.Ordinal));
}
