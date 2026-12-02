using Wizz.Domain;

namespace Wizz.Domain.Tests;

/// <summary>اختبارات حفظ وإعدادات الطباعة في كيان المتجر.</summary>
public sealed class StorePrinterSettingsTests
{
    [Fact]
    public void Constructor_UsesSafeDefaults()
    {
        var store = new Store("متجر النور");

        Assert.Equal("", store.PrinterName);
        Assert.Equal("Utf8", store.PrintProtocol);
        Assert.Equal(80, store.PaperWidthMm);
        Assert.Equal(30, store.CutLengthMm);
    }

    [Fact]
    public void Constructor_AppliesPrinterSettings()
    {
        var store = new Store(
            "متجر النور",
            printerName: "  XP-480B  ",
            printProtocol: "tspl",
            paperWidthMm: 58,
            cutLengthMm: 20);

        Assert.Equal("XP-480B", store.PrinterName);
        Assert.Equal("Tspl", store.PrintProtocol);
        Assert.Equal(58, store.PaperWidthMm);
        Assert.Equal(20, store.CutLengthMm);
    }

    [Fact]
    public void UpdateSettings_ChangesPrinterSettingsAndKeepsStoreIdentity()
    {
        var store = new Store("متجر النور", inventoryEnabled: false);
        var originalId = store.Id;

        store.UpdateSettings(
            "متجر النور الجديد", null, null, null, null, false,
            inventoryEnabled: false,
            printerName: "طابعة النظام الافتراضية",
            printProtocol: "Tspl",
            paperWidthMm: 80,
            cutLengthMm: 40);

        Assert.Equal(originalId, store.Id);
        Assert.Equal("متجر النور الجديد", store.Name);
        Assert.Equal("طابعة النظام الافتراضية", store.PrinterName);
        Assert.Equal("Tspl", store.PrintProtocol);
        Assert.Equal(40, store.CutLengthMm);
        Assert.False(store.InventoryEnabled);
        Assert.NotNull(store.UpdatedAt);
    }

    [Fact]
    public void UpdateSettings_EmptyPrinterNameMeansSystemDefault()
    {
        var store = new Store("متجر النور", printerName: "XP-480B");

        store.UpdateSettings("متجر النور", null, null, null, null, false, printerName: "   ");

        Assert.Equal("", store.PrinterName);
    }

    [Theory]
    [InlineData("Pdf")]
    [InlineData("raw")]
    public void Constructor_RejectsUnknownProtocol(string protocol)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Store("متجر النور", printProtocol: protocol));
    }

    [Theory]
    [InlineData(39)]
    [InlineData(121)]
    public void Constructor_RejectsOutOfRangePaperWidth(int width)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Store("متجر النور", paperWidthMm: width));
    }

    [Theory]
    [InlineData(9)]
    [InlineData(201)]
    public void UpdateSettings_RejectsOutOfRangeCutLength(int cut)
    {
        var store = new Store("متجر النور");

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            store.UpdateSettings("متجر النور", null, null, null, null, false, cutLengthMm: cut));
    }
}
