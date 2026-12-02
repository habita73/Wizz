namespace Wizz.Application.Devices;

/// <summary>
/// ذاكرة مؤقتة صغيرة لاستثناءات المسح داخل شاشة البيع. تحفظ آخر الاستثناءات
/// بلا تكرار للرمز نفسه، وبسقف ثابت كي لا تكبر الواجهة مع طول الوردية.
/// لا قاعدة بيانات ولا كتابة؛ مجرد حالة في الذاكرة.
/// </summary>
public sealed class ScanExceptionBuffer
{
    private readonly List<BarcodeScanMatchResult> items = new();

    /// <summary>سقف عدد الاستثناءات المعروضة.</summary>
    public ScanExceptionBuffer(int capacity = 8)
    {
        if (capacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        Capacity = capacity;
    }

    /// <summary>السقف الفعّال.</summary>
    public int Capacity { get; }

    /// <summary>الاستثناءات المعروضة، الأحدث أولًا.</summary>
    public IReadOnlyList<BarcodeScanMatchResult> Items => items;

    /// <summary>يُدخل استثناءً جديدًا؛ الرمز المكرّر يُحدَّث مكانه ولا يتضاعف.</summary>
    public void Add(BarcodeScanMatchResult result)
    {
        if (!result.IsException)
        {
            return;
        }

        Remove(result.Code);
        items.Insert(0, result);
        if (items.Count > Capacity)
        {
            items.RemoveRange(Capacity, items.Count - Capacity);
        }
    }

    /// <summary>يزيل استثناء رمز بعينه، مع تجاهل حالة الأحرف.</summary>
    public void Remove(string code) =>
        items.RemoveAll(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>يفرغ كل الاستثناءات.</summary>
    public void Clear() => items.Clear();
}
