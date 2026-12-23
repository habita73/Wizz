namespace Wizz.Presentation.Services;

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;

/// <summary>أنماط مصدر قراءة الباركود.</summary>
public static class BarcodeReaderModes
{
    public const string Both = "both";
    public const string Hid = "hid";
    public const string External = "external";
}

/// <summary>سلوك القراءة في الصفحات غير شاشة البيع.</summary>
public static class BarcodeReaderOtherPageBehaviors
{
    public const string Confirm = "confirm";
    public const string Navigate = "navigate";
    public const string Ignore = "ignore";
}

/// <summary>سلوك المطابقة الجزئية للباركود.</summary>
public static class BarcodeReaderPartialMatchBehaviors
{
    public const string Exception = "exception";
    public const string Ignore = "ignore";
    public const string AutoAddSingle = "autoadd";
}

/// <summary>
/// إعدادات قارئ الباركود المحلية: مصدر القراءة، القارئ الخارجي (TCP/COM)،
/// سلوك القراءة من الصفحات الأخرى، مهلة تجاهل التكرار، وسلوك المطابقة الجزئية.
/// لا تُحفظ في قاعدة البيانات؛ تُحفظ في ملف JSON محلي بجانب إعدادات المستخدم.
/// </summary>
public sealed record BarcodeReaderSettings
{
    /// <summary><see cref="BarcodeReaderModes"/>: both / hid / external.</summary>
    public string Mode { get; init; } = BarcodeReaderModes.Both;

    /// <summary>منفذ COM أو Bluetooth SPP (فارغ = معطّل).</summary>
    public string SerialPort { get; init; } = string.Empty;

    /// <summary>سرعة المنفذ التسلسلي.</summary>
    public int SerialBaudRate { get; init; } = 9600;

    /// <summary>منفذ استقبال TCP للقارئ الخارجي (0 = معطّل).</summary>
    public int TcpPort { get; init; }

    /// <summary>عنوان الاستماع: 127.0.0.1 للجهاز نفسه أو 0.0.0.0 للشبكة المحلية.</summary>
    public string TcpBind { get; init; } = "127.0.0.1";

    /// <summary><see cref="BarcodeReaderOtherPageBehaviors"/>.</summary>
    public string OtherPageBehavior { get; init; } = BarcodeReaderOtherPageBehaviors.Confirm;

    /// <summary>مهلة تجاهل تكرار نفس الرمز بالمللي ثانية (0 = بلا تجاهل).</summary>
    public int DuplicateWindowMs { get; init; } = 1000;

    /// <summary><see cref="BarcodeReaderPartialMatchBehaviors"/>.</summary>
    public string PartialMatchBehavior { get; init; } = BarcodeReaderPartialMatchBehaviors.Exception;

    [JsonIgnore]
    public bool HidEnabled => !string.Equals(Mode, BarcodeReaderModes.External, StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool ExternalEnabled =>
        !string.Equals(Mode, BarcodeReaderModes.Hid, StringComparison.OrdinalIgnoreCase)
        && (SerialPort.Length > 0 || TcpPort > 0);

    /// <summary>يقرأ القيم الابتدائية من إعداد التشغيل (appsettings/متغيرات البيئة).</summary>
    public static BarcodeReaderSettings FromConfiguration(IConfiguration? configuration)
    {
        if (configuration is null)
        {
            return new BarcodeReaderSettings().Normalize();
        }

        var port = configuration.GetValue("Scanner:TcpPort", 0);
        var baud = configuration.GetValue("Scanner:SerialBaudRate", 9600);
        var duplicate = configuration.GetValue("Scanner:DuplicateWindowMs", 1000);

        return new BarcodeReaderSettings
        {
            Mode = configuration["Scanner:Mode"] ?? BarcodeReaderModes.Both,
            SerialPort = configuration["Scanner:SerialPort"] ?? string.Empty,
            SerialBaudRate = baud,
            TcpPort = port,
            TcpBind = configuration["Scanner:TcpBind"] ?? "127.0.0.1",
            OtherPageBehavior = configuration["Scanner:OtherPageBehavior"] ?? BarcodeReaderOtherPageBehaviors.Confirm,
            DuplicateWindowMs = duplicate,
            PartialMatchBehavior = configuration["Scanner:PartialMatchBehavior"] ?? BarcodeReaderPartialMatchBehaviors.Exception,
        }.Normalize();
    }

    /// <summary>يعيد نسخة منظّمة ضمن القيم المدعومة.</summary>
    public BarcodeReaderSettings Normalize()
    {
        var mode = (Mode ?? string.Empty).Trim().ToLowerInvariant();
        if (mode != BarcodeReaderModes.Hid && mode != BarcodeReaderModes.External)
        {
            mode = BarcodeReaderModes.Both;
        }

        var tcpPort = TcpPort is < 0 or > 65535 ? 0 : TcpPort;
        var bind = (TcpBind ?? string.Empty).Trim();
        if (bind.Length == 0)
        {
            bind = "127.0.0.1";
        }

        var serialPort = (SerialPort ?? string.Empty).Trim();
        var baud = SerialBaudRate <= 0 ? 9600 : SerialBaudRate;

        var otherPage = (OtherPageBehavior ?? string.Empty).Trim().ToLowerInvariant();
        if (otherPage != BarcodeReaderOtherPageBehaviors.Navigate && otherPage != BarcodeReaderOtherPageBehaviors.Ignore)
        {
            otherPage = BarcodeReaderOtherPageBehaviors.Confirm;
        }

        var duplicate = Math.Clamp(DuplicateWindowMs, 0, 10000);

        var partial = (PartialMatchBehavior ?? string.Empty).Trim().ToLowerInvariant();
        if (partial != BarcodeReaderPartialMatchBehaviors.Ignore && partial != BarcodeReaderPartialMatchBehaviors.AutoAddSingle)
        {
            partial = BarcodeReaderPartialMatchBehaviors.Exception;
        }

        return this with
        {
            Mode = mode,
            SerialPort = serialPort,
            SerialBaudRate = baud,
            TcpPort = tcpPort,
            TcpBind = bind,
            OtherPageBehavior = otherPage,
            DuplicateWindowMs = duplicate,
            PartialMatchBehavior = partial,
        };
    }

    /// <summary>الحقول التي يحتاجها سكربت المتصفح لتطبيق الإعدادات لحظيًا.</summary>
    public object ToScriptPayload() => new
    {
        mode = Mode,
        otherPage = OtherPageBehavior,
        duplicateWindowMs = DuplicateWindowMs,
    };
}

/// <summary>
/// مخزن إعدادات قارئ الباركود في ملف JSON محلي (بلا تغيير قاعدة البيانات).
/// عند غياب الملف تُستخدم القيم الابتدائية من إعداد التشغيل.
/// </summary>
public sealed class BarcodeReaderSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly object _gate = new();
    private readonly string? _settingsPath;
    private BarcodeReaderSettings _current;

