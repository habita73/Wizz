using Microsoft.Extensions.Configuration;
using Wizz.Presentation.Services;

namespace Wizz.Presentation.Tests;

/// <summary>
/// إعدادات قارئ الباركود المحلية: قراءة القيم الابتدائية، التنظيم، والحفظ في ملف JSON
/// دون أي تغيير في قاعدة البيانات.
/// </summary>
public sealed class BarcodeReaderSettingsTests
{
    [Fact]
    public void Defaults_AreSafe()
    {
        var settings = new BarcodeReaderSettings().Normalize();

        Assert.Equal(BarcodeReaderModes.Both, settings.Mode);
        Assert.Equal(BarcodeReaderOtherPageBehaviors.Confirm, settings.OtherPageBehavior);
        Assert.Equal(BarcodeReaderPartialMatchBehaviors.Exception, settings.PartialMatchBehavior);
        Assert.Equal(1000, settings.DuplicateWindowMs);
        Assert.Equal("127.0.0.1", settings.TcpBind);
        Assert.Equal(9600, settings.SerialBaudRate);
        Assert.True(settings.HidEnabled);
        Assert.False(settings.ExternalEnabled);
    }

    [Fact]
    public void ShippedAppSettings_EnableLocalTcpListenerOn52000()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Wizz.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "src", "Wizz.Presentation", "Wizz.Presentation", "appsettings.json");
        var configuration = new ConfigurationBuilder().AddJsonFile(path, optional: false).Build();

        var settings = BarcodeReaderSettings.FromConfiguration(configuration);

        Assert.Equal(BarcodeReaderModes.Both, settings.Mode);
        Assert.Equal(52000, settings.TcpPort);
        Assert.Equal("127.0.0.1", settings.TcpBind);
        Assert.True(settings.ExternalEnabled);
        Assert.True(settings.HidEnabled);
    }

    [Fact]
    public void Normalize_ClampsInvalidValuesToSupportedDefaults()
    {
        var settings = new BarcodeReaderSettings
        {
            Mode = "unknown",
            SerialPort = "  COM3  ",
            SerialBaudRate = -5,
            TcpPort = 70000,
            TcpBind = "   ",
            OtherPageBehavior = "nope",
            DuplicateWindowMs = 999999,
            PartialMatchBehavior = "nope",
        }.Normalize();

        Assert.Equal(BarcodeReaderModes.Both, settings.Mode);
        Assert.Equal("COM3", settings.SerialPort);
        Assert.Equal(9600, settings.SerialBaudRate);
        Assert.Equal(0, settings.TcpPort);
        Assert.Equal("127.0.0.1", settings.TcpBind);
        Assert.Equal(BarcodeReaderOtherPageBehaviors.Confirm, settings.OtherPageBehavior);
        Assert.Equal(10000, settings.DuplicateWindowMs);
        Assert.Equal(BarcodeReaderPartialMatchBehaviors.Exception, settings.PartialMatchBehavior);
    }

    [Fact]
    public void ExternalEnabled_RequiresAConfiguredChannelAndExternalAllowedMode()
    {
        var tcp = new BarcodeReaderSettings { TcpPort = 52345 };
        Assert.True(tcp.ExternalEnabled);
        Assert.True(tcp.HidEnabled);

        var com = new BarcodeReaderSettings { SerialPort = "COM4" };
        Assert.True(com.ExternalEnabled);

        var hidOnly = new BarcodeReaderSettings { Mode = BarcodeReaderModes.Hid, TcpPort = 52345 };
        Assert.False(hidOnly.ExternalEnabled);
        Assert.True(hidOnly.HidEnabled);

        var externalOnly = new BarcodeReaderSettings { Mode = BarcodeReaderModes.External, TcpPort = 52345 };
        Assert.True(externalOnly.ExternalEnabled);
        Assert.False(externalOnly.HidEnabled);

        var noChannel = new BarcodeReaderSettings { Mode = BarcodeReaderModes.External };
        Assert.False(noChannel.ExternalEnabled);
    }

    [Fact]
    public void FromConfiguration_ReadsOperationalInitialValues()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Scanner:Mode"] = "external",
                ["Scanner:SerialPort"] = "COM7",
                ["Scanner:SerialBaudRate"] = "115200",
                ["Scanner:TcpPort"] = "52345",
                ["Scanner:TcpBind"] = "0.0.0.0",
                ["Scanner:OtherPageBehavior"] = "navigate",
                ["Scanner:DuplicateWindowMs"] = "500",
                ["Scanner:PartialMatchBehavior"] = "ignore",
            })
            .Build();

        var settings = BarcodeReaderSettings.FromConfiguration(configuration);

        Assert.Equal(BarcodeReaderModes.External, settings.Mode);
        Assert.Equal("COM7", settings.SerialPort);
        Assert.Equal(115200, settings.SerialBaudRate);
        Assert.Equal(52345, settings.TcpPort);
        Assert.Equal("0.0.0.0", settings.TcpBind);
        Assert.Equal(BarcodeReaderOtherPageBehaviors.Navigate, settings.OtherPageBehavior);
        Assert.Equal(500, settings.DuplicateWindowMs);
        Assert.Equal(BarcodeReaderPartialMatchBehaviors.Ignore, settings.PartialMatchBehavior);
    }

    [Fact]
    public void Store_SaveThenReload_RoundTripsThroughJsonFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wizz-barcode-tests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "barcode-reader-settings.json");
        try
        {
            var configuration = new ConfigurationBuilder().Build();
            var store = new BarcodeReaderSettingsStore(configuration, path);
            var changed = 0;
            store.Changed += (_, _) => changed++;

            var saved = store.Save(new BarcodeReaderSettings
            {
                Mode = BarcodeReaderModes.External,
                SerialPort = "COM5",
                SerialBaudRate = 19200,
                TcpPort = 52345,
                TcpBind = "0.0.0.0",
                OtherPageBehavior = BarcodeReaderOtherPageBehaviors.Navigate,
                DuplicateWindowMs = 750,
                PartialMatchBehavior = BarcodeReaderPartialMatchBehaviors.AutoAddSingle,
            });

            Assert.Equal(1, changed);
            Assert.True(File.Exists(path));

            var reloaded = new BarcodeReaderSettingsStore(configuration, path).Current;
            Assert.Equal(saved, reloaded);
            Assert.Equal(BarcodeReaderModes.External, reloaded.Mode);
            Assert.Equal("COM5", reloaded.SerialPort);
            Assert.Equal(19200, reloaded.SerialBaudRate);
            Assert.Equal(52345, reloaded.TcpPort);
            Assert.Equal("0.0.0.0", reloaded.TcpBind);
            Assert.Equal(BarcodeReaderOtherPageBehaviors.Navigate, reloaded.OtherPageBehavior);
            Assert.Equal(750, reloaded.DuplicateWindowMs);
            Assert.Equal(BarcodeReaderPartialMatchBehaviors.AutoAddSingle, reloaded.PartialMatchBehavior);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void Store_CorruptFile_FallsBackToOperationalConfiguration()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wizz-barcode-tests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "barcode-reader-settings.json");
        Directory.CreateDirectory(dir);
        File.WriteAllText(path, "{ this is not json");
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Scanner:TcpPort"] = "52345",
                    ["Scanner:TcpBind"] = "127.0.0.1",
                })
                .Build();

            var store = new BarcodeReaderSettingsStore(configuration, path);

            Assert.Equal(52345, store.Current.TcpPort);
            Assert.Equal(BarcodeReaderModes.Both, store.Current.Mode);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void ToScriptPayload_ContainsOnlyReaderScriptFields()
    {
        var payload = new BarcodeReaderSettings
        {
            Mode = BarcodeReaderModes.External,
            OtherPageBehavior = BarcodeReaderOtherPageBehaviors.Ignore,
            DuplicateWindowMs = 250,
            TcpPort = 52345,
        }.Normalize().ToScriptPayload();

        var json = System.Text.Json.JsonSerializer.Serialize(payload);

        Assert.Contains("\"mode\":\"external\"", json);
        Assert.Contains("\"otherPage\":\"ignore\"", json);
        Assert.Contains("\"duplicateWindowMs\":250", json);
        Assert.DoesNotContain("tcpPort", json);
    }
}
