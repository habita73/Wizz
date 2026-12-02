using System.Text.RegularExpressions;
using Wizz.Application.Receipts;

namespace Wizz.Integration.Tests;

/// <summary>
/// اختبارات مُولّد QR محلي الصنع. المصفوفات المتوقعة مطابقة تمامًا لمخرجات مكتبة qrcode المرجعية
/// بمستوى تصحيح M ووضع البايت، تحقّق منها مقابل الإصدار 1 والإصدار 5 ذي مجموعات الكتل المتعددة.
/// </summary>
public sealed class QrCodeSvgTests
{
    private static readonly string[] Version1Expected =
    [
        "111111100001101111111",
        "100000101101101000001",
        "101110100011101011101",
        "101110100010001011101",
        "101110101010101011101",
        "100000100000101000001",
        "111111101010101111111",
        "000000000001100000000",
        "101010100111000010010",
        "001100000111001101110",
        "101111110010101111111",
        "010010011000000000001",
        "111101100000101011111",
        "000000001110100101100",
        "111111100000111110011",
        "100000100101000010000",
        "101110101101010011110",
        "101110100100101001110",
        "101110101001101110001",
        "100000100010000100010",
        "111111101100101101011"
    ];

    private static readonly string[] Version5Expected =
    [
        "1111111010101110100110000101001111111",
        "1000001001010100001101011010001000001",
        "1011101000101111010001101011101011101",
        "1011101010111110100010101101001011101",
        "1011101010101110110010111101101011101",
        "1000001010100010110110000110101000001",
        "1111111010101010101010101010101111111",
        "0000000011111100100001011001000000000",
        "1000101110110110100110010010111111001",
        "1101010111101110001100101101010110011",
        "0100011101101001010100111101100001100",
        "1100110010011101110111110001100001100",
        "1011111001001000111001001010011111100",
        "0011000011110001000011011101110010110",
        "1001001100101111110000011001110001010",
        "1100110101000001111010110001010110110",
        "0000001100010010001000101010101001001",
        "1011110011000110100111000101010110001",
        "1001011010110100110011000001101001100",
        "1111110010110100010001001001110001101",
        "1110101001010101111101010010111111111",
        "0111000011111001010000111101111010110",
        "1000101101110001101001111001110101010",
        "0011000000011111100101010000010000110",
        "0101011100101100100110001011101001101",
        "1111100111110100001100101101010110011",
        "0011111010100001010101110101100001100",
        "0001100010110111110111110001111001110",
        "1110011001011000111001000010111111101",
        "0000000011010101000011111100100011110",
        "1111111011101001110000011000101011110",
        "1000001000001101111010111000100010110",
        "1011101011001110001100110010111111001",
        "1011101001110000100110011101011110001",
        "1011101000111010110011110110111101100",
        "1000001001011010010001110000010111110",
        "1111111010010011111101001010001111111"
    ];

    [Fact]
    public void Build_ReturnsEmptyForEmptyText()
    {
        Assert.Equal(string.Empty, QrCodeSvg.Build(string.Empty));
    }

    [Theory]
    [InlineData("WIZZ|SALE|A|1", Version1ExpectedName)]
    [InlineData("WIZZ|SALE|Ventes2026-11-22-0042|00000000000000000000000000000000", Version5ExpectedName)]
    public void Build_MatchesReferenceMatrix(string text, string expectedName)
    {
        var expected = expectedName == Version1ExpectedName ? Version1Expected : Version5Expected;

        var matrix = ExtractMatrix(QrCodeSvg.Build(text));

        Assert.Equal(expected.Length, matrix.Length);
        for (var row = 0; row < expected.Length; row++)
            Assert.Equal(expected[row], matrix[row]);
    }

    [Fact]
    public void Build_ScalesSvgSizeInMillimetres()
    {
        var svg = QrCodeSvg.Build("WIZZ|SALE|A|1", sizeMm: 25);

        Assert.Contains("width=\"25mm\" height=\"25mm\"", svg);
    }

    private const string Version1ExpectedName = "v1";
    private const string Version5ExpectedName = "v5";

    private static string[] ExtractMatrix(string svg)
    {
        var modules = Regex.Matches(svg, @"M(\d+) (\d+)h1v1h-1z")
            .Cast<Match>()
            .Select(m => (X: int.Parse(m.Groups[1].Value), Y: int.Parse(m.Groups[2].Value)))
            .ToList();
        var minX = modules.Min(m => m.X);
        var minY = modules.Min(m => m.Y);
        var size = modules.Max(m => m.X) - minX + 1;
        var grid = Enumerable.Range(0, size).Select(_ => new char[size]).ToArray();
        foreach (var module in modules)
            grid[module.Y - minY][module.X - minX] = '1';
        for (var row = 0; row < size; row++)
            for (var col = 0; col < size; col++)
                if (grid[row][col] == '\0') grid[row][col] = '0';
        return grid.Select(row => new string(row)).ToArray();
    }
}
