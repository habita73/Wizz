namespace Wizz.Infrastructure.Printing;

using System.Text;

/// <summary>
/// إيصال استقبله المستمع المحلي عبر منفذ الطابعة الشبكية الافتراضية.
/// يُحفظ في الذاكرة للعرض، وفي ملف نصي مستقل ليبقى بعد إغلاق التطبيق.
/// </summary>
public sealed record CapturedPrintJob(
    Guid Id,
    DateTimeOffset ReceivedAt,
    string Source,
    int ByteCount,
    string Text);

/// <summary>
/// مخزن الإيصالات التي يستقبلها المستمع المحلي. آمن في الخيوط، يحتفظ بآخر عدد محدود،
/// ويحفظ كل إيصال في ملف نصي داخل مجلد محدد حتى يمكن العثور عليه بعد إعادة تشغيل Wizz.
/// </summary>
public sealed class VirtualPrintStore
{
    private readonly object _gate = new();
    private readonly List<CapturedPrintJob> _jobs = new();
    private readonly int _maxJobs;
    private readonly string? _captureDirectory;

    public VirtualPrintStore(int maxJobs = 50, string? captureDirectory = null)
    {
        _maxJobs = Math.Max(1, maxJobs);

        if (!string.IsNullOrWhiteSpace(captureDirectory))
        {
            _captureDirectory = captureDirectory.Trim();
            System.IO.Directory.CreateDirectory(_captureDirectory);
            LoadExisting();
        }
    }

    /// <summary>المجلد الذي تُحفظ فيه الإيصالات المستقبَلة.</summary>
    public string? CaptureDirectory => _captureDirectory;

    /// <summary>يُثار عند إضافة إيصال أو حذف المعروض.</summary>
    public event EventHandler? Changed;

    /// <summary>عدد الإيصالات المحفوظة حاليًا.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _jobs.Count;
            }
        }
    }

    /// <summary>نسخة للقراءة فقط من الإيصالات، الأحدث أولًا.</summary>
    public IReadOnlyList<CapturedPrintJob> Snapshot()
    {
        lock (_gate)
        {
            return _jobs.ToArray();
        }
    }

    /// <summary>يضيف إيصالًا ويحفظه في ملف، ثم يحذف الأقدم تجاوزًا للحد المسموح.</summary>
    public void Add(CapturedPrintJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        lock (_gate)
        {
            Persist(job);
            _jobs.Insert(0, job);
            Trim();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>يفرغ القائمة ويحذف ملفات الإيصالات المعروضة. لا يمس بيانات البيع.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _jobs.Clear();

            if (!string.IsNullOrWhiteSpace(_captureDirectory))
            {
                try
                {
                    foreach (var file in System.IO.Directory.GetFiles(_captureDirectory!, "*.txt"))
                    {
                        File.Delete(file);
                    }
                }
                catch (IOException)
                {
                    // يبقى العرض مفرغًا حتى لو تعذّر حذف أحد الملفات.
                }
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void LoadExisting()
    {
        var files = System.IO.Directory.GetFiles(_captureDirectory!, "*.txt")
            .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            try
            {
                var info = new FileInfo(file);
                _jobs.Add(new CapturedPrintJob(
                    Guid.NewGuid(),
                    info.CreationTime,
                    "ملف محفوظ",
                    (int)Math.Min(info.Length, int.MaxValue),
                    File.ReadAllText(file, Encoding.UTF8)));
            }
            catch (IOException)
            {
                // ملف تالف أو مقفل: يُتجاوز دون إيقاف التطبيق.
            }
        }

        Trim();
    }

    private void Persist(CapturedPrintJob job)
    {
        if (string.IsNullOrWhiteSpace(_captureDirectory))
        {
            return;
        }

        try
        {
            var stamp = job.ReceivedAt.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            var path = Path.Combine(_captureDirectory!, $"{stamp}-{job.Id:N}.txt");
            File.WriteAllText(path, job.Text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (IOException)
        {
            // العرض في الذاكرة يبقى متاحًا حتى لو تعذّر حفظ الملف.
        }
    }

    private void Trim()
    {
        while (_jobs.Count > _maxJobs)
        {
            _jobs.RemoveAt(_jobs.Count - 1);
        }
    }
}
