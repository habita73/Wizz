namespace Wizz.Presentation.Services;

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;

/// <summary>
/// إعدادات الاتصال بالشبكة المحلية: السماح للهواتف والأجهزة على نفس الشبكة
/// بفتح واجهة Wizz. تُحفظ في ملف JSON محلي (بلا تغيير قاعدة البيانات)،
/// والافتراضي مغلق (استماع محلي فقط على 127.0.0.1).
/// </summary>
public sealed record NetworkAccessSettings
{
    /// <summary>السماح بالاتصال من الشبكة المحلية.</summary>
    public bool AllowLan { get; init; }

    /// <summary>منفذ HTTP للاستماع (الافتراضي 5183).</summary>
    public int Port { get; init; } = NetworkAccessSettings.DefaultPort;

    /// <summary>عنوان الاستماع المحلي عند إغلاق الشبكة (127.0.0.1).</summary>
    public string LocalBind { get; init; } = "127.0.0.1";

    /// <summary>عنوان الاستماع عند فتح الشبكة (0.0.0.0).</summary>
    public string LanBind { get; init; } = "0.0.0.0";

    public const int DefaultPort = 5183;

    /// <summary>عنوان الفتح الفعلي حسب الحالة.</summary>
    [JsonIgnore]
    public string EffectiveBind => AllowLan ? LanBind : LocalBind;

    /// <summary>عنوان URL الفعلي للاستماع.</summary>
    [JsonIgnore]
    public string EffectiveUrl => $"http://{EffectiveBind}:{Port}";

    /// <summary>الرابط المحلي للكمبيوتر نفسه.</summary>
    [JsonIgnore]
    public string LocalUrl => $"http://127.0.0.1:{Port}";

    /// <summary>يقرأ القيم الابتدائية من إعداد التشغيل ثم يعيد التنظيم.</summary>
    public static NetworkAccessSettings FromConfiguration(IConfiguration? configuration)
    {
        if (configuration is null)
        {
            return new NetworkAccessSettings().Normalize();
        }

        return new NetworkAccessSettings
        {
            AllowLan = configuration.GetValue("Network:AllowLan", false),
            Port = configuration.GetValue("Network:Port", DefaultPort),
            LocalBind = configuration["Network:LocalBind"] ?? "127.0.0.1",
            LanBind = configuration["Network:LanBind"] ?? "0.0.0.0",
        }.Normalize();
    }

    /// <summary>يعيد نسخة منظّمة ضمن القيم المدعومة.</summary>
    public NetworkAccessSettings Normalize()
    {
        var port = Port is < 1024 or > 65535 ? DefaultPort : Port;
        var local = string.IsNullOrWhiteSpace(LocalBind) ? "127.0.0.1" : LocalBind.Trim();
        var lan = string.IsNullOrWhiteSpace(LanBind) ? "0.0.0.0" : LanBind.Trim();

        return this with { Port = port, LocalBind = local, LanBind = lan };
    }
}

/// <summary>
/// مخزن إعدادات الشبكة في ملف JSON محلي.
/// يرفع حدث <see cref="Changed"/> بعد الحفظ ليُعيد المضيف ضبط عناوين الاستماع فورًا.
/// </summary>
public sealed class NetworkAccessSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly object _gate = new();
    private readonly string? _settingsPath;
    private NetworkAccessSettings _current;

    public NetworkAccessSettingsStore(IConfiguration configuration)
        : this(configuration, explicitPath: null)
    {
    }

    public NetworkAccessSettingsStore(IConfiguration configuration, string? explicitPath)
    {
        _settingsPath = string.IsNullOrWhiteSpace(explicitPath) ? ResolveSettingsPath() : explicitPath;
        var initial = NetworkAccessSettings.FromConfiguration(configuration);
        _current = Load(_settingsPath) ?? initial;
    }

    private NetworkAccessSettingsStore(NetworkAccessSettings settings)
    {
        _settingsPath = null;
        _current = settings.Normalize();
    }

    /// <summary>مخزن في الذاكرة للاختبارات دون كتابة أي ملف.</summary>
    public static NetworkAccessSettingsStore CreateInMemory(NetworkAccessSettings? settings = null)
        => new(settings ?? new NetworkAccessSettings());

    public string SettingsPath => _settingsPath ?? string.Empty;

    public NetworkAccessSettings Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>يُرفع بعد حفظ إعدادات جديدة كي يُعاد ضبط عناوين الاستماع.</summary>
    public event EventHandler<NetworkAccessSettings>? Changed;

    public NetworkAccessSettings Save(NetworkAccessSettings settings)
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
        var overridePath = Environment.GetEnvironmentVariable("WIZZ_NETWORK_SETTINGS_PATH");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return overridePath;
        }

        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(baseDir))
        {
            baseDir = AppContext.BaseDirectory;
        }

        return Path.Combine(baseDir, "Wizz", "network-settings.json");
    }

    private static NetworkAccessSettings? Load(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(path, Encoding.UTF8);
            var loaded = JsonSerializer.Deserialize<NetworkAccessSettings>(json, JsonOptions);
            return loaded?.Normalize();
        }
        catch
        {
            return null;
        }
    }

    private static void Write(string? path, NetworkAccessSettings settings)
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

/// <summary>مساعدات لعرض عناوين الشبكة المحلية للهاتف.</summary>
public static class NetworkAddressHelper
{
    /// <summary>يعيد عناوين IPv4 للشبكات المحلية النشطة (باستثناء loopback والواجهات الافتراضية).</summary>
    public static IReadOnlyList<string> GetLanAddresses()
    {
        var results = new List<string>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up
                    || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                var name = nic.Name + " " + nic.Description;
                if (name.Contains("vEthernet", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("Tailscale", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("WSL", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("Docker", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("VMware", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("VirtualBox", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var properties = nic.GetIPProperties();
                // الشبكات الوهمية بلا بوابة محلية؛ نُبقي واجهات الشبكة الفعلية (واي فاي/إيثرنت) فقط.
                var hasGateway = properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                if (!hasGateway)
                {
                    continue;
                }

                foreach (var unicast in properties.UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork)
                    {
                        continue;
                    }

                    var ip = unicast.Address.ToString();
                    if (ip.StartsWith("127.", StringComparison.Ordinal) || ip.StartsWith("169.254.", StringComparison.Ordinal) || ip.StartsWith("100.", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!results.Contains(ip, StringComparer.Ordinal))
                    {
                        results.Add(ip);
                    }
                }
            }
        }
        catch
        {
            // الوصول للواجهات قد يفشل في بيئات محصورة؛ نعيد ما توفر.
        }

        return results;
    }

    /// <summary>يأخذ أول عنوان محلي مناسب أو null.</summary>
    public static string? GetPrimaryLanAddress() => GetLanAddresses().FirstOrDefault();
}
