namespace Wizz.Application.Devices;

/// <summary>
/// يجمّع المحارف القادمة من قارئ خارجي (USB/Serial أو Bluetooth SPP أو TCP) حتى نهاية الرمز
/// (CR أو LF). لا يعيد رموزًا بلا نهاية إلا عبر Flush عند الحاجة.
/// </summary>
public sealed class SerialScanFramer
{
    public const int MaxCodeLength = 256;

    private readonly System.Text.StringBuilder _buffer = new();
    private bool _overflowed;

    /// <summary>هل يوجد جزء غير مكتمل من رمز؟</summary>
    public bool HasPending => _buffer.Length > 0 && !_overflowed;

    /// <summary>يعالج جزءًا من البيانات ويعيد الرموز المكتملة (المنتهية بـ CR/LF).</summary>
    public IReadOnlyList<string> Feed(string? chunk)
    {
        var results = new List<string>();
        if (string.IsNullOrEmpty(chunk))
        {
            return results;
        }

        foreach (var ch in chunk)
        {
            Feed(ch, results);
        }

        return results;
    }

    /// <summary>يعالج محرفًا واحدًا ويعيد الرموز المكتملة (غالبًا بلا نتيجة).</summary>
    public IReadOnlyList<string> Feed(char ch)
    {
        var results = new List<string>();
        Feed(ch, results);
        return results;
    }

    /// <summary>يعيد الجزء المعلّق كرمز عند انتهاء مهلة السكون (للاتصال الذي لا يرسل CR/LF).</summary>
    public string? Flush()
    {
        if (_overflowed || _buffer.Length == 0)
        {
            Reset();
            return null;
        }

        var code = _buffer.ToString().Trim();
        Reset();
        return code.Length > 0 ? code : null;
    }

    /// <summary>يتخلص من أي جزء معلّق (مثل عند انقطاع الاتصال).</summary>
    public void Reset()
    {
        _buffer.Clear();
        _overflowed = false;
    }

    private void Feed(char ch, List<string> results)
    {
        if (ch == '\r' || ch == '\n')
        {
            if (!_overflowed)
            {
                var code = _buffer.ToString().Trim();
                if (code.Length > 0)
                {
                    results.Add(code);
                }
            }

            _buffer.Clear();
            _overflowed = false;
            return;
        }

        // نتجاهل محارف التحكم غير الفاصلة (مثل NUL) كي لا تدخل في الرمز.
        if (char.IsControl(ch))
        {
            return;
        }

        if (_overflowed)
        {
            return;
        }

        if (_buffer.Length >= MaxCodeLength)
        {
            // رمز أطول من الحد: نهمله كله حتى الفاصل التالي بدل اقتطاعه.
            _buffer.Clear();
            _overflowed = true;
            return;
        }

        _buffer.Append(ch);
    }
}
