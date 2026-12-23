using Wizz.Application.Devices;

namespace Wizz.Integration.Tests;

/// <summary>
/// قارئ الباركود التسلسلي (COM / Bluetooth SPP): تجميع المحارف القادمة من المنفذ
/// إلى أكواد مكتملة عند CR أو LF، دون أي جهاز حقيقي.
/// </summary>
public sealed class SerialScanFramerTests
{
    [Fact]
    public void Feed_SplitsCodesOnCrLfAndTrimsWhitespace()
    {
        var framer = new SerialScanFramer();

        var codes = framer.Feed("  TEST-0002 \r\nSECOND-9\n");

        Assert.Equal(new[] { "TEST-0002", "SECOND-9" }, codes);
    }

    [Fact]
    public void Feed_HandlesChunkBoundaries_AndSingleCarriageReturn()
    {
        var framer = new SerialScanFramer();

        Assert.Empty(framer.Feed("AB"));
        Assert.Empty(framer.Feed("C-12"));
        var codes = framer.Feed("3\r");

        Assert.Equal(new[] { "ABC-123" }, codes);
    }

    [Fact]
    public void Feed_IgnoresEmptyLinesAndControlCharacters()
    {
        var framer = new SerialScanFramer();

        var codes = framer.Feed("\r\n\u0000\u0001X-1\r\n\n");

        Assert.Equal(new[] { "X-1" }, codes);
    }

    [Fact]
    public void Feed_DropsOverlongCodeUntilNextTerminator()
    {
        var framer = new SerialScanFramer();
        var overlong = new string('A', SerialScanFramer.MaxCodeLength + 5);

        var codes = framer.Feed(overlong + "\r\nNEXT-1\r");

        Assert.Equal(new[] { "NEXT-1" }, codes);
    }

    [Fact]
    public void Reset_DiscardsPendingPartialCode()
    {
        var framer = new SerialScanFramer();
        framer.Feed("PARTIAL");
        framer.Reset();

        var codes = framer.Feed("-NEW\r");

        Assert.Equal(new[] { "-NEW" }, codes);
    }

    [Fact]
    public void Flush_ReturnsPendingCodeAndClearsBuffer()
    {
        var framer = new SerialScanFramer();
        framer.Feed("  TEST-0002  ");

        Assert.True(framer.HasPending);
        Assert.Equal("TEST-0002", framer.Flush());
        Assert.False(framer.HasPending);
        Assert.Null(framer.Flush());
    }

    [Fact]
    public void Flush_DropsOverlongPendingCode()
    {
        var framer = new SerialScanFramer();
        framer.Feed(new string('A', SerialScanFramer.MaxCodeLength + 1));

        Assert.False(framer.HasPending);
        Assert.Null(framer.Flush());
    }
}