    /// <summary>البناء المستخدم في التطبيق: يقرأ/يكتب الملف المحلي.</summary>
    public BarcodeReaderSettingsStore(IConfiguration configuration)
        : this(configuration, explicitPath: null)
    {
    }

    /// <summary>بناء يسمح بتحديد مسار ملف صريح (يُستخدم في الاختبارات دون لمس مسار المستخدم).</summary>
    public BarcodeReaderSettingsStore(IConfiguration configuration, string? explicitPath)
    {
        _settingsPath = string.IsNullOrWhiteSpace(explicitPath) ? ResolveSettingsPath() : explicitPath;
        var initial = BarcodeReaderSettings.FromConfiguration(configuration);
        _current = Load(_settingsPath) ?? initial;
    }

    private BarcodeReaderSettingsStore(BarcodeReaderSettings settings)
    {
        _settingsPath = null;
        _current = settings.Normalize();
    }

    /// <summary>مخزن في الذاكرة للاختبارات دون كتابة أي ملف.</summary>
    public static BarcodeReaderSettingsStore CreateInMemory(BarcodeReaderSettings? settings = null)
        => new(settings ?? new BarcodeReaderSettings());

    /// <summary>مسار الملف المحلي، أو فراغ في المخزن الذاكرتي.</summary>
    public string SettingsPath => _settingsPath ?? string.Empty;

    /// <summary>الإعدادات الحالية (نسخة غير قابلة للتعديل).</summary>
    public BarcodeReaderSettings Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>يُرفع بعد حفظ إعدادات جديدة ليُعاد تطبيقها على القارئ والمتصفح.</summary>
    public event EventHandler<BarcodeReaderSettings>? Changed;

    /// <summary>يحفظ الإعدادات بعد تنظيمها ويرفع حدث التغيير.</summary>
    public BarcodeReaderSettings Save(BarcodeReaderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = settings.Normalize();

        lock (_gate)
        {
            Write(_settingsPath, normalized);
            _current = normalized;
        }

        Changed?.Invoke(this, normalized);
        return normalized;
    }

    public static string ResolveSettingsPath()
    {
        var overridePath = Environment.GetEnvironmentVariable("WIZZ_BARCODE_SETTINGS_PATH");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return overridePath;
        }

        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(baseDir))
        {
            baseDir = AppContext.BaseDirectory;
        }

        return Path.Combine(baseDir, "Wizz", "barcode-reader-settings.json");
    }

    private static BarcodeReaderSettings? Load(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(path, Encoding.UTF8);
            var loaded = JsonSerializer.Deserialize<BarcodeReaderSettings>(json, JsonOptions);
            return loaded?.Normalize();
        }
        catch
        {
            // ملف تالف أو غير قابل للقراءة: نعود إلى قيم التشغيل الآمنة.
            return null;
        }
    }

    private static void Write(string? path, BarcodeReaderSettings settings)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var temp = path + ".tmp";
        File.WriteAllText(temp, json, new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
    }
}
