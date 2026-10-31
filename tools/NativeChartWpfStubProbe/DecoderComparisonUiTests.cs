// Actual synthetic UART decoder comparison controls against fake WPF.
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void DecoderComparisonUiTests()
    {
        var lab = new NativeChartLabWindow(); var all = new List<UIElement>(); Collect((UIElement)lab.Content, all);
        var chart = all.Find(e => e is NativeChartSurface) as NativeChartSurface;
        var clean = FindButton(all, "UART DEC TEST"); var error = FindButton(all, "UART DEC parity ERR");
        var gap = FindButton(all, "UART DEC gap TEST");
        Check(chart != null && clean != null && error != null && gap != null, "decoder comparison controls are reachable");
        if (chart == null || clean == null || error == null || gap == null) return;
        chart.FakeResize(1200, 800); clean.FakeClick(); var ctx = Render(chart);
        Check(chart.SeriesCount == 2 && chart.ProtocolGuideCount == 49 && chart.ProtocolSuppressed == 0
            && ctx.Texts.Contains("B0 0x45 'E'") && ctx.Texts.Contains("0x45 'E'")
            && ctx.Texts.Contains("0xA5") && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "product encoder and decoder byte guides both render on separate synthetic lanes");
        Check(all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("8× simulated preview") && ((TextBlock)e).Text.Contains("no device capture or output"))
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("0x45 'E'") && ((TextBlock)e).Text.Contains("0xA5")),
            "simulation provenance and actual decoder row texts are visible");
        var filter = FindButton(all, "Protocol: ALL");
        Check(filter != null && filter.IsEnabled, "decoder comparison source filter is enabled");
        if (filter == null) return;
        filter.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolMask == 1 && ctx.Texts.Contains("B0 0x45 'E'") && !ctx.Texts.Contains("0x45 'E'"),
            "ENC filter hides the decoder word guide");
        filter.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolMask == 2 && !ctx.Texts.Contains("B0 0x45 'E'") && ctx.Texts.Contains("0x45 'E'"),
            "DEC filter hides encoder guides without hiding the decoder word");
        error.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolGuideCount == 50 && ctx.Texts.Contains("PARITY ERR")
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("parity error") && ((TextBlock)e).Text.Contains("row start")),
            "intentional parity mismatch is surfaced as row text and a clearly-derived marker");
        gap.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolGuideCount == 25 && !ctx.Texts.Contains("0x45 'E'")
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("No decoded rows.") && ((TextBlock)e).Text.Contains("discontinuities"))
            && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "intentional seam shows product warning and no invented decoder labels");
        FindButton(all, "Analog clean").FakeClick();
        Check(chart.ProtocolGuideCount == 0 && chart.ProtocolMask == 0, "switching data clears decoder results and markers");
        var i2c = FindButton(all, "I2C DEC TEST"); var i2cGap = FindButton(all, "I2C DEC gap TEST");
        Check(i2c != null && i2cGap != null, "clean and seam I2C decoder comparison controls are reachable");
        if (i2c == null || i2cGap == null) return;
        i2c.FakeClick(); ctx = Render(chart);
        Check(chart.SeriesCount == 4 && chart.ProtocolGuideCount == 49 && chart.ProtocolSuppressed == 0
            && ctx.Texts.Contains("ENC SCL") && ctx.Texts.Contains("ENC SDA")
            && ctx.Texts.Contains("SIM SCL") && ctx.Texts.Contains("SIM SDA")
            && ctx.Texts.Contains("0x50 W") && ctx.Texts.Contains("0x45 'E'")
            && ctx.Texts.Contains("START") && ctx.Texts.Contains("STOP")
            && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "four I2C lanes render decoder byte and condition markers without invalid geometry");
        Check(all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("8× simulated preview") && ((TextBlock)e).Text.Contains("no device capture or output"))
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
            && ((TextBlock)e).Text.Contains("ACK is generated, not observed") && ((TextBlock)e).Text.Contains("row starts")),
            "I2C comparison discloses generated ACK, simulated source and derived condition markers");
        filter.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolMask == 1 && ctx.Texts.Contains("Addr 0x50 W +ACK") && !ctx.Texts.Contains("0x50 W"),
            "I2C ENC filter hides the decoder address rather than the preview cycle");
        filter.FakeClick(); ctx = Render(chart);
        Check(chart.ProtocolMask == 2 && !ctx.Texts.Contains("Addr 0x50 W +ACK") && ctx.Texts.Contains("0x50 W"),
            "I2C DEC filter retains only decoder-supplied address annotation");
        i2cGap.FakeClick(); filter.FakeClick(); filter.FakeClick(); ctx = Render(chart);
        Check(chart.SeriesCount == 4 && chart.ProtocolGuideCount == 29 && chart.ProtocolMask == 2
            && !ctx.Texts.Contains("0x50 W") && !ctx.Texts.Contains("0x45 'E'")
            && all.Exists(e => e is TextBlock && !string.IsNullOrEmpty(((TextBlock)e).Text)
                && ((TextBlock)e).Text.Contains("discontinuities")) && !ctx.NonFinitePoint && ctx.ClipDepth == 0,
            "I2C seam keeps the decoder warning but does not draw absent partial bytes");
        FindButton(all, "Analog clean").FakeClick();
        Check(chart.ProtocolGuideCount == 0 && chart.ProtocolMask == 0, "leaving I2C comparison clears its metadata");
    }
}
